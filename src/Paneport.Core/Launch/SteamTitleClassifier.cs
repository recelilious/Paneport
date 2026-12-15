// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Globalization;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Launch;

/// <summary>
/// Classifies installed Steam titles by reading their install folders, and stores the result in the
/// device layer (C-0007 section 5, C-0008 section 1; docs/design/steam-classification.md sections 3
/// to 7). It never writes into an install folder.
/// </summary>
/// <remarks>
/// One scan runs at a time. The classifier remembers, for this run of the app only, which installed
/// content each scan read, so that a launch skips the scan only when the content is the same.
/// </remarks>
public sealed class SteamTitleClassifier : IDisposable
{
    private const string LogSource = nameof(SteamTitleClassifier);

    private readonly CompatDatabase _compat;
    private readonly ISteamInstalls _installs;
    private readonly ILog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly object _lock = new();
    private readonly Dictionary<uint, SteamScan> _latest = [];
    private readonly Dictionary<uint, bool> _ready = [];
    private readonly HashSet<uint> _pending = [];
    private ISteamLibrary? _library;
    private Task _tail = Task.CompletedTask;
    private bool _disposed;

    /// <summary>Creates the classifier.</summary>
    /// <param name="compat">The compatibility database, whose device layer holds the result.</param>
    /// <param name="installs">Finds the install folders.</param>
    /// <param name="log">The log, which gets reasons only, never a path.</param>
    public SteamTitleClassifier(CompatDatabase compat, ISteamInstalls installs, ILog log)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(installs);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _installs = installs;
        _log = log;
    }

    /// <summary>Occurs on any thread after a scan stored its result, with the title's app ID.</summary>
    public event EventHandler<uint>? Classified;

    /// <summary>Gets the latest scan of a title in this run, or null.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>The scan.</returns>
    public SteamScan? LatestOf(uint appId)
    {
        lock (_lock)
        {
            return _latest.GetValueOrDefault(appId);
        }
    }

    /// <summary>
    /// Follows the library manager: a title that becomes installed with no pending update is scanned
    /// in the background, and so is an installed title that has no computed classification yet.
    /// </summary>
    /// <param name="library">The library manager.</param>
    /// <exception cref="InvalidOperationException">The classifier already follows a library.</exception>
    public void Follow(ISteamLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Interlocked.CompareExchange(ref _library, library, null) is not null)
        {
            throw new InvalidOperationException("The classifier already follows a library.");
        }

        library.Changed += OnLibraryChanged;
        Look(library.State);
    }

    /// <summary>Gets a task that completes once no background scan is waiting or running.</summary>
    /// <returns>The task.</returns>
    public Task WhenIdleAsync()
    {
        lock (_lock)
        {
            return _tail;
        }
    }

    /// <summary>
    /// Makes sure the title's classification is current: scans its install folder unless this run
    /// already scanned the installed content.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the scan; nothing is stored then.</param>
    /// <returns>The current scan, or null when the title is not installed.</returns>
    public async Task<SteamScan?> EnsureCurrentAsync(uint appId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await _installs.FindAsync(appId, cancellationToken).ConfigureAwait(false) is not { } install)
            {
                return null;
            }

            if (LatestOf(appId) is { Failed: false } latest && latest.Content == install.Content)
            {
                return latest;
            }

            return await ScanAsync(install, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Scans the title's install folder, whatever this run scanned before.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the scan; nothing is stored then.</param>
    /// <returns>The scan, or null when the title is not installed.</returns>
    public async Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await _installs.FindAsync(appId, cancellationToken).ConfigureAwait(false) is { } install
                ? await ScanAsync(install, cancellationToken).ConfigureAwait(false)
                : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (Volatile.Read(ref _library) is { } library)
        {
            library.Changed -= OnLibraryChanged;
        }

        _stop.Cancel();
        _stop.Dispose();
        _gate.Dispose();
    }

    private static TitleArchitecture? ArchitectureOf(PeMachine? machine) => machine switch
    {
        PeMachine.Amd64 => TitleArchitecture.X64,
        PeMachine.I386 => TitleArchitecture.X86,
        _ => null,
    };

    private static bool IsClassified(TitleEntry? entry) =>
        entry?.Drm is { SteamApi: not null, SteamStub: not null };

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (sender is ISteamLibrary library && !_disposed)
        {
            Look(library.State);
        }
    }

    // Compares each title's state with the one seen last. A title seen for the first time is scanned
    // only when it is ready and has no computed classification; a title that turns ready is scanned.
    private void Look(SteamLibraryState state)
    {
        foreach (var title in state.Titles)
        {
            var ready = title.IsInstalled && !title.IsUpdatePending;
            bool? before;
            lock (_lock)
            {
                before = _ready.TryGetValue(title.AppId, out var was) ? was : null;
                _ready[title.AppId] = ready;
            }

            if (ready && before != true)
            {
                Enqueue(title.AppId, onlyIfUnclassified: before is null);
            }
        }
    }

    private void Enqueue(uint appId, bool onlyIfUnclassified)
    {
        lock (_lock)
        {
            if (_disposed || !_pending.Add(appId))
            {
                return;
            }

            _tail = _tail.ContinueWith(
                _ => RunInBackgroundAsync(appId, onlyIfUnclassified),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default).Unwrap();
        }
    }

    private async Task RunInBackgroundAsync(uint appId, bool onlyIfUnclassified)
    {
        lock (_lock)
        {
            _pending.Remove(appId);
        }

        try
        {
            var token = _stop.Token;
            if (onlyIfUnclassified)
            {
                var device = await _compat.Device.LoadAsync(TitleId.Steam(appId), token).ConfigureAwait(false);
                if (IsClassified(device.Entry))
                {
                    return;
                }
            }

            await ClassifyAsync(appId, token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The app is closing.
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"A background classification failed with {exception.GetType().Name}.");
        }
    }

    // Scans an install folder and stores the result; the caller holds the gate.
    private async Task<SteamScan> ScanAsync(SteamInstall install, CancellationToken cancellationToken)
    {
        var id = TitleId.Steam(install.AppId);
        var title = await _compat.LoadAsync(id, cancellationToken).ConfigureAwait(false);
        var main = title.Effective.Executable?.Path;
        ClassificationResult? result;
        var started = Stopwatch.GetTimestamp();
        try
        {
            result = await Task.Run(
                () => FolderClassifier.Classify(install.InstallFolder, main, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"A Steam title's files could not be read ({exception.GetType().Name}).");
            result = null;
        }

        try
        {
            var slug = title.Bundled.Entry?.Id.Slug ?? string.Create(CultureInfo.InvariantCulture, $"steam-{install.AppId}");
            await _compat.Device.UpdateAsync(id, entry => Change(entry, install.AppId, slug, result), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A result that is not stored does not count: the decision reads the stored one.
            _log.Write(LogLevel.Warning, LogSource, $"Saving a Steam title's classification failed ({exception.GetType().Name}).");
            result = null;
        }

        var scan = new SteamScan(install.AppId, install.Content, result);
        lock (_lock)
        {
            _latest[install.AppId] = scan;
        }

        // The cost of the scan, with no path, so that a device run shows it (steam-classification.md
        // section 6).
        var milliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _log.Write(LogLevel.Information, LogSource, result is null
            ? string.Create(CultureInfo.InvariantCulture, $"A Steam title was not classified; the scan took {milliseconds} ms.")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"Classified a Steam title in {milliseconds} ms, {result.FilesSeen} files, {result.BytesRead} bytes read: {Describe(result)}"));

        Classified?.Invoke(this, install.AppId);
        return scan;
    }

    // The device entry with the new result. Only the computed members of drm and the architecture
    // change; ceg stays unknown, since a Steam title's device entry never holds another value.
    private static TitleEntry? Change(TitleEntry? entry, uint appId, string slug, ClassificationResult? result)
    {
        if (result is null)
        {
            // A folder that could not be read leaves the title unclassified, never with a stale result.
            return entry is null ? null : entry with { Drm = null };
        }

        var current = entry ?? new TitleEntry { Id = new TitleEntryId { SteamAppId = appId, Slug = slug } };
        return current with
        {
            Architecture = ArchitectureOf(result.Machine) ?? current.Architecture,
            Drm = result.Drm with { Ceg = CegStatus.Unknown },
        };
    }

    private static string Describe(ClassificationResult result) =>
        result.Findings.Count == 0
            ? "no marker."
            : string.Join(", ", result.Findings.Select(finding => finding.Certain
                ? finding.Reason.ToString()
                : finding.Reason + " (not ruled out)").Distinct(StringComparer.Ordinal)) + ".";
}

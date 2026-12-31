// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Globalization;
using System.Security;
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
/// content and which main program each scan read, so that a launch skips the scan only when both
/// are the same: what is stored for SteamStub then belongs to the program that starts. A scan that
/// could not read the folder is tried again after <see cref="RetryDelay"/>, up to <see
/// cref="MaxRetries"/> times in a row.
/// </remarks>
public sealed class SteamTitleClassifier : ISteamClassification, IDisposable
{
    /// <summary>How long after a failed scan the classifier tries again.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>How many failed scans of a title in a row the classifier tries again by itself.</summary>
    public const int MaxRetries = 3;

    private const string LogSource = nameof(SteamTitleClassifier);

    private readonly CompatDatabase _compat;
    private readonly ISteamInstalls _installs;
    private readonly ILog _log;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly object _lock = new();
    private readonly Dictionary<uint, SteamScan> _latest = [];
    private readonly Dictionary<uint, bool> _ready = [];

    // The titles whose background scan waits, each with whether the scan is forced (true) or runs
    // only for a title that the stored result does not settle (false).
    private readonly Dictionary<uint, bool> _pending = [];
    private readonly Dictionary<uint, int> _failures = [];
    private readonly Dictionary<uint, int> _active = [];
    private readonly Dictionary<uint, ITimer> _retries = [];
    private ISteamLibrary? _library;
    private Task _tail = Task.CompletedTask;
    private bool _disposed;

    /// <summary>Creates the classifier.</summary>
    /// <param name="compat">The compatibility database, whose device layer holds the result.</param>
    /// <param name="installs">Finds the install folders.</param>
    /// <param name="log">The log, which gets reasons only, never a path.</param>
    /// <param name="time">The clock of the retries; the system's when null.</param>
    public SteamTitleClassifier(CompatDatabase compat, ISteamInstalls installs, ILog log, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(installs);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _installs = installs;
        _log = log;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// Occurs on any thread after a scan ended, with the title's app ID, once no scan holds the
    /// classifier. An exception of a handler is logged and goes no further.
    /// </summary>
    public event EventHandler<uint>? Classified;

    /// <summary>
    /// Occurs on any thread when <see cref="IsScanning"/> of a title turns true or false, with the
    /// title's app ID. An exception of a handler is logged and goes no further.
    /// </summary>
    public event EventHandler<uint>? ScanningChanged;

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
    /// Gets whether a scan of the title waits or runs, in the background or for a caller, so that a
    /// page can show that its files are being checked.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>True while a scan of the title waits or runs.</returns>
    public bool IsScanning(uint appId)
    {
        lock (_lock)
        {
            return _pending.ContainsKey(appId) || _active.ContainsKey(appId);
        }
    }

    /// <summary>
    /// Follows the library manager: a title that becomes installed with no pending update is
    /// scanned in the background, and so is an installed title that has no computed classification
    /// yet, one that only its stored markers keep from the Direct path, or one whose stored result
    /// was made without a program although one is known now.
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
    /// already scanned the installed content for the program that would start now, and a program
    /// that the user chose is still there.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the scan; nothing is stored then.</param>
    /// <returns>The current scan, or null when the title is not installed.</returns>
    public async Task<SteamScan?> EnsureCurrentAsync(uint appId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var active = Begin(appId);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        cancellationToken = linked.Token;
        SteamScan? fresh = null;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await _installs.FindAsync(appId, cancellationToken).ConfigureAwait(false) is not { } install)
            {
                return null;
            }

            // The program can change under the same content, with another entry or other facts, and
            // the user can delete the one that they chose.
            if (LatestOf(appId) is { Failed: false } latest && latest.Content == install.Content)
            {
                var title = await _compat.LoadAsync(TitleId.Steam(appId), cancellationToken).ConfigureAwait(false);
                if (latest.Program == title.Effective.Executable?.Path && latest.OwnProgram == title.OwnProgram
                    && GoneChoiceOf(title, install) is null)
                {
                    return latest;
                }
            }

            fresh = await ScanAsync(install, cancellationToken).ConfigureAwait(false);
            return fresh;
        }
        finally
        {
            _gate.Release();

            // No longer counted as scanning when the handlers hear of the result.
            active.Dispose();
            Ended(fresh);
        }
    }

    /// <summary>
    /// Scans the title's install folder, whatever this run scanned before, as a "Check again" on the
    /// title's page asks.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the scan; nothing is stored then.</param>
    /// <returns>The scan, or null when the title is not installed.</returns>
    public async Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var active = Begin(appId);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        cancellationToken = linked.Token;
        SteamScan? fresh = null;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await _installs.FindAsync(appId, cancellationToken).ConfigureAwait(false) is { } install)
            {
                fresh = await ScanAsync(install, cancellationToken).ConfigureAwait(false);
            }

            return fresh;
        }
        finally
        {
            _gate.Release();

            // No longer counted as scanning when the handlers hear of the result.
            active.Dispose();
            Ended(fresh);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var timer in _retries.Values)
            {
                timer.Dispose();
            }

            _retries.Clear();
        }

        if (Volatile.Read(ref _library) is { } library)
        {
            library.Changed -= OnLibraryChanged;
        }

        // A scan that runs holds the gate and reads the stop token, so neither is disposed here: that
        // would throw inside the scan's release. Cancelling ends the scan and the queued ones; a
        // semaphore and a source that nothing waits on hold no handle that needs a dispose.
        _stop.Cancel();
    }

    private static TitleArchitecture? ArchitectureOf(PeMachine? machine) => machine switch
    {
        PeMachine.Amd64 => TitleArchitecture.X64,
        PeMachine.I386 => TitleArchitecture.X86,
        _ => null,
    };

    private static bool IsClassified(TitleEntry? entry) =>
        entry?.Drm is { SteamApi: not null, SteamStub: not null };

    // Whether a reviewed entry would let the title start directly and only a computed marker is in the
    // way. The marker may be older than the files, when the app ended between an update and its scan, or
    // than the entry, when the scan knew no main program. While the Dock path cannot start a title, such
    // a one could only be tried without Steam, with a question that it does not need.
    private static bool OnlyMarkersCloseDirect(CompatTitle title) =>
        title.Effective is { Launch: LaunchDecision.Dock, Executable: not null, ReviewedClassification: ReviewedClassificationUse.Used }
        && title.Bundled.Entry?.Drm is { Ceg: CegStatus.No, SteamApi: not true, SteamStub: not true };

    // A scan without a main program records steamStub true and no architecture, so such a result
    // says nothing about the program that is known now, from an entry or from Steam's facts.
    private static bool ScannedWithoutProgram(CompatTitle title) =>
        title.Effective.Executable is not null && title.Device.Entry is { Architecture: null };

    private static bool IsReady(SteamTitle title) => title.IsInstalled && !title.IsUpdatePending;

    // The device entry with the new result. Only the computed members of drm and the architecture
    // change; ceg stays unknown, since a Steam title's device entry never holds another value.
    // Without a main program there is no architecture, also none of an earlier program's, which is
    // how ScannedWithoutProgram knows such a result.
    private static TitleEntry? Change(
        TitleEntry? entry, uint appId, string slug, bool hasProgram, ClassificationResult? result)
    {
        if (result is null)
        {
            // A folder that could not be listed leaves the title unclassified, never with a stale result.
            return entry is null ? null : entry with { Drm = null };
        }

        var current = entry ?? new TitleEntry { Id = new TitleEntryId { SteamAppId = appId, Slug = slug } };
        return current with
        {
            Architecture = hasProgram ? ArchitectureOf(result.Machine) ?? current.Architecture : null,
            Drm = result.Drm with { Ceg = CegStatus.Unknown },
        };
    }

    private static string Describe(ClassificationResult result) =>
        result.Findings.Count == 0
            ? "no marker."
            : string.Join(", ", result.Findings.Select(finding => finding.Certain
                ? finding.Reason.ToString()
                : finding.Reason + " (not ruled out)").Distinct(StringComparer.Ordinal)) + ".";

    private async Task<bool> StillInstalledAsync(SteamInstall install, bool folderMustExist, CancellationToken cancellationToken)
    {
        var again = await _installs.FindAsync(install.AppId, cancellationToken).ConfigureAwait(false);
        return again is not null
            && string.Equals(again.InstallFolder, install.InstallFolder, StringComparison.Ordinal)
            && (!folderMustExist || Directory.Exists(install.InstallFolder));
    }

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (sender is ISteamLibrary library && !_disposed)
        {
            Look(library.State);
        }
    }

    // Compares each title's state with the one seen last. A title seen for the first time is scanned
    // only when it is ready and the stored result does not settle it; a title that turns ready is
    // scanned.
    private void Look(SteamLibraryState state)
    {
        foreach (var title in state.Titles)
        {
            var ready = IsReady(title);
            bool? before;
            lock (_lock)
            {
                before = _ready.TryGetValue(title.AppId, out var was) ? was : null;
                _ready[title.AppId] = ready;
            }

            if (ready && before != true)
            {
                Enqueue(title.AppId, force: before is not null);
            }
        }
    }

    // Queues a background scan. A request for a title that waits already joins it, and a forced
    // request makes the waiting one forced.
    private void Enqueue(uint appId, bool force)
    {
        var started = false;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (_pending.TryGetValue(appId, out var waiting))
            {
                _pending[appId] = waiting || force;
                return;
            }

            started = !_active.ContainsKey(appId);
            _pending[appId] = force;
            _tail = _tail.ContinueWith(
                _ => RunInBackgroundAsync(appId),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default).Unwrap();
        }

        if (started)
        {
            RaiseScanningChanged(appId);
        }
    }

    private async Task RunInBackgroundAsync(uint appId)
    {
        bool force;
        IDisposable active;
        lock (_lock)
        {
            // Counted as active before it leaves the queue, so that IsScanning has no gap. The title is
            // still queued here, so nothing turns scanning and no event is raised under the lock.
            active = CountLocked(appId);
            force = _pending.Remove(appId, out var forced) && forced;
        }

        using var _ = active;

        try
        {
            // The title may have changed while the scan waited: one whose update began is not read.
            if (Volatile.Read(ref _library) is { } library
                && library.State.Titles.FirstOrDefault(title => title.AppId == appId) is { } title
                && (!IsReady(title) || library.IsUpdatePending(appId)))
            {
                return;
            }

            var token = _stop.Token;
            if (!force)
            {
                var stored = await _compat.LoadAsync(TitleId.Steam(appId), token).ConfigureAwait(false);
                if (IsClassified(stored.Device.Entry) && !OnlyMarkersCloseDirect(stored) && !ScannedWithoutProgram(stored))
                {
                    return;
                }
            }

            // ClassifyAsync counts itself as active before it first waits, so the queue's count ends here.
            var scan = ClassifyAsync(appId, token);
            active.Dispose();
            await scan.ConfigureAwait(false);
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

    // Counts a scan of the title as waiting or running until the result is disposed.
    private Activity Begin(uint appId)
    {
        bool started;
        Activity activity;
        lock (_lock)
        {
            started = !_active.ContainsKey(appId) && !_pending.ContainsKey(appId);
            activity = CountLocked(appId);
        }

        if (started)
        {
            RaiseScanningChanged(appId);
        }

        return activity;
    }

    // Counts a scan of the title; the caller holds the lock and raises any event after it.
    private Activity CountLocked(uint appId)
    {
        _active[appId] = _active.GetValueOrDefault(appId) + 1;
        return new Activity(this, appId);
    }

    private void EndActivity(uint appId)
    {
        bool ended;
        lock (_lock)
        {
            if (_active.TryGetValue(appId, out var count) && count > 1)
            {
                _active[appId] = count - 1;
            }
            else
            {
                _active.Remove(appId);
            }

            ended = !_active.ContainsKey(appId) && !_pending.ContainsKey(appId);
        }

        if (ended)
        {
            RaiseScanningChanged(appId);
        }
    }

    private void RaiseScanningChanged(uint appId)
    {
        try
        {
            ScanningChanged?.Invoke(this, appId);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"A handler of ScanningChanged failed with {exception.GetType().Name}.");
        }
    }

    // After a scan, with the gate released: counts a failure and plans the next try, then tells the
    // handlers.
    private void Ended(SteamScan? scan)
    {
        if (scan is null)
        {
            return;
        }

        var appId = scan.AppId;
        lock (_lock)
        {
            if (_retries.Remove(appId, out var planned))
            {
                planned.Dispose();
            }

            if (!scan.Failed)
            {
                _failures.Remove(appId);
            }
            else if (!_disposed)
            {
                var failures = _failures.GetValueOrDefault(appId) + 1;
                _failures[appId] = failures;
                if (failures <= MaxRetries)
                {
                    _retries[appId] = _time.CreateTimer(
                        _ => Retry(appId), null, RetryDelay, Timeout.InfiniteTimeSpan);
                }
            }
        }

        try
        {
            Classified?.Invoke(this, appId);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"A handler of a classification failed with {exception.GetType().Name}.");
        }
    }

    private void Retry(uint appId)
    {
        lock (_lock)
        {
            if (_retries.Remove(appId, out var timer))
            {
                timer.Dispose();
            }
        }

        Enqueue(appId, force: true);
    }

    // The program that the device entry names and the install folder does not hold, or null. A
    // folder that is gone as a whole says nothing of the choice.
    private static string? GoneChoiceOf(CompatTitle title, SteamInstall install) =>
        title.Device.Entry?.Executable?.Path is { } chosen
        && Directory.Exists(install.InstallFolder)
        && !File.Exists(Path.Combine(install.InstallFolder, chosen))
            ? chosen
            : null;

    // A chosen program that is gone, as after an update or a deletion, counts as none (C-0008
    // section 5): it leaves the entry with the markers that were read for it. A rejected entry is
    // never loaded, so it is never touched.
    private async Task<CompatTitle> DropGoneChoiceAsync(
        CompatTitle title, SteamInstall install, CancellationToken cancellationToken)
    {
        if (GoneChoiceOf(title, install) is not { } gone)
        {
            return title;
        }

        var id = TitleId.Steam(install.AppId);
        try
        {
            await _compat.Device.UpdateAsync(
                    id,
                    entry => entry is not null && entry.Executable?.Path == gone
                        ? entry with { Executable = null, Drm = null, Architecture = null }
                        : null,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Taking back a chosen program that is gone failed ({exception.GetType().Name}).");
            return title;
        }

        return await _compat.LoadAsync(id, cancellationToken).ConfigureAwait(false);
    }

    // Scans an install folder and stores the result; the caller holds the gate. Returns null, with
    // nothing stored, when the title is gone by the time the scan has read its folder.
    private async Task<SteamScan?> ScanAsync(SteamInstall install, CancellationToken cancellationToken)
    {
        var id = TitleId.Steam(install.AppId);
        var title = await _compat.LoadAsync(id, cancellationToken).ConfigureAwait(false);
        title = await DropGoneChoiceAsync(title, install, cancellationToken).ConfigureAwait(false);
        var main = title.Effective.Executable?.Path;
        ClassificationResult? result;
        var programs = new List<string>();
        void met(string path, FolderFileKind kind)
        {
            if (kind == FolderFileKind.Program
                && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && TitleEntryRules.IsRelativePath(path))
            {
                programs.Add(path);
            }
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            result = await Task.Run(
                () => FolderClassifier.Classify(
                    install.InstallFolder, main, title.OwnProgram, met, true, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            // IOException covers a folder that is gone and a path that is too long.
            _log.Write(LogLevel.Warning, LogSource, $"A Steam title's folder could not be listed ({exception.GetType().Name}).");
            result = null;
        }

        // A title that is being removed must not get its device file written again: the install must
        // still be found at the same folder, and a result needs the folder to be there.
        if (!await StillInstalledAsync(install, result is not null, cancellationToken).ConfigureAwait(false))
        {
            lock (_lock)
            {
                _latest.Remove(install.AppId);
            }

            _log.Write(LogLevel.Information, LogSource, "A Steam title was removed during its scan; nothing is stored.");
            return null;
        }

        // A device file that this build cannot read, such as one that a newer build wrote, stays as it
        // is: replacing it would lose the settings in it (compat-db.md section 6).
        var rejected = title.Device.Status == TitleEntryStatus.Rejected;
        if (rejected)
        {
            _log.Write(LogLevel.Warning, LogSource, "A Steam title's device entry could not be read, so its classification is not stored.");
        }
        else
        {
            try
            {
                var slug = title.Bundled.Entry?.Id.Slug ?? string.Create(CultureInfo.InvariantCulture, $"steam-{install.AppId}");
                await _compat.Device.UpdateAsync(
                        id, entry => Change(entry, install.AppId, slug, main is not null, result), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A result that is not stored does not count: the decision reads the stored one.
                _log.Write(LogLevel.Warning, LogSource, $"Saving a Steam title's classification failed ({exception.GetType().Name}).");
                result = null;
            }
        }

        var milliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        // Those nearest the folder's top first, as for an added game.
        programs.Sort((left, right) =>
        {
            var depth = left.Count(character => character == '/').CompareTo(right.Count(character => character == '/'));
            return depth != 0 ? depth : StringComparer.OrdinalIgnoreCase.Compare(left, right);
        });
        var scan = new SteamScan(install.AppId, install.Content, result)
        {
            Programs = result is null ? [] : programs,
            DeviceEntryRejected = rejected && result is not null,
            Program = main,
            OwnProgram = title.OwnProgram,
            Cost = result is null ? null : new SteamScanCost(milliseconds, result.FilesSeen, result.BytesRead),
        };
        lock (_lock)
        {
            _latest[install.AppId] = scan;
        }

        // The cost of the scan, with no path, so that a device run shows it (steam-classification.md
        // section 6).
        _log.Write(LogLevel.Information, LogSource, result is null
            ? string.Create(CultureInfo.InvariantCulture, $"A Steam title was not classified; the scan took {milliseconds} ms.")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"Classified a Steam title in {milliseconds} ms, {result.FilesSeen} files, {result.BytesRead} bytes read: {Describe(result)}"));
        return scan;
    }

    private sealed class Activity(SteamTitleClassifier owner, uint appId) : IDisposable
    {
        private int _ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 0)
            {
                owner.EndActivity(appId);
            }
        }
    }
}

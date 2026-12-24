// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Dock;

/// <summary>
/// The download of the supported client build's packages, one for the app, which the player starts and
/// can cancel on a Dock title's page (<c>docs/design/dock-host.md</c> sections 2.3 and 4.1). It goes on
/// when the page is left. Nothing starts it but <see cref="StartAsync"/>.
/// </summary>
/// <remarks>UI thread, except for the transfer itself.</remarks>
public sealed class DockClientDownload
{
    private static readonly TimeSpan s_progressInterval = TimeSpan.FromMilliseconds(250);

    private readonly ClientPinTable _table;
    private readonly ClientPackageDownloader _packages;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private CancellationTokenSource? _stop;

    /// <summary>Creates the download. Nothing is fetched.</summary>
    /// <param name="table">The pin table.</param>
    /// <param name="packages">Fetches and verifies the packages.</param>
    /// <param name="dispatcher">Brings the progress to the UI thread.</param>
    /// <param name="time">The clock that spaces the progress.</param>
    /// <param name="log">The log.</param>
    public DockClientDownload(
        ClientPinTable table, ClientPackageDownloader packages, IUiDispatcher dispatcher, TimeProvider time, ILog log)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _table = table;
        _packages = packages;
        _dispatcher = dispatcher;
        _time = time;
        _log = log;
    }

    /// <summary>Occurs when a value below changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets whether the download runs.</summary>
    public bool IsRunning => _stop is not null;

    /// <summary>Gets the bytes that arrived.</summary>
    public long ReceivedBytes { get; private set; }

    /// <summary>Gets the total size of the packages that were missing at the start.</summary>
    public long TotalBytes { get; private set; }

    /// <summary>Gets why the last download ended without the packages, or an empty text.</summary>
    public string Note { get; private set; } = string.Empty;

    // Note in English, for the record of a try on the developer's page.
    internal string EnglishNote { get; private set; } = string.Empty;

    /// <summary>
    /// Gets what the last download found for each package, in the build's order, up to the first that was
    /// refused; none when it did not get that far.
    /// </summary>
    public IReadOnlyList<ClientPackageResult> Results { get; private set; } = [];

    /// <summary>Fetches the packages that are missing. A second call while one runs does nothing.</summary>
    /// <returns>A task that completes when the download has ended, in whatever way. It never fails.</returns>
    public async Task StartAsync()
    {
        if (IsRunning || _table.Current is not { } build)
        {
            return;
        }

        using var stop = new CancellationTokenSource();
        _stop = stop;
        Note = string.Empty;
        EnglishNote = string.Empty;
        ReceivedBytes = 0;
        TotalBytes = 0;
        Results = [];
        Func<string> note = () => string.Empty;
        var cancelled = false;
        try
        {
            TotalBytes = _packages.FindMissing(build.Id).Sum(package => package.Size);
            Changed?.Invoke(this, EventArgs.Empty);
            var progress = new Counter();
            using var throttle = new ProgressThrottle(_time, s_progressInterval, () => _dispatcher.Post(() => Show(stop, progress.Value)));
            progress.Throttle = throttle;
            var token = stop.Token;
            Results = await Task.Run(() => _packages.DownloadBuildAsync(build.Id, progress, token), CancellationToken.None);
            if (Results is [.., { Refusal: { } refusal }])
            {
                note = () => DockTexts.Describe(refusal);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Whoever cancelled it said why, or nothing.
            cancelled = true;
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, nameof(DockClientDownload), $"Downloading the client packages failed with {exception.GetType().Name}.");
            note = () => DockTexts.DownloadFailed;
        }
        finally
        {
            _stop = null;
        }

        // A cancel has set both already.
        if (!cancelled)
        {
            EnglishNote = UiLanguage.InEnglish(note);
            Note = note();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops a download that runs. The packages that are whole stay; the unfinished one is deleted.</summary>
    /// <param name="note">What to tell the player, or an empty text when the player asked for it.</param>
    public void Cancel(string note = "")
    {
        if (_stop is { } stop)
        {
            Note = note;
            EnglishNote = note == DockTexts.DownloadStoppedForGame
                ? UiLanguage.InEnglish(() => DockTexts.DownloadStoppedForGame)
                : note;
            stop.Cancel();
        }
    }

    /// <summary>
    /// Deletes the packages on storage that do not match their pins, after the unpacking refused one, so
    /// that the page offers them again.
    /// </summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task that completes when every package was checked.</returns>
    public Task DiscardMismatchesAsync(string buildId, CancellationToken cancellationToken) =>
        Task.Run(() => _packages.DiscardMismatchesAsync(buildId, cancellationToken), cancellationToken);

    // A post can arrive after its download has ended, or in the next one.
    private void Show(CancellationTokenSource run, long received)
    {
        if (ReferenceEquals(_stop, run))
        {
            ReceivedBytes = received;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Holds the latest count, which the throttled post reads. Progress<T> would post each step.
    private sealed class Counter : IProgress<long>
    {
        private long _value;

        public long Value => Interlocked.Read(ref _value);

        public ProgressThrottle? Throttle { get; set; }

        public void Report(long value)
        {
            Interlocked.Exchange(ref _value, value);
            Throttle?.Request();
        }
    }
}

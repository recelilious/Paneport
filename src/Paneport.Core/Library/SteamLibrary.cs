// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

/// <summary>
/// The Steam library: the owned and installed titles, the download queue and what runs it
/// (<c>docs/design/library-and-downloads.md</c>). Everything works on the thread pool and publishes
/// immutable <see cref="SteamLibraryState"/> snapshots.
/// </summary>
/// <remarks>
/// <para>
/// A head creates it once, calls <see cref="StartAsync"/> and disposes it when the app ends.
/// Disposing stops everything and leaves the disk so that the next start resumes: an active
/// download is queued again, and a commit that has begun is finished first. Until the head calls
/// <see cref="SetForeground"/> with true, the app counts as being in the background.
/// </para>
/// </remarks>
public sealed partial class SteamLibrary : ISteamLibrary, IAsyncDisposable
{
    private static readonly TimeSpan s_progressInterval = TimeSpan.FromMilliseconds(250);

    private readonly SteamLibraryOptions _options;
    private readonly ILog _log;
    private readonly InstalledLibrary _installed;
    private readonly OwnedApps _owned = new();
    private readonly SteamLibraryCache _cache;
    private readonly DownloadQueue _queue;
    private readonly LibraryStateBuilder _builder;
    private readonly LibrarySync _sync;
    private readonly BackgroundContinuation _background;
    private readonly ProgressThrottle _throttle;
    private readonly TitleGates _gates = new();
    private readonly CancellationTokenSource _abandon = new();
    private readonly Lock _publishLock = new();
    private readonly Lock _dirtyLock = new();
    private readonly Lock _stepsLock = new();
    private readonly HashSet<uint> _dirty = [];
    private readonly CancellationTokenSource _stopWork = new();
    private readonly List<Func<CancellationToken, Task>> _signOutSteps = [];
    private SteamLibraryState _state = SteamLibraryState.Empty;
    private bool _started;
    private Task _forgetting = Task.CompletedTask;
    private Task _opening = Task.CompletedTask;
    private Task _removals = Task.CompletedTask;
    private int _signOuts;
    private bool _wasLoggedOn;
    private bool _stopped;
    private int _disposed;

    /// <summary>Creates the library. Nothing is read from the disk or from Steam until <see cref="StartAsync"/>.</summary>
    /// <param name="options">What the library needs.</param>
    public SteamLibrary(SteamLibraryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _log = options.Log;
        _installed = new InstalledLibrary(new InstalledTitles(options.Folders, options.Files, options.Log), options.Log);
        _cache = new SteamLibraryCache(options.CacheFolder, options.Files, options.Log);
        _queue = new DownloadQueue(new RunEnvironment
        {
            Folders = options.Folders,
            Files = options.Files,
            Content = options.Content,
            Steam = options.Steam,
            Time = options.Time,
            Log = options.Log,
            FreeBytes = options.FreeBytes,
            MarkBackups = options.MarkBackups,
            InstalledOf = _installed.Get,
            SaveAppManifest = SaveAppManifestAsync,
            FolderIsLeftover = MarkNames,
            FolderUsedByOther = _installed.FolderUsedByOther,
            RefreshDepots = RefreshDepotsAsync,
            DiscardInstall = DiscardInstallAsync,
            CommitHook = options.CommitHook,
            AbandonToken = _abandon.Token,
        });
        _builder = new LibraryStateBuilder(_owned, _installed, _queue.LastDownloadOf);
        _throttle = new ProgressThrottle(options.Time, s_progressInterval, PublishProgress);
        _background = new BackgroundContinuation(options.Background, _queue, options.Time, options.Log, PublishFull);
        _sync = new LibrarySync(
            options.Source,
            _owned,
            _installed,
            _queue,
            _cache,
            options.Compat,
            options.Time,
            options.Log,
            PublishFull,
            appId => EnqueueAsync(appId, startedByUser: false, CancellationToken.None));
        _queue.Changed += OnQueueChanged;
        _queue.ActiveStarted = _background.OnActive;
        _queue.FinishedHandler = OnFinishedAsync;
        _installed.Changed += _ => PublishFull();
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public SteamLibraryState State => Volatile.Read(ref _state);

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        await _installed.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (await _cache.LoadAsync(cancellationToken).ConfigureAwait(false) is { } kept)
        {
            var language = await InstallLanguage.LoadAsync(_options.Compat, null, _log, cancellationToken).ConfigureAwait(false);
            _owned.Set(kept.Snapshot.Apps, [], language, kept.SyncedAt, _owned.Epoch);
        }

        await _queue.LoadAsync(cancellationToken).ConfigureAwait(false);
        PublishFull();
        await _queue.WhenCommitsDoneAsync(cancellationToken).ConfigureAwait(false);
        PublishFull();

        // Removals that were cut short go on beside the start, which does not wait for them.
        _removals = Task.Run(() => FinishMarkedRemovalsAsync(_stopWork.Token), CancellationToken.None);
        _options.Steam.StatusChanged += OnSteamChanged;
        _options.Steam.AccountChanged += OnAccountChanged;
        _options.Source.LicensesChanged += OnLicensesChanged;
        OnSteamChanged(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task SyncAsync(CancellationToken cancellationToken) =>
        await _sync.Request().WaitAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public bool IsUpdatePending(uint appId) =>
        _installed.Get(appId) is { } manifest && (manifest.UpdateNeeded || _queue.HasUpdate(appId));

    /// <inheritdoc />
    public void AddSignOutStep(Func<CancellationToken, Task> signOutStep)
    {
        ArgumentNullException.ThrowIfNull(signOutStep);
        lock (_stepsLock)
        {
            _signOutSteps.Add(signOutStep);
        }
    }

    /// <inheritdoc />
    public void SetForeground(bool isForeground)
    {
        _background.SetForeground(isForeground);
        _queue.SetForeground(isForeground);
    }

    /// <inheritdoc />
    public void SetWaitsForWifi(bool waits) => _queue.SetWaitsForWifi(waits);

    /// <inheritdoc />
    public bool KeptRunning => _background.KeptRunning;

    /// <inheritdoc />
    public async Task<IAsyncDisposable> HoldAsync(string reason, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return await _queue.HoldAsync(reason, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stops everything and leaves the disk resumable.</summary>
    /// <returns>A task that completes when nothing runs any more.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Unsubscribe();
        await _stopWork.CancelAsync().ConfigureAwait(false);
        await _sync.CancelAsync(CancellationToken.None).ConfigureAwait(false);
        await _removals.ConfigureAwait(false);
        await _forgetting.ConfigureAwait(false);
        await _queue.DisposeAsync().ConfigureAwait(false);
        await _background.DisposeAsync().ConfigureAwait(false);
        _throttle.Dispose();
        _sync.Dispose();
        _stopWork.Dispose();
    }

    // The task that forgets what the last account had, for a test that waits for it.
    internal Task Forgetting
    {
        get
        {
            lock (_stepsLock)
            {
                return _forgetting;
            }
        }
    }

    // The worker that finishes the removals that were cut short, for a test that waits for it.
    internal Task RemovalsDone => _removals;

    // The queue, for a test that waits for progress, which the published state delays by its clock.
    internal DownloadQueue Queue => _queue;

    // Drops the library as a killed app would be dropped: nothing is saved or raised after this, and
    // the files that its runs held are closed when it returns. A test starts a new library over the
    // same folders to play the next start of the app.
    internal async Task AbandonAsync()
    {
        _stopped = true;
        Interlocked.Exchange(ref _disposed, 1);
        Unsubscribe();

        // The queue is told first, so that nothing that ends from here on is saved, as when the
        // system ends the app.
        var queue = _queue.AbandonAsync();
        await _abandon.CancelAsync().ConfigureAwait(false);
        await queue.ConfigureAwait(false);
        await _stopWork.CancelAsync().ConfigureAwait(false);
        await _removals.ConfigureAwait(false);
        await _forgetting.ConfigureAwait(false);
        await _sync.CancelAsync(CancellationToken.None).ConfigureAwait(false);
        _throttle.Dispose();
        await _background.DisposeAsync().ConfigureAwait(false);
        _sync.Dispose();
    }

    private void Unsubscribe()
    {
        _options.Steam.StatusChanged -= OnSteamChanged;
        _options.Steam.AccountChanged -= OnAccountChanged;
        _options.Source.LicensesChanged -= OnLicensesChanged;
    }

    // A logon opens the gate and starts a sync, once what another account left has been forgotten. Changed licenses
    // start a sync too.
    private void OnSteamChanged(object? sender, EventArgs e)
    {
        lock (_stepsLock)
        {
            // A logon during a sign-out is not the next logon: the sign-out opens the gate itself.
            var loggedOn = _options.Steam.Status.State == SteamSessionState.LoggedOn;
            var begins = loggedOn && !_wasLoggedOn && _signOuts == 0 && !_stopped;
            _wasLoggedOn = loggedOn;
            if (!begins)
            {
                return;
            }

            // Inside the lock, so that a request that comes now finds the gate open or the task that opens it.
            if (_forgetting.IsCompleted)
            {
                OpenAndSync();
            }
            else
            {
                _opening = _forgetting.ContinueWith(
                    static (_, state) => ((SteamLibrary)state!).OpenAndSync(),
                    this,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
    }

    // Completes once a logon that the status already tells has opened the gate. A request that comes with the logon
    // would otherwise be refused as one without a sign-in.
    private Task WhenOpenAsync()
    {
        if (!_sync.IsClosed)
        {
            return Task.CompletedTask;
        }

        // The status is there a moment before its event.
        OnSteamChanged(this, EventArgs.Empty);
        lock (_stepsLock)
        {
            return _opening;
        }
    }

    private void OpenAndSync()
    {
        lock (_stepsLock)
        {
            if (_signOuts > 0 || _stopped)
            {
                return;
            }

            // Inside the lock: a sign-out that begins now closes the gate after this.
            _sync.Open();
        }

        _ = _sync.Request();
    }

    private void OnLicensesChanged(object? sender, EventArgs e)
    {
        if (!_stopped)
        {
            _ = _sync.Request();
        }
    }

    private void OnQueueChanged(ChangeKind kind, uint appId)
    {
        if (kind == ChangeKind.Structure)
        {
            PublishFull();
        }
        else
        {
            lock (_dirtyLock)
            {
                _dirty.Add(appId);
            }

            _throttle.Request();
        }

        _background.OnQueueChanged();
    }

    private async Task OnFinishedAsync(uint appId)
    {
        await _sync.RecheckAsync(appId).ConfigureAwait(false);
        PublishFull();
    }

    private void PublishFull()
    {
        lock (_dirtyLock)
        {
            _dirty.Clear();
        }

        Publish(full: true);
        _throttle.Published();
    }

    private void PublishProgress() => Publish(full: false);

    private void Publish(bool full)
    {
        if (_stopped)
        {
            return;
        }

        lock (_publishLock)
        {
            var views = _queue.Snapshot();
            uint[] changed;
            lock (_dirtyLock)
            {
                changed = [.. _dirty];
                _dirty.Clear();
            }

            Volatile.Write(ref _state, full ? _builder.Build(views, Decorate) : _builder.Replace(views, changed, Decorate));
        }

        // A subscriber that throws must not end the work that published.
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(SteamLibrary), $"A subscriber of Changed failed with {exception.GetType().Name}.");
        }
    }

    private SteamLibraryState Decorate(SteamLibraryState state) => state with
    {
        IsSyncing = _owned.IsSyncing,
        SyncedAt = _owned.SyncedAt,
        SyncProblem = _owned.Problem,
        SyncGap = _owned.Gap,
        HoldReason = _queue.HoldReason,
        RunsInBackground = _background.RunsInBackground,
    };

    // Reads the app again for a download whose manifests Steam no longer gives.
    private async Task<RefreshedDepots?> RefreshDepotsAsync(DownloadRecord record, CancellationToken cancellationToken)
    {
        try
        {
            if (await _options.Source.GetAppAsync(record.AppId, cancellationToken).ConfigureAwait(false) is not { } app)
            {
                return null;
            }

            _owned.Refresh(app, record.Language);
            var choice = DepotChoice.Choose(app, record.Language, InstallPath.IsFolderName);
            return choice.CanInstall
                ? new RefreshedDepots([.. choice.Depots.Select(static depot => new DownloadDepot(depot.Version, depot.Size ?? 0))], app.BuildId ?? 0) { SteamFacts = app.Facts }
                : null;
        }
        catch (SteamStepException)
        {
            return null;
        }
    }
}

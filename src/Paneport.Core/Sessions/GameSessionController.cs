// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Prefixes;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.Sessions;

/// <summary>Where a launch stands (docs/design/session-flow.md section 3).</summary>
public enum GameLaunchPhase
{
    /// <summary>Nothing was asked for yet.</summary>
    Idle,

    /// <summary>The title is classified and checked, and its memory too.</summary>
    Checking,

    /// <summary>The title does not start; the message says why.</summary>
    Refused,

    /// <summary>JIT is not ready; the user sets it up and starts the game again.</summary>
    NeedsJit,

    /// <summary>The prefix is made or brought up to date.</summary>
    Preparing,

    /// <summary>The game screen is shown and the session starts.</summary>
    Starting,

    /// <summary>The game's program starts.</summary>
    Launching,

    /// <summary>The game runs.</summary>
    Running,

    /// <summary>The session stops.</summary>
    Stopping,

    /// <summary>The session ended. The app asks the user to end it and open it again (D9).</summary>
    Ended,

    /// <summary>The launch failed before a session started; the message says why.</summary>
    Failed,
}

/// <summary>
/// The launch flow of a game, from the choice of a title to the end of its session (stage M6.5).
/// A process runs one session (C-0004 section 1), so the app keeps one controller for its life.
/// </summary>
/// <remarks>Everything runs on the UI thread, where the host's events arrive.</remarks>
public sealed partial class GameSessionController : ObservableObject
{
    /// <summary>The exit code of a game that the user quits from the menu.</summary>
    public const uint QuitExitCode = 0;

    /// <summary>What <see cref="Notice"/> says of a session that left a process behind (C-0005 section 2).</summary>
    public const string LeftBehindNotice =
        "A program of this game did not end cleanly. Restarting Paneport frees its memory.";

    /// <summary>
    /// How long Quit on the Dock path waits for the end of the session, before it stops the session all the
    /// same: the 5 s that the Dock host has to sign off and the runtime's wait for threads, with room.
    /// </summary>
    public static readonly TimeSpan QuitBound = TimeSpan.FromSeconds(10);

    private const string LogSource = nameof(GameSessionController);
    private const string JitNotReady = nameof(JitNotReady);
    private const string SessionExists = nameof(SessionExists);

    // The statuses that pp_session_start returns before the host's session counts as having run. Any
    // other failure comes after that, and leaves no session to start (docs/design/session-flow.md
    // section 3).
    private static readonly HashSet<string> s_refusedBeforeStart =
        new(StringComparer.Ordinal) { "InvalidArgument", "NotInitialized", "WrongThread", "Unsupported" };

    private readonly CompatDatabase _compat;
    private readonly GameImporter _importer;
    private readonly IRuntimeHost _host;
    private readonly JitFlow _jit;
    private readonly IPrefixInstaller _prefixes;
    private readonly IGameSession _session;
    private readonly IGameScreen _screen;
    private readonly ISettingsStore _settings;
    private readonly string _shaderCacheRoot;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly ISteamLaunchSource? _steam;
    private readonly IValveClientCacheCleaner _valveCache;
    private readonly LaunchSession _launchSession;
    private DockRun? _dockRun;
    private GameProcessTracker _processes;
    private string? _sessionPrefixFolder;
    private ulong? _process;

    // Whether the screen is held in landscape for a launch or shows its game, so that it has to be hidden.
    private bool _screenHeld;

    // The message of a Quit on the Dock path that waits for the end of the session, and its bound.
    private string? _quitMessage;
    private ITimer? _quitTimer;

    // Whether the launch flow itself started a session, which it then has to stop. SessionUsed is also
    // true when something else of the app used the launch's one session.
    private bool _startedSession;

    /// <summary>Creates the flow.</summary>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="importer">Classifies a local title again before it starts.</param>
    /// <param name="host">The native host, for the memory check and the session's events.</param>
    /// <param name="jit">The JIT flow.</param>
    /// <param name="prefixes">Makes the title's prefix.</param>
    /// <param name="session">The host's session calls.</param>
    /// <param name="screen">The game screen.</param>
    /// <param name="settings">The app's settings, for the locale.</param>
    /// <param name="shaderCacheRoot">The folder of the shader caches.</param>
    /// <param name="dispatcher">Runs the blocking stop after the screen shows that it stops.</param>
    /// <param name="time">The clock of the memory check.</param>
    /// <param name="log">The log.</param>
    /// <param name="steam">
    /// The Steam side of a launch, the classification and decision of a Steam title; null where the
    /// app has no Steam library, which refuses every Steam title.
    /// </param>
    /// <param name="valveCache">
    /// Deletes the login state that Valve's client may have cached in the session's prefix once the
    /// session has stopped (C-0007 section 3); null where there is none to delete.
    /// </param>
    /// <param name="dock">
    /// The Dock path (docs/design/dock-host.md section 4); null refuses every title that needs it.
    /// </param>
    /// <param name="launchSession">
    /// Who has this launch's one session, shared with everything else that can start one; null where only
    /// games do.
    /// </param>
    public GameSessionController(
        CompatDatabase compat,
        GameImporter importer,
        IRuntimeHost host,
        JitFlow jit,
        IPrefixInstaller prefixes,
        IGameSession session,
        IGameScreen screen,
        ISettingsStore settings,
        string shaderCacheRoot,
        IUiDispatcher dispatcher,
        TimeProvider time,
        ILog log,
        ISteamLaunchSource? steam = null,
        IValveClientCacheCleaner? valveCache = null,
        DockServices? dock = null,
        LaunchSession? launchSession = null)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(importer);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(jit);
        ArgumentNullException.ThrowIfNull(prefixes);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderCacheRoot);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _importer = importer;
        _host = host;
        _jit = jit;
        _prefixes = prefixes;
        _session = session;
        _screen = screen;
        _settings = settings;
        _shaderCacheRoot = shaderCacheRoot;
        _dispatcher = dispatcher;
        _time = time;
        _processes = new GameProcessTracker(time);
        _log = log;
        _steam = steam;
        _valveCache = valveCache ?? new NoValveClientCacheCleaner();
        Dock = dock;
        _launchSession = launchSession ?? new LaunchSession();
        SessionUsed = _launchSession.IsUsed;
        _launchSession.Changed += (_, _) =>
        {
            SessionUsed = _launchSession.IsUsed;
            OnPropertyChanged(nameof(CanLaunch));
        };
        _host.EventReceived += OnHostEvent;
    }

    /// <summary>Occurs once the session started and the program runs.</summary>
    public event EventHandler<GameSessionConfig>? Started;

    /// <summary>Occurs once the session has stopped.</summary>
    public event EventHandler? Finished;

    /// <summary>Gets where the launch stands.</summary>
    [ObservableProperty]
    public partial GameLaunchPhase Phase { get; private set; }

    /// <summary>Gets what to tell the user, or an empty text.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>
    /// Gets what else to tell the user of the session that this launch ran, or null. It comes with the
    /// session's end, which the host may report only after <see cref="Phase"/> became
    /// <see cref="GameLaunchPhase.Ended"/>.
    /// </summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>Gets the title of the latest launch.</summary>
    [ObservableProperty]
    public partial TitleId? Title { get; private set; }

    /// <summary>
    /// Gets whether this run of the app used its one session, so that no game starts before a
    /// relaunch.
    /// </summary>
    [ObservableProperty]
    public partial bool SessionUsed { get; private set; }

    /// <summary>Gets what the latest launch that reached the session started with, or null.</summary>
    public GameSessionConfig? Config { get; private set; }

    /// <summary>
    /// Gets the exit code that says how the game ended, or null while none is known: the launched program's,
    /// or, when that is 0 and it started others, the one of the title's program that ended last.
    /// </summary>
    public long? ExitCode { get; private set; }

    /// <summary>
    /// Gets what became of the cleanup of the session's prefix. It is set before the phase becomes
    /// <see cref="GameLaunchPhase.Ended"/>; the cleanup before a Dock session does not count.
    /// </summary>
    public SessionCleanup Cleanup { get; private set; }

    /// <summary>Gets the Dock path, or null in a head that has none. The title page reads it here.</summary>
    public DockServices? Dock { get; }

    /// <summary>Gets who has this launch's one session. Whatever else starts a session shares this object.</summary>
    public LaunchSession LaunchSession => _launchSession;

    /// <summary>Gets why no game runs in this build, or null.</summary>
    public string? Unavailable => _session.Unavailable;

    /// <summary>
    /// Gets the highest refresh rate of the screen that games show on, in Hz, or 0 when it is not known
    /// (<see cref="IGameScreen.RefreshRate"/>). A page offers the frame rate caps that divide it.
    /// </summary>
    public double ScreenRefreshRate => _screen.RefreshRate;

    /// <summary>Gets whether a launch may be asked for now.</summary>
    public bool CanLaunch => !SessionUsed && !_launchSession.IsTakenFor(SessionUser.Game) && Unavailable is null && !IsBusy;

    /// <summary>Gets whether a launch or a game of any title is under way.</summary>
    public bool IsBusy => Phase is GameLaunchPhase.Checking or GameLaunchPhase.Preparing
        or GameLaunchPhase.Starting or GameLaunchPhase.Launching or GameLaunchPhase.Running or GameLaunchPhase.Stopping;

    /// <summary>
    /// Launches a title: classify and check it, check its memory, make sure that JIT is ready and
    /// its prefix exists, then start the session and the program.
    /// </summary>
    /// <param name="id">The title.</param>
    /// <param name="cancellationToken">Cancels the launch before the session starts.</param>
    /// <returns>A task that completes once the program runs or the launch stops.</returns>
    public async Task LaunchAsync(TitleId id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!CanLaunch || !_launchSession.TryHold(SessionUser.Game))
        {
            return;
        }

        Title = id;
        Set(GameLaunchPhase.Checking, "Checking the game.");
        try
        {
            if (await PrepareAsync(id, cancellationToken) is not { } ready)
            {
                return;
            }

            await StartAsync(ready.Config, ready.PrefixFolder);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !_startedSession)
        {
            await LeaveDockAsync();
            Set(GameLaunchPhase.Idle, string.Empty);
            throw;
        }
        catch (ImportException exception)
        {
            await LeaveDockAsync();
            Set(GameLaunchPhase.Failed, exception.Message);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, LogSource, $"The launch failed with {exception.GetType().Name}.");
            await EndAfterFailureAsync($"The game could not start ({exception.GetType().Name}).");
        }
        finally
        {
            // Nothing happens here once the session was used.
            _launchSession.Release(SessionUser.Game);
            if (!_startedSession)
            {
                HideScreen();
            }
        }
    }

    /// <summary>
    /// Quits the running game, as the menu asks: terminates the launched program if it still runs, then
    /// stops the session, which ends every program that it started. On the Dock path the stop alone ends
    /// every process, because the launched one is the Dock host, and the title would lose its client first.
    /// </summary>
    public void Quit()
    {
        if (Phase != GameLaunchPhase.Running || _process is not { } process)
        {
            return;
        }

        if (_dockRun is { } run)
        {
            QuitDock(run);
            return;
        }

        if (_processes.ProgramExitCode is null)
        {
            try
            {
                _session.Terminate(process);
            }
            catch (NativeHostException exception)
            {
                _log.Write(LogLevel.Warning, LogSource, $"Terminating the game failed ({exception.Status}).");
            }
        }

        BeginStop("The game was quit.");
    }

    // The Dock host gets its time to sign off, and the UI thread does not wait for it: the host only begins to
    // end the session, and its session-ended event, or the end of the bound, brings the stop that joins it.
    private void QuitDock(DockRun run)
    {
        _quitMessage = run.Tracker.Ending(playerStopped: true).Describe();
        _quitTimer = _time.CreateTimer(_ => _dispatcher.Post(FinishQuit), null, QuitBound, Timeout.InfiniteTimeSpan);
        Set(GameLaunchPhase.Stopping, _quitMessage);
        try
        {
            _session.BeginStop();
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Beginning to stop the session failed ({exception.Status}).");
            FinishQuit();
        }
    }

    private void FinishQuit()
    {
        if (_quitMessage is not { } message)
        {
            return;
        }

        _quitMessage = null;
        _quitTimer?.Dispose();
        _quitTimer = null;
        _dispatcher.PostBackground(() => FinishStop(message));
    }

    private async Task<(GameSessionConfig Config, string PrefixFolder)?> PrepareAsync(
        TitleId id, CancellationToken cancellationToken)
    {
        var locale = (await _settings.LoadAsync(cancellationToken)).Locale;

        // Read once, so that the check of the cap and the warning that says why a cap was left out
        // look at the same rate.
        var refreshRate = _screen.RefreshRate;

        // A game is always landscape. The screen turns only after the checks, when the launch is prepared.
        var pixels = _screen.Pixels.ToLandscape();
        CompatTitle title;
        GameSessionConfig? config;
        string? problem;
        SteamLaunchPreparation? steam = null;
        DockPlan? dockPlan = null;
        if (id is { Source: TitleSource.Steam, SteamAppId: { } appId } && _steam is not null)
        {
            // A Steam title is classified unless this run scanned its installed content, and starts on
            // the Direct path (docs/design/steam-classification.md sections 8 and 9) or, where this head
            // has one, on the Dock path (docs/design/dock-host.md section 4.1).
            var prepared = steam = await _steam.PrepareAsync(appId, cancellationToken);
            title = prepared.Title;
            if (Dock is { } dock && prepared is { Decision.Verdict: SteamLaunchVerdict.Dock, Install: { } dockInstall })
            {
                var readiness = await dock.Readiness.CheckAsync(title.Effective, cancellationToken);
                if (readiness is not { CanStart: true, BuildId: { } buildId })
                {
                    Set(GameLaunchPhase.Refused, readiness.Text);
                    return null;
                }

                dockPlan = new DockPlan(dock, dockInstall, buildId);
                (config, problem) = DockLaunchRequest.Create(
                    title, dockInstall, dock.HostFolder, locale, _shaderCacheRoot, refreshRate, pixels);
            }
            else if (!prepared.Decision.CanLaunch || prepared.Install is null)
            {
                Set(GameLaunchPhase.Refused, string.Join(Environment.NewLine, LaunchRefusal.Reasons(prepared.Decision)));
                return null;
            }
            else
            {
                (config, problem) = DirectLaunchRequest.Create(
                    prepared.Decision, title, prepared.Install, locale, _shaderCacheRoot, refreshRate, pixels);
            }
        }
        else
        {
            // The files of a local title are read again at each launch, since they may have changed.
            if (id.Source == TitleSource.Local)
            {
                await _importer.RefreshAsync(id, cancellationToken);
            }

            title = await _compat.LoadAsync(id, cancellationToken);
            var refusal = LaunchRefusal.Reasons(title);
            if (refusal.Count == 0 && id.Source == TitleSource.Steam)
            {
                refusal = ["This build of Paneport cannot start Steam games."];
            }

            if (refusal.Count > 0)
            {
                Set(GameLaunchPhase.Refused, string.Join(Environment.NewLine, refusal));
                return null;
            }

            (config, problem) = GameSessionConfig.Create(
                title.Effective, _importer.InstallFolderOf(id), locale, _shaderCacheRoot, refreshRate, pixels);
        }

        if (config is null)
        {
            Set(GameLaunchPhase.Refused, problem!);
            return null;
        }

        // The session leaves out a cap that does not divide the screen's refresh rate, and one that cannot
        // be checked because the screen has none to give (compat-db.md section 8), and the launch goes on
        // without it. The line says which of the two it was.
        if (title.Effective.FrameRateCap is not null && config.Graphics.FrameRateCap is null)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                GameGraphics.RateIsKnown(refreshRate)
                    ? "The title's frame rate cap does not divide the screen's refresh rate, so it is not applied."
                    : "The screen's refresh rate is not known, so the title's frame rate cap is not applied.");
        }

        if (title.Effective.MetalFx != config.Graphics.MetalFx)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                "The screen's size is not known, so MetalFX does not upscale the title's frames.");
        }

        // A name that this build does not ship shows the standard layout (docs/design/input.md section
        // 10), and the launch goes on. The name comes from a file, so the line does not hold it.
        if (!PadLayout.Knows(config.TouchLayout))
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                "The title's entry names an on-screen layout that this build does not ship, so the standard layout is shown.");
        }

        var memory = await LaunchMemoryCheck.CheckAsync(
            _host, config.MemoryEstimateMiB, (int?)config.JitPoolMiB, _time, cancellationToken);
        _log.Write(LogLevel.Information, LogSource, $"The memory check says {memory.Verdict}.");
        if (!memory.Starts)
        {
            _log.Write(LogLevel.Information, LogSource, memory.Describe());
            Set(GameLaunchPhase.Refused, memory.DescribeRefusal());
            return null;
        }

        // The pool's size is asked for when the debugger attaches, so it is set before JIT is.
        _jit.PoolMiB = config.JitPoolMiB ?? JitPool.DefaultMiB;
        _jit.Refresh();
        if (_jit.Status is not { State: JitState.Ready } ready)
        {
            Set(GameLaunchPhase.NeedsJit, "Enable JIT, then start the game again.");
            return null;
        }

        // The pool is fixed for the life of the process (C-0006 step 8), so a pool that was mapped
        // earlier, at the default size or for another title, is the one this launch gets. Only a
        // pool that was asked for at less than the title's size is refused: one that was asked for
        // at its size (JIT enabled from this game's page) is what a restart would give again, even
        // when the host granted less, by its limits at the time, or the limit has grown since.
        var mapped = ready.PoolMiB;
        if (mapped > 0)
        {
            var wanted = LaunchMemoryCheck.PoolMiB((int?)config.JitPoolMiB, _host.GetMemoryStatus().Budget.LimitBytes);
            if (config.JitPoolMiB is { } asked && ready.RequestedMiB != 0 && ready.RequestedMiB < asked && mapped < wanted)
            {
                _log.Write(
                    LogLevel.Warning,
                    LogSource,
                    $"JIT is ready with a pool of {mapped} MiB, asked for at {ready.RequestedMiB} MiB, and the title needs {wanted} MiB.");
                Set(
                    GameLaunchPhase.Refused,
                    "JIT was enabled with a smaller code pool than this game needs. Close Paneport, open it again and enable JIT from this game's page.");
                return null;
            }

            if (mapped < wanted)
            {
                _log.Write(
                    LogLevel.Warning,
                    LogSource,
                    $"JIT is ready with a pool of {mapped} MiB, below the {wanted} MiB that the title asks for; it was asked for at {ready.RequestedMiB} MiB, so a restart would not give more.");
            }
            else if (mapped != wanted)
            {
                _log.Write(LogLevel.Information, LogSource, $"JIT is ready with a pool of {mapped} MiB; the title would ask for {wanted} MiB.");
            }
        }

        // A game needs the memory and the cores, as for the downloads of the library.
        Dock?.Download.Cancel(DockTexts.DownloadStoppedForGame);
        Set(GameLaunchPhase.Preparing, "Preparing the Windows files.");
        _screenHeld = true;
        await _screen.HoldLandscapeAsync(cancellationToken);
        var prefix = await _prefixes.InstallAsync(config.PrefixName, cancellationToken);
        if (!prefix.PrefixExists)
        {
            Set(GameLaunchPhase.Failed, prefix.Outcome == PrefixInstallOutcome.NoTemplate
                ? "This build has no Windows files to make a prefix from."
                : $"The Windows files could not be prepared: {prefix.FailureReason}");
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(config.ShaderCacheFolder);
        if (id.Source == TitleSource.Local)
        {
            config = config with { GameBuild = title.Device.Entry?.Id.ExeSha256 is [var build, ..] ? build : null };
        }

        // What the session record says besides the settings in the configuration.
        config = config with
        {
            ScanCost = steam?.ScanCost,
            LastDownload = steam?.LastDownload,
        };

        // The session's start publishes every drive letter that the prefix holds, so the drive of an
        // earlier Dock session goes before every session. One that cannot be removed would show another
        // title's files to this game, so no game starts with it.
        var prefixFolder = _prefixes.PathOf(config.PrefixName);
        if (Dock is { } services && !services.Drive.Remove(prefixFolder))
        {
            Set(GameLaunchPhase.Failed, DockTexts.DriveNotRemoved);
            return null;
        }

        if (dockPlan is not null && !await PrepareDockAsync(dockPlan, prefixFolder, cancellationToken))
        {
            return null;
        }

        // The size of the screen becomes the game's monitor now. iOS may have refused the first turn, and a
        // return to the app during the preparation can show the screen upright for a moment.
        await _screen.HoldLandscapeAsync(cancellationToken);

        // The touch mode of the record is read last, right before the game screen reads the same setting,
        // because everything above, a Dock title's client and sign-off too, can take longer than a change
        // of it.
        var touchMode = (await _settings.LoadAsync(cancellationToken)).TouchMouseMode;
        return (config with { TouchMode = touchMode }, prefixFolder);
    }

    // Steps 7 and 8 of docs/design/dock-host.md section 4.1: the client, Valve's cached state and the
    // library drive, then the sign-off and the token. Once _dockRun is set, every way out goes through
    // LeaveDockAsync.
    private async Task<bool> PrepareDockAsync(DockPlan plan, string prefixFolder, CancellationToken cancellationToken)
    {
        var dock = plan.Services;
        Set(GameLaunchPhase.Preparing, DockTexts.PreparingClient);
        var client = await dock.Client.PrepareAsync(plan.BuildId, prefixFolder, cancellationToken);
        if (client != DockClientOutcome.Ready)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Preparing Valve's client ended with {client}.");
            if (client == DockClientOutcome.PackagesUnusable)
            {
                // The title page then offers the package that does not match again.
                await dock.Download.DiscardMismatchesAsync(plan.BuildId, cancellationToken);
            }

            Set(
                client == DockClientOutcome.Failed ? GameLaunchPhase.Failed : GameLaunchPhase.Refused,
                DockTexts.Describe(client));

            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        _ = CleanValveCache(prefixFolder);
        var run = _dockRun = new DockRun(dock, prefixFolder);
        try
        {
            dock.Drive.Create(prefixFolder, plan.Install);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return await RefuseDockAsync("Making the library drive", exception, DockTexts.DriveNotMade);
        }

        Set(GameLaunchPhase.Preparing, DockTexts.SigningOff);
        try
        {
            run.Lease = await dock.Handoff.SignOffForDockAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCancel(exception, cancellationToken))
        {
            return await RefuseDockAsync("Signing off for the Dock session", exception, DockTexts.SignOffFailed);
        }

        cancellationToken.ThrowIfCancellationRequested();
        DockTokenHandover handover;
        try
        {
            handover = await dock.Handoff.HandTokenOverAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCancel(exception, cancellationToken))
        {
            return await RefuseDockAsync("Handing over the token", exception, DockTexts.TokenNotHandedOver);
        }

        if (handover != DockTokenHandover.HandedOver)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Handing over the token ended with {handover}.");
            await LeaveDockAsync();
            if (handover == DockTokenHandover.NothingSaved)
            {
                // The user signed out since the first check.
                Set(GameLaunchPhase.Refused, DockTexts.NotSignedIn);
            }
            else
            {
                Set(GameLaunchPhase.Failed, DockTexts.TokenNotHandedOver);
            }

            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    // Whether an exception is the answer to a cancellation that the caller asked for. A time limit deep in
    // the network code or in a store ends in the same exception, and is a failure like any other.
    private static bool IsCancel(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;

    private async Task<bool> RefuseDockAsync(string what, Exception exception, string message)
    {
        _log.Write(LogLevel.Warning, LogSource, $"{what} failed with {exception.GetType().Name}.");
        await LeaveDockAsync();
        Set(GameLaunchPhase.Failed, message);
        return false;
    }

    // Undoes what a Dock launch did, once no session runs any more or none started: the host's token, the
    // library drive and the lease, in this order. It never throws. The part before the lease's own work
    // runs at once, so a caller that cannot wait need not. The phase must still be a busy one, so that no
    // other launch starts meanwhile.
    private async Task LeaveDockAsync()
    {
        if (_dockRun is not { } run)
        {
            return;
        }

        _dockRun = null;
        ClearToken(run);
        try
        {
            _ = run.Services.Drive.Remove(run.PrefixFolder);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Removing the library drive failed with {exception.GetType().Name}.");
        }

        if (run.Lease is { } lease)
        {
            try
            {
                await lease.DisposeAsync();
            }
            catch (Exception exception)
            {
                _log.Write(LogLevel.Warning, LogSource, $"Ending the Dock lease failed with {exception.GetType().Name}.");
            }
        }
    }

    // The channel does not throw; a fault in it must not keep the rest from being undone.
    private void ClearToken(DockRun run)
    {
        try
        {
            run.Services.Tokens.Clear();
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Clearing the token failed with {exception.GetType().Name}.");
        }
    }

    private async Task StartAsync(GameSessionConfig config, string prefixFolder)
    {
        Config = config;
        ExitCode = null;
        Cleanup = default;
        _sessionPrefixFolder = prefixFolder;
        Set(GameLaunchPhase.Starting, "Starting the Windows session.");
        await _screen.ShowAsync(config.Graphics);
        try
        {
            _session.Start(config, prefixFolder);
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Starting the session failed ({exception.Status}).");
            HideScreen();
            await LeaveDockAsync();
            switch (exception.Status)
            {
                case JitNotReady:
                    _jit.Refresh();
                    Set(GameLaunchPhase.NeedsJit, "JIT is not ready. Enable JIT, then start the game again.");
                    break;
                case SessionExists:
                    _launchSession.MarkUsed(SessionUser.Game);
                    Set(GameLaunchPhase.Ended, "A session has already run since Paneport was opened.");
                    break;
                case { } status when s_refusedBeforeStart.Contains(status):
                    Set(GameLaunchPhase.Failed, $"The Windows session could not start ({status}).");
                    break;
                default:
                    _launchSession.MarkUsed(SessionUser.Game);
                    Set(GameLaunchPhase.Ended, $"The Windows session could not start ({exception.Status}).");
                    break;
            }

            return;
        }

        _startedSession = true;
        _launchSession.MarkUsed(SessionUser.Game);
        Set(GameLaunchPhase.Launching, _dockRun is null ? "Starting the game." : DockTexts.PreparingGame);
        _processes = new GameProcessTracker(_time);
        ulong process;
        try
        {
            process = await _session.LaunchAsync(config);
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Launching the program failed ({exception.Status}).");
            await EndAfterFailureAsync(_dockRun is null
                ? $"The game's program could not start ({exception.Status})."
                : DockTexts.Fault);
            return;
        }

        if (Phase != GameLaunchPhase.Launching)
        {
            // The session ended while the program started.
            return;
        }

        _process = process;
        if (_dockRun is { } run)
        {
            run.Tracker.HostProcess = process;
            Set(GameLaunchPhase.Running, run.Tracker.TitleRan ? string.Empty : DockTexts.PreparingGame);
            Started?.Invoke(this, config);
            if (run.Tracker.SessionEnded)
            {
                EndDockSession(run);
            }

            return;
        }

        Set(GameLaunchPhase.Running, string.Empty);
        Started?.Invoke(this, config);

        // A program can exit before the call that launched it returns here.
        EndWithTheProgram();
    }

    private void OnHostEvent(object? sender, HostEventInfo hostEvent)
    {
        // In every phase: when the app stops the session, this event arrives after the stop has returned.
        if (hostEvent is { Kind: SessionEvents.SessionEnded, LeftBehind: > 0 } && _startedSession)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                string.Create(CultureInfo.InvariantCulture, $"Processes that the session left behind: {hostEvent.LeftBehind}."));
            Notice = LeftBehindNotice;
        }

        if (_dockRun is { } run)
        {
            OnDockEvent(run, hostEvent);
            return;
        }

        _processes.Observe(hostEvent);
        switch (hostEvent.Kind)
        {
            case SessionEvents.ProcessExited when Phase == GameLaunchPhase.Running:
                EndWithTheProgram();
                break;
            case SessionEvents.SessionEnded when Phase is GameLaunchPhase.Launching or GameLaunchPhase.Running:
                // A launch that fails reports an exit of the program too, which says nothing of a game. The
                // exit code counts once the launch has returned, or once the program ran.
                if (Phase == GameLaunchPhase.Running || _processes.ProgramStarted)
                {
                    ExitCode = _processes.ExitCode;
                }

                BeginStop(hostEvent.Code != 0
                    ? string.Create(CultureInfo.InvariantCulture, $"The Windows session ended with status {hostEvent.Code}.")
                    : ExitCode is { } code ? ExitMessage(code)
                    : "The Windows session ended.");
                break;
            default:
                break;
        }
    }

    // The end of the launched program ends the session, unless one of its programs started another one: a
    // launcher ends once its game runs. The session then goes on until the host says that it has ended
    // (C-0005 section 2). A program that another one starts is known before that other one's end is.
    private void EndWithTheProgram()
    {
        if (_processes is { HasChildren: false, ProgramExitCode: { } code })
        {
            ExitCode = code;
            BeginStop(ExitMessage(code));
        }
    }

    // A Dock launch ends with its session, not with the launched program, which is the Dock host. The end
    // of the session can arrive before the launch call has returned the Dock host's handle; StartAsync
    // then goes on from here.
    private void OnDockEvent(DockRun run, HostEventInfo hostEvent)
    {
        run.Tracker.Observe(hostEvent);
        if (run.Tracker.SessionEnded)
        {
            FinishQuit();
        }

        if (Phase != GameLaunchPhase.Running)
        {
            return;
        }

        if (run.Tracker.SessionEnded)
        {
            EndDockSession(run);
        }
        else if (run.Tracker.TitleRan && Message.Length > 0)
        {
            Set(GameLaunchPhase.Running, string.Empty);
        }
    }

    private void EndDockSession(DockRun run)
    {
        var ending = run.Tracker.Ending(playerStopped: false);
        _log.Write(
            LogLevel.Information,
            LogSource,
            string.Create(
                CultureInfo.InvariantCulture,
                $"The Dock session ended: a title ran {ending.TitleRan}, Dock host exit {(DockExitCode?)ending.HostExitCode} first {ending.HostEndedFirst}, status {ending.SessionStatus}."));
        ExitCode = ending.ExitCode;
        BeginStop(ending.Describe());
    }

    // Shows that the session stops, then stops it once the screen had a chance to draw. A session
    // stops once: the first cause and its message stay when another one arrives, such as a failed
    // launch call after the session ended during it. The phase check is enough because a run has one
    // session (CanLaunch needs !SessionUsed), and every launch resets the phase through Set(Checking).
    private void BeginStop(string message)
    {
        if (Phase is GameLaunchPhase.Stopping or GameLaunchPhase.Ended)
        {
            return;
        }

        Set(GameLaunchPhase.Stopping, message);
        _dispatcher.PostBackground(() => FinishStop(message));
    }

    private async Task EndAfterFailureAsync(string message)
    {
        if (_startedSession)
        {
            BeginStop(message);
        }
        else
        {
            HideScreen();
            await LeaveDockAsync();
            Set(GameLaunchPhase.Failed, message);
        }
    }

    private void FinishStop(string message)
    {
        var stopped = false;
        try
        {
            _session.Stop();
            stopped = true;
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Stopping the session failed ({exception.Status}).");
        }
        catch (Exception exception) when (_dockRun is not null)
        {
            // The token must go whatever happens here.
            _log.Write(LogLevel.Warning, LogSource, $"Stopping the session failed with {exception.GetType().Name}.");
        }

        if (stopped)
        {
            Cleanup = CleanValveCache(_sessionPrefixFolder);

            // The lease signs the Steam service on again by itself; nothing here waits for it.
            _ = LeaveDockAsync();
        }
        else if (_dockRun is { } run)
        {
            // Valve's client may still be signed in, so Paneport stays signed off and the drive stays; the
            // next launch of the app removes it.
            ClearToken(run);
            message += Environment.NewLine + DockTexts.CloseNow;
        }

        _process = null;
        HideScreen();
        Set(GameLaunchPhase.Ended, message);
        Finished?.Invoke(this, EventArgs.Empty);
    }

    // C-0007 section 3: Valve's cached login state in the session's prefix goes once the session has
    // stopped, never while it runs; a session whose stop failed may still run, so the next launch of the
    // app cleans it. This runs after every session, a Direct one too, where it finds nothing, and before a
    // Dock session. A failure never changes how the session ends.
    private SessionCleanup CleanValveCache(string? prefixFolder)
    {
        if (prefixFolder is null)
        {
            return default;
        }

        try
        {
            return new SessionCleanup(SessionCleanupState.Ran, _valveCache.CleanPrefix(prefixFolder));
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Cleaning Valve's cached login state failed with {exception.GetType().Name}.");
            return new SessionCleanup(SessionCleanupState.Threw, default);
        }
    }

    private void HideScreen()
    {
        if (_screenHeld)
        {
            _screenHeld = false;
            _screen.Hide();
        }
    }

    // Whether a failed start of a session with this status leaves the app without one to start.
    internal static bool StatusUsesSession(string? status) =>
        status is null || (status != JitNotReady && !s_refusedBeforeStart.Contains(status));

    // Also how a Dock session's title ended.
    internal static string ExitMessage(long code) => code switch
    {
        0 => "The game ended.",
        > 255 or < 0 => string.Create(
            CultureInfo.InvariantCulture, $"The game stopped with exit code 0x{unchecked((uint)code):X8}."),
        _ => string.Create(CultureInfo.InvariantCulture, $"The game ended with exit code {code}."),
    };

    private void Set(GameLaunchPhase phase, string message)
    {
        Message = message;
        Phase = phase;
        OnPropertyChanged(nameof(CanLaunch));
    }

    // What a Dock launch goes on with after its checks.
    private sealed record DockPlan(DockServices Services, SteamInstall Install, string BuildId);

    // A Dock launch from its first change on the disk to the end of its session.
    private sealed class DockRun(DockServices services, string prefixFolder)
    {
        public DockServices Services { get; } = services;

        public string PrefixFolder { get; } = prefixFolder;

        public DockSessionTracker Tracker { get; } = new(services.IsTitleProcess);

        // What Paneport's Steam service gave when it signed off.
        public IAsyncDisposable? Lease { get; set; }
    }
}

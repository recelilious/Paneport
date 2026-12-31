// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Dock;
using Paneport.Core.Files;
using Paneport.Core.Heat;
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
    public static string LeftBehindNotice => LaunchTexts.LeftBehind;

    /// <summary>
    /// How long Quit on the Dock path waits for the end of the session, before it stops the session all the
    /// same: the 5 s that the Dock host has to sign off and the runtime's wait for threads, with room.
    /// </summary>
    public static readonly TimeSpan QuitBound = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long Quit on the Direct path waits for a game that it asked to close, before it ends the game.
    /// </summary>
    public static readonly TimeSpan CloseBound = TimeSpan.FromSeconds(5);

    private static string QuitMessage => LaunchTexts.Quit;
    private static string AskingMessage => LaunchTexts.AskingToClose;
    private static string NoPictureMessage => LaunchTexts.NoPicture;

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
    private readonly IOwnRateStore? _ownRates;
    private readonly string _shaderCacheRoot;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly ISteamLaunchSource? _steam;
    private readonly IValveClientCacheCleaner _valveCache;
    private readonly LaunchSession _launchSession;
    private readonly FileWorkGate? _files;
    private readonly ControlPresetStore? _ownPresets;
    private readonly IFrameSource? _frames;
    private readonly IGameCloseRequest? _closer;
    private DockRun? _dockRun;
    private GameProcessTracker _processes;
    private string? _sessionPrefixFolder;
    private ulong? _process;

    // Whether the screen is held in landscape for a launch or shows its game, so that it has to be hidden.
    private bool _screenHeld;

    // The message of a Quit on the Dock path that waits for the end of the session, and its bound.
    private Func<string>? _quitMessage;
    private ITimer? _quitTimer;

    // The wait of a Quit on the Direct path for the game to close.
    private ITimer? _closeTimer;

    // How many presents there were when the session started, or null when that is not known.
    private ulong? _presentsAtStart;

    // What says why a session on the Direct path ended: its captured lines, and for a program that failed to
    // start the code that the host's message gave. Null on the Dock path and after a Quit.
    private EndReasonCollector? _reasons;
    private bool _startFailed;
    private long? _startExitCode;

    // What Notice holds: a cause that was found only after the end, and a process that was left behind.
    private string? _lateCause;
    private bool _leftBehind;

    // Whether the launch flow itself started a session, which it then has to stop. SessionUsed is also
    // true when something else of the app used the launch's one session.
    private bool _startedSession;

    // What a start without Steam carries, its checks passed, or null for every other launch.
    private SteamStartWithoutSteam? _withoutSteam;

    /// <summary>Creates the flow.</summary>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="importer">Classifies a local title again before it starts.</param>
    /// <param name="host">The native host, for the memory check and the session's events.</param>
    /// <param name="jit">The JIT flow.</param>
    /// <param name="prefixes">Makes the title's prefix.</param>
    /// <param name="session">The host's session calls.</param>
    /// <param name="screen">The game screen.</param>
    /// <param name="settings">The app's settings, for the points of the custom heat preset.</param>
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
    /// <param name="frames">
    /// The times of the presents, which say whether a game that ended with 0 showed a picture; null where
    /// there are none to read.
    /// </param>
    /// <param name="closer">
    /// Asks a game to close before Quit ends it on the Direct path; null where nothing can ask.
    /// </param>
    /// <param name="ownRates">Where the games' own rates are kept; null where none are.</param>
    /// <param name="files">What a launch passes before it reads or uses files; null where nothing else changes them.</param>
    /// <param name="ownPresets">The user's own control presets; null where there are none.</param>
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
        LaunchSession? launchSession = null,
        IFrameSource? frames = null,
        IGameCloseRequest? closer = null,
        IOwnRateStore? ownRates = null,
        FileWorkGate? files = null,
        ControlPresetStore? ownPresets = null)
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
        _frames = frames;
        _closer = closer;
        _ownRates = ownRates;
        _files = files;
        _ownPresets = ownPresets;
        SessionUsed = _launchSession.IsUsed;
        _launchSession.Changed += (_, _) =>
        {
            SessionUsed = _launchSession.IsUsed;
            OnPropertyChanged(nameof(CanLaunch));
        };
        _jit.Changed += (_, _) =>
        {
            // A launch that waited for JIT can be asked for again.
            if (Phase == GameLaunchPhase.NeedsJit && _jit.Status is { State: JitState.Ready })
            {
                Set(GameLaunchPhase.Idle, () => string.Empty);
            }
        };
        _host.EventReceived += OnHostEvent;
        _host.LinesReceived += OnLines;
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

    // Message in English, which the session's record keeps in every language.
    internal string RecordMessage { get; private set; } = string.Empty;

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
    /// Gets why the latest launch was refused as a start without Steam, or null. It is set before
    /// <see cref="Phase"/> becomes <see cref="GameLaunchPhase.Refused"/> and holds until the next
    /// launch, for the page of <see cref="Title"/>.
    /// </summary>
    public SteamStartRefusal? StartRefusal { get; private set; }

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
    /// Gets why the game of this session ended, or null when no cause is known. It can become known after
    /// <see cref="Phase"/> became <see cref="GameLaunchPhase.Ended"/>; <see cref="Notice"/> then says it.
    /// </summary>
    public EndReason? Cause { get; private set; }

    /// <summary>Gets how a game that the player quit on the Direct path ended, or null without such a quit.</summary>
    public GameQuit? QuitEnding { get; private set; }

    // Whether the session that runs takes the Dock path.
    internal bool IsDockPath => _dockRun is not null;

    // Whether the title is the check program that the app brings, and not one of the user's under its identity.
    internal bool IsBuiltIn(TitleId id) => _importer.IsGameCheck(id);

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
        // A title that goes with its Windows files gets no new ones from a start meanwhile.
        if (!CanLaunch || IsRemovingWindowsFiles(id) || !_launchSession.TryHold(SessionUser.Game))
        {
            return;
        }

        Title = id;
        StartRefusal = null;
        _withoutSteam = null;
        ForgetGuess();
        Set(GameLaunchPhase.Checking, () => LaunchTexts.CheckingGame);
        try
        {
            // The phase says from here on that the files are in use, so once this has passed, none of them moves.
            if (_files is not null)
            {
                await _files.PassAsync(cancellationToken);
            }

            if (await PrepareAsync(id, cancellationToken) is not { } ready)
            {
                return;
            }

            // The last read can end at the moment in which the launch is given up.
            cancellationToken.ThrowIfCancellationRequested();
            await StartAsync(ready.Config, ready.PrefixFolder);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !_startedSession)
        {
            await LeaveDockAsync();
            Set(GameLaunchPhase.Idle, () => string.Empty);
            throw;
        }
        catch (ImportException exception)
        {
            await LeaveDockAsync();
            Set(GameLaunchPhase.Failed, () => exception.Message);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, LogSource, $"The launch failed with {exception.GetType().Name}.");
            await EndAfterFailureAsync(() => LaunchTexts.CouldNotStart(exception.GetType().Name));
        }
        finally
        {
            // A start without Steam that got no session lets the downloads go on. After a session
            // the hold stays, as GameDownloadHold's does.
            if (!_startedSession)
            {
                await ReleaseDownloadsAsync();
            }

            // Nothing happens here once the session was used.
            _launchSession.Release(SessionUser.Game);
            if (!_startedSession)
            {
                HideScreen();
            }
        }
    }

    private async Task ReleaseDownloadsAsync()
    {
        if (_withoutSteam is not { } start)
        {
            return;
        }

        _withoutSteam = null;
        try
        {
            await start.DownloadsHeld.DisposeAsync();
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Releasing the downloads failed with {exception.GetType().Name}.");
        }
    }

    /// <summary>
    /// Gives up a launch that waits for JIT. It does nothing in any other phase.
    /// </summary>
    public void ForgetWaitingLaunch()
    {
        if (Phase == GameLaunchPhase.NeedsJit)
        {
            Set(GameLaunchPhase.Idle, () => string.Empty);
        }
    }

    /// <summary>
    /// Quits the running game, as the menu asks. On the Direct path it first asks the game to close and
    /// waits <see cref="CloseBound"/> for the session's programs to end. When the time is over, on a second
    /// call meanwhile, or when the game cannot be asked, it terminates the launched program if it still
    /// runs, then stops the session, which ends every program that it started. On the Dock path the stop
    /// alone ends every process, because the launched one is the Dock host, and the title would lose its
    /// client first.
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

        if (_closeTimer is not null)
        {
            EndQuit(GameQuit.Again, process);
            return;
        }

        if (_closer is null || !_closer.TryAskToClose())
        {
            EndQuit(GameQuit.Direct, process);
            return;
        }

        _closeTimer = _time.CreateTimer(
            _ => _dispatcher.Post(EndUnclosedGame), null, CloseBound, Timeout.InfiniteTimeSpan);
        Set(GameLaunchPhase.Running, () => AskingMessage);
    }

    // The bound of a Quit is over. The session may have ended meanwhile.
    private void EndUnclosedGame()
    {
        if (_closeTimer is not null && Phase == GameLaunchPhase.Running && _process is { } process)
        {
            EndQuit(GameQuit.Timeout, process);
        }
    }

    private void EndQuit(GameQuit ending, ulong process)
    {
        StopWaitingForClose();
        NoteQuit(ending);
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

        BeginStop(() => QuitMessage);
    }

    // An end that the player asked for has no cause to look for.
    private void NoteQuit(GameQuit ending)
    {
        QuitEnding = ending;
        _reasons = null;
    }

    private void StopWaitingForClose()
    {
        _closeTimer?.Dispose();
        _closeTimer = null;
    }

    // The Dock host gets its time to sign off, and the UI thread does not wait for it: the host only begins to
    // end the session, and its session-ended event, or the end of the bound, brings the stop that joins it.
    private void QuitDock(DockRun run)
    {
        _playerStopped = true;
        _quitMessage = run.Tracker.Ending(playerStopped: true).Describe;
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
            _withoutSteam = prepared.WithoutSteam;
            title = prepared.Title;

            // A start without Steam goes on only with its checks made.
            var isUnchecked = prepared.Decision.Verdict == SteamLaunchVerdict.WithoutSteam && _withoutSteam is null;
            if (Dock is { } dock && prepared is { Decision.Verdict: SteamLaunchVerdict.Dock, Install: { } dockInstall })
            {
                var readiness = await dock.Readiness.CheckAsync(title.Effective, cancellationToken);
                if (readiness is not { CanStart: true, BuildId: { } buildId })
                {
                    Set(GameLaunchPhase.Refused, () => readiness.Text);
                    return null;
                }

                dockPlan = new DockPlan(dock, dockInstall, buildId);
                var locale = LocaleOf(title.Effective);
                (config, problem) = DockLaunchRequest.Create(
                    title, dockInstall, dock.HostFolder, locale, _shaderCacheRoot, refreshRate, pixels);
            }
            else if (prepared.Refusal is { } refusal)
            {
                LogRefusedWithoutSteam(refusal.Kind.ToString(), prepared.Compared);
                StartRefusal = refusal;
                Set(GameLaunchPhase.Refused, () => refusal.Text);
                return null;
            }
            else if (!prepared.Decision.CanLaunch || prepared.Install is null || isUnchecked)
            {
                if (title.Effective.WithoutSteam)
                {
                    LogRefusedWithoutSteam(prepared.Decision.Verdict.ToString(), prepared.Compared);
                }

                Set(GameLaunchPhase.Refused, () => string.Join(Environment.NewLine, LaunchRefusal.Reasons(prepared.Decision)));
                return null;
            }
            else
            {
                _choseProgram = _withoutSteam is null && title.Device.Entry?.Executable?.Path is { } chosen
                    && chosen != title.Bundled.Entry?.Executable?.Path;
                (config, problem) = DirectLaunchRequest.Create(
                    prepared.Decision, title, prepared.Install, LocaleOf(title.Effective), _shaderCacheRoot, refreshRate, pixels);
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
                refusal = [LaunchTexts.CannotStartSteamGames];
            }

            if (refusal.Count > 0)
            {
                Set(GameLaunchPhase.Refused, () => string.Join(Environment.NewLine, refusal));
                return null;
            }

            if (id.Source == TitleSource.Local)
            {
                await ReadForTheEndAsync(id, title.Effective.Drm?.SteamStub == true, cancellationToken);
            }

            (config, problem) = GameSessionConfig.Create(
                title.Effective, _importer.InstallFolderOf(id), LocaleOf(title.Effective), _shaderCacheRoot, refreshRate, pixels);
        }

        if (config is null)
        {
            // Its checks passed, and the settings of the start refuse it, such as one that names a
            // variable of Steam's.
            if (_withoutSteam is { } unstarted)
            {
                LogRefusedWithoutSteam("LaunchSettings", unstarted.Files);
            }

            Set(GameLaunchPhase.Refused, () => problem!);
            return null;
        }

        if (dockPlan is null)
        {
            await ReadGraphicsAsync(config, cancellationToken);
        }

        // The session leaves out a cap that does not divide the screen's refresh rate, and one that cannot
        // be checked because the screen has none to give (compat-db.md section 8), and the launch goes on
        // without it. The line says which of the two it was.
        // A cap at the screen's rate or above it is no limit, and is dropped without a line.
        if (title.Effective.FrameRateCap is { } entryCap && config.Graphics.FrameRateCap is null
            && !GameGraphics.HoldsNothingBack(entryCap, refreshRate))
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
            Set(GameLaunchPhase.Refused, () => memory.DescribeRefusal());
            return null;
        }

        // The pool's size is asked for when the debugger attaches, so it is set before JIT is.
        _jit.PoolMiB = config.JitPoolMiB ?? JitPool.DefaultMiB;
        _jit.Refresh();
        if (_jit.Status is not { State: JitState.Ready } ready)
        {
            Set(GameLaunchPhase.NeedsJit, () => LaunchTexts.EnableJitFirst);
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
                Set(GameLaunchPhase.Refused, () => LaunchTexts.PoolTooSmall);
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
        Set(GameLaunchPhase.Preparing, () => LaunchTexts.PreparingWindowsFiles);
        _screenHeld = true;
        await _screen.HoldLandscapeAsync(cancellationToken);
        var prefix = await _prefixes.InstallAsync(config.PrefixName, cancellationToken);
        if (!prefix.PrefixExists)
        {
            Set(GameLaunchPhase.Failed, () => prefix.Outcome == PrefixInstallOutcome.NoTemplate
                ? LaunchTexts.NoWindowsTemplate
                : LaunchTexts.WindowsFilesNotPrepared(prefix.FailureReason ?? string.Empty));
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
            Set(GameLaunchPhase.Failed, () => DockTexts.DriveNotRemoved);
            return null;
        }

        if (dockPlan is not null && !await PrepareDockAsync(dockPlan, prefixFolder, cancellationToken))
        {
            return null;
        }

        // The size of the screen becomes the game's monitor now. iOS may have refused the first turn, and a
        // return to the app during the preparation can show the screen upright for a moment.
        await _screen.HoldLandscapeAsync(cancellationToken);

        // The settings of the session and of its record are read last, right before the game screen takes
        // the touch mouse, because everything above, a Dock title's client and sign-off too, can take longer
        // than a change of them.
        var latest = (await _compat.LoadAsync(id, cancellationToken)).Effective;
        var settings = await _settings.LoadAsync(cancellationToken);
        config = config with
        {
            Controls = latest.Play.Controls ?? ControlsMode.Auto,
            Presets = _ownPresets is null
                ? config.Presets
                : await TitleControlPresets.FindAsync(id, latest.ControlPresets, _ownPresets, cancellationToken),
            IsTouchMouseExplained = settings.TouchMouseExplained,
            IsKeyboardAtTheTop = settings.KeyboardAtTheTop,
            KeyboardOpacity = settings.KeyboardOpacity,
            IsDeveloperModeOn = settings.DeveloperMode,
            HeatPreset = latest.HeatPreset ?? HeatPreset.Balanced,
            CustomHeatPoints = settings.CustomHeatPoints,
            OwnRate = _ownRates is null || config.Graphics.FrameRateCap is not null
                ? 0
                : await _ownRates.LoadAsync(config.Id, cancellationToken),
        };

        var used = config.Presets.Of(config.Presets.Kind);
        var areControlsOff = !TitlePlaySettings.ShowsOnScreenControls(config.Controls);
        config = config with
        {
            TouchMouse = used.Preset.TouchMouseFor(
                used.Preset.SendsGamepadAlone && !areControlsOff, !used.TouchMouse, isAlwaysMouse: areControlsOff),
        };

        // A preset that leaves room for its controls makes the picture, and so the game's monitor, smaller. Where
        // the controls are turned off there is nothing to leave room for.
        if (!areControlsOff)
        {
            config = config.WithPicture(used.Preset.Picture, pixels);
        }

        // Noted before the start, so that an app that ends during the first play has noted it all the same.
        _ = await NotePrefixAsync(title, title.Effective.Prefix, cancellationToken);
        return (config, prefixFolder);
    }

    // A title keeps the prefix in which it first ran, because its saves lie there: the device layer notes
    // it, and so no later change of a default or of the reviewed entry moves the title (C-0008 section 5).
    // False when the note could not be written.
    private async Task<bool> NotePrefixAsync(CompatTitle title, PrefixMode prefix, CancellationToken cancellationToken)
    {
        // A file that this build cannot read stays as it is.
        if (title.Device.Status == TitleEntryStatus.Rejected || title.Device.Entry?.Prefix is not null)
        {
            return true;
        }

        var id = title.Effective.Id;
        try
        {
            await _compat.Device.UpdateAsync(
                id,
                entry => entry is not null
                    ? entry.Prefix is null ? entry with { Prefix = prefix } : null
                    : TitleEntry.NewForDevice(id, title.Bundled.Entry) is { } made ? made with { Prefix = prefix } : null,
                cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A game starts anyway. The app's next start notes it, by the folder in which it ran
            // (PlayedPrefixNotes).
            _log.Write(LogLevel.Warning, LogSource, $"Noting the title's prefix failed with {exception.GetType().Name}.");
            return false;
        }
    }

    // The language that a title's session hands to Wine (C-0005 section 2).
    private static string LocaleOf(EffectiveTitleSettings title) => title.Play.Locale ?? AppSettings.Default.Locale;

    // Steps 7 and 8 of docs/design/dock-host.md section 4.1: the client, Valve's cached state and the
    // library drive, then the sign-off and the token. Once _dockRun is set, every way out goes through
    // LeaveDockAsync.
    private async Task<bool> PrepareDockAsync(DockPlan plan, string prefixFolder, CancellationToken cancellationToken)
    {
        var dock = plan.Services;
        Set(GameLaunchPhase.Preparing, () => DockTexts.PreparingClient);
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
                () => DockTexts.Describe(client));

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
            return await RefuseDockAsync("Making the library drive", exception, () => DockTexts.DriveNotMade);
        }

        Set(GameLaunchPhase.Preparing, () => DockTexts.SigningOff);
        try
        {
            run.Lease = await dock.Handoff.SignOffForDockAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCancel(exception, cancellationToken))
        {
            return await RefuseDockAsync("Signing off for the Dock session", exception, () => DockTexts.SignOffFailed);
        }

        cancellationToken.ThrowIfCancellationRequested();
        DockTokenHandover handover;
        try
        {
            handover = await dock.Handoff.HandTokenOverAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCancel(exception, cancellationToken))
        {
            return await RefuseDockAsync("Handing over the token", exception, () => DockTexts.TokenNotHandedOver);
        }

        if (handover != DockTokenHandover.HandedOver)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Handing over the token ended with {handover}.");
            await LeaveDockAsync();
            if (handover == DockTokenHandover.NothingSaved)
            {
                // The user signed out since the first check.
                Set(GameLaunchPhase.Refused, () => DockTexts.NotSignedIn);
            }
            else
            {
                Set(GameLaunchPhase.Failed, () => DockTexts.TokenNotHandedOver);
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

    private async Task<bool> RefuseDockAsync(string what, Exception exception, Func<string> message)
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

    // A refused start without Steam, for the log: the check that refused it and what the comparison
    // of the program files said and cost, where it ran. No path or name of the game
    // (start-without-steam.md section 5).
    private void LogRefusedWithoutSteam(string check, ProgramFilesComparison? compared) => _log.Write(
        LogLevel.Information,
        LogSource,
        compared is null
            ? $"A start without Steam was refused by the check {check}, before its program files were compared."
            : string.Create(
                CultureInfo.InvariantCulture,
                $"A start without Steam was refused by the check {check}. Comparing its program files said {compared.Verdict} and took {compared.Milliseconds} ms, {compared.Files} files, {compared.BytesRead} bytes read."));

    private async Task StartAsync(GameSessionConfig config, string prefixFolder)
    {
        Config = config;
        ExitCode = null;
        Cleanup = default;
        Cause = null;
        QuitEnding = null;
        _reasons = _dockRun is null ? new EndReasonCollector() : null;
        _startFailed = false;
        _startExitCode = null;
        _presentsAtStart = _dockRun is null ? ReadPresents() : null;
        _sessionPrefixFolder = prefixFolder;
        Set(GameLaunchPhase.Starting, () => LaunchTexts.StartingWindows);
        await _screen.ShowAsync(config.Graphics, config.TouchMouse);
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
                    Set(GameLaunchPhase.NeedsJit, () => LaunchTexts.JitNotReady);
                    break;
                case SessionExists:
                    _launchSession.MarkUsed(SessionUser.Game);
                    End = new(GameEndKind.NotStarted, LaunchTexts.SessionAlreadyRan);
                    Set(GameLaunchPhase.Ended, () => LaunchTexts.SessionAlreadyRan);
                    break;
                case { } status when s_refusedBeforeStart.Contains(status):
                    Set(GameLaunchPhase.Failed, () => LaunchTexts.WindowsCouldNotStart($"{exception.Status}"));
                    break;
                default:
                    _launchSession.MarkUsed(SessionUser.Game);
                    End = new(GameEndKind.NotStarted, LaunchTexts.WindowsCouldNotStart($"{exception.Status}"));
                    Set(GameLaunchPhase.Ended, () => LaunchTexts.WindowsCouldNotStart($"{exception.Status}"));
                    break;
            }

            return;
        }

        _startedSession = true;
        _launchSession.MarkUsed(SessionUser.Game);
        if (_withoutSteam?.Files is { } files)
        {
            // What the comparison cost, with no path or name (start-without-steam.md section 5).
            _log.Write(
                LogLevel.Information,
                LogSource,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"A game was started without Steam. Comparing its program files took {files.Milliseconds} ms, {files.Files} files, {files.BytesRead} bytes read."));
        }

        Set(GameLaunchPhase.Launching, () => _dockRun is null ? LaunchTexts.StartingGame : DockTexts.PreparingGame);
        _processes = new GameProcessTracker(_time);
        ulong process;
        try
        {
            process = await _session.LaunchAsync(config);
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Launching the program failed ({exception.Status}).");
            if (_dockRun is not null)
            {
                await EndAfterFailureAsync(() => DockTexts.Fault);
                return;
            }

            _startFailed = true;
            _startExitCode = EndReasonCollector.ExitCodeIn(exception.Message);
            var startCode = _processes.ProgramExitCode ?? _startExitCode;
            var status = $"{exception.Status}";
            await EndAfterFailureAsync(() => startCode is { } code
                ? LaunchTexts.ProgramExitedAtStart(ExitCodeText(code))
                : LaunchTexts.ProgramNotStarted(status));

            // The session may have ended while the program started.
            TellLateCause();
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
            Set(GameLaunchPhase.Running, () => run.Tracker.TitleRan ? string.Empty : DockTexts.PreparingGame);
            Started?.Invoke(this, config);
            if (run.Tracker.SessionEnded)
            {
                EndDockSession(run);
            }

            return;
        }

        _runningSince = _time.GetTimestamp();
        Set(GameLaunchPhase.Running, () => string.Empty);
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
            _leftBehind = true;
            ShowNotice();
        }

        if (_dockRun is { } run)
        {
            OnDockEvent(run, hostEvent);
            return;
        }

        _processes.Observe(hostEvent);
        if (hostEvent.Kind == SessionEvents.SessionEnded)
        {
            TellLateCause();
        }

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

                _sessionFailed = hostEvent.Code != 0;
                BeginStop(hostEvent.Code != 0
                    ? () => LaunchTexts.WindowsEndedWithStatus(hostEvent.Code)
                    : ExitCode is { } code ? EndMessage(code)
                    : () => LaunchTexts.WindowsEnded);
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
            BeginStop(EndMessage(code));
        }
    }

    // How an end with an exit code is told. A code of 0 after no present at all is told as such, since the
    // player saw no game; a program that draws with GDI alone reports no present either.
    private Func<string> EndMessage(long code) =>
        code == 0 && _presentsAtStart is { } start && ReadPresents() is { } now && now <= start
            ? () => NoPictureMessage
            : () => ExitMessage(code);

    // How many presents there were so far, or null when that cannot be read.
    private ulong? ReadPresents()
    {
        try
        {
            return _frames?.Read(ulong.MaxValue, []).Total;
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the present times failed ({exception.Status}).");
            return null;
        }
    }

    // The cause of the end with what the player can do, once: null while none is known, and after it was told.
    private string? TakeCause()
    {
        if (Cause is not null)
        {
            return null;
        }

        var code = _startFailed ? _processes.ProgramExitCode ?? _startExitCode : ExitCode;
        Cause = _reasons?.Find(code, _startFailed);
        return Cause?.Describe();
    }

    // What happened comes first. For a crash the message says that, and the cause says what to do.
    private Func<string> WithCause(Func<string> message)
    {
        if (TakeCause() is null || Cause is not { } cause)
        {
            return message;
        }

        return cause.Cause == EndCause.Crash
            ? () => UiLanguage.Sentences(message(), cause.Describe())
            : () => UiLanguage.Sentences(cause.Describe(), message());
    }

    // A cause that the last lines or events bring after the end goes into the notice.
    private void TellLateCause()
    {
        if (Phase == GameLaunchPhase.Ended && TakeCause() is { } cause)
        {
            _lateCause = cause;
            ShowNotice();
        }
    }

    private void ShowNotice() => Notice = string.Join(
        Environment.NewLine,
        new[] { _lateCause, _leftBehind ? LeftBehindNotice : null }.OfType<string>());

    private void OnLines(object? sender, IReadOnlyList<HostLogEntry> entries)
    {
        var guess = Guess;
        _reasons?.Add(entries);
        TellLateCause();
        if (Guess != guess)
        {
            OnPropertyChanged(nameof(Guess));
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
            Set(GameLaunchPhase.Running, () => string.Empty);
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
        BeginStop(ending.Describe);
    }

    // Shows that the session stops, then stops it once the screen had a chance to draw. A session
    // stops once: the first cause and its message stay when another one arrives, such as a failed
    // launch call after the session ended during it. The phase check is enough because a run has one
    // session (CanLaunch needs !SessionUsed), and every launch resets the phase through Set(Checking).
    private void BeginStop(Func<string> message)
    {
        if (Phase is GameLaunchPhase.Stopping or GameLaunchPhase.Ended)
        {
            return;
        }

        // The game ended by itself while a Quit waited for it.
        if (_closeTimer is not null)
        {
            StopWaitingForClose();
            NoteQuit(GameQuit.Closed);
            message = () => QuitMessage;
        }

        _endedAtStart = Phase == GameLaunchPhase.Launching;
        message = WithCause(message);

        Set(GameLaunchPhase.Stopping, message);
        _dispatcher.PostBackground(() => FinishStop(message));
    }

    private async Task EndAfterFailureAsync(Func<string> message)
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

    private void FinishStop(Func<string> message)
    {
        var end = Judge();
        NoteForGuess();
        var closeNow = false;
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
            var ended = message;
            message = () => ended() + Environment.NewLine + DockTexts.CloseNow;
            closeNow = true;
        }

        _process = null;
        HideScreen();
        message = WithCause(message);

        // An end that counts as ended can have a cause too, and one that was known by now is in no notice. A
        // game that the player quit has none to tell.
        var cause = _playerStopped ? null : Cause?.Describe();
        End = end.Kind != GameEndKind.Ended ? new(end.Kind, message())
            : cause is not null ? new(end.Kind, closeNow ? cause + Environment.NewLine + DockTexts.CloseNow : cause)
            : closeNow ? new(end.Kind, DockTexts.CloseNow)
            : end;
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
        0 => LaunchTexts.GameEnded,
        _ when IsCrash(unchecked((uint)code)) => LaunchTexts.GameCrashed(ExitCodeText(code)),
        > 255 or < 0 => LaunchTexts.GameStopped(ExitCodeText(code)),
        _ => LaunchTexts.GameEndedWithCode(ExitCodeText(code)),
    };

    // An exception that nothing handled ends a program with the exception's code. The codes left out are
    // those of the loader, for a program that never ran, and of a program that was told to end.
    private static bool IsCrash(uint code) =>
        code is >= 0xC0000000 and not (0xC0000018 or 0xC000007B or 0xC0000135 or 0xC0000139 or 0xC000013A or 0xC0000142 or uint.MaxValue);

    private static string ExitCodeText(long code) => code is > 255 or < 0
        ? string.Create(CultureInfo.InvariantCulture, $"0x{unchecked((uint)code):X8}")
        : code.ToString(CultureInfo.InvariantCulture);

    private void Set(GameLaunchPhase phase, Func<string> message)
    {
        RecordMessage = UiLanguage.InEnglish(message);
        Message = message();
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

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Compat;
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
    private readonly HashSet<ulong> _exitedEarly = [];
    private readonly Dictionary<ulong, long> _exitCodes = [];
    private readonly ISteamLaunchSource? _steam;
    private readonly IValveClientCacheCleaner _valveCache;
    private string? _sessionPrefixFolder;
    private ulong? _process;
    private bool _screenShown;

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
        IValveClientCacheCleaner? valveCache = null)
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
        _log = log;
        _steam = steam;
        _valveCache = valveCache ?? new NoValveClientCacheCleaner();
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

    /// <summary>Gets the exit code of the game's program, or null while none is known.</summary>
    public long? ExitCode { get; private set; }

    /// <summary>Gets why no game runs in this build, or null.</summary>
    public string? Unavailable => _session.Unavailable;

    /// <summary>
    /// Gets the highest refresh rate of the screen that games show on, in Hz, or 0 when it is not known
    /// (<see cref="IGameScreen.RefreshRate"/>). A page offers the frame rate caps that divide it.
    /// </summary>
    public double ScreenRefreshRate => _screen.RefreshRate;

    /// <summary>Gets whether a launch may be asked for now.</summary>
    public bool CanLaunch => !SessionUsed && Unavailable is null && !IsBusy;

    private bool IsBusy => Phase is GameLaunchPhase.Checking or GameLaunchPhase.Preparing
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
        if (!CanLaunch)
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
        catch (OperationCanceledException)
        {
            Set(GameLaunchPhase.Idle, string.Empty);
            throw;
        }
        catch (ImportException exception)
        {
            Set(GameLaunchPhase.Failed, exception.Message);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, LogSource, $"The launch failed with {exception.GetType().Name}.");
            await EndAfterFailureAsync($"The game could not start ({exception.GetType().Name}).");
        }
    }

    /// <summary>
    /// Quits the running game, as the menu asks: terminates its process, then stops the session.
    /// </summary>
    public void Quit()
    {
        if (Phase != GameLaunchPhase.Running || _process is not { } process)
        {
            return;
        }

        try
        {
            _session.Terminate(process);
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Terminating the game failed ({exception.Status}).");
        }

        BeginStop("The game was quit.");
    }

    private async Task<(GameSessionConfig Config, string PrefixFolder)?> PrepareAsync(
        TitleId id, CancellationToken cancellationToken)
    {
        var locale = (await _settings.LoadAsync(cancellationToken)).Locale;

        // Read once, so that the check of the cap and the warning that says why a cap was left out
        // look at the same rate.
        var refreshRate = _screen.RefreshRate;
        var pixels = _screen.Pixels;
        CompatTitle title;
        GameSessionConfig? config;
        string? problem;
        if (id is { Source: TitleSource.Steam, SteamAppId: { } appId } && _steam is not null)
        {
            // A Steam title is classified unless this run scanned its installed content, and starts
            // only on the Direct path (docs/design/steam-classification.md sections 8 and 9).
            var prepared = await _steam.PrepareAsync(appId, cancellationToken);
            title = prepared.Title;
            if (!prepared.Decision.CanLaunch || prepared.Install is null)
            {
                Set(GameLaunchPhase.Refused, string.Join(Environment.NewLine, LaunchRefusal.Reasons(prepared.Decision)));
                return null;
            }

            (config, problem) = DirectLaunchRequest.Create(
                prepared.Decision, title, prepared.Install, locale, _shaderCacheRoot, refreshRate, pixels);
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

        Set(GameLaunchPhase.Preparing, "Preparing the Windows files.");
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
        return (config, _prefixes.PathOf(config.PrefixName));
    }

    private async Task StartAsync(GameSessionConfig config, string prefixFolder)
    {
        Config = config;
        ExitCode = null;
        _sessionPrefixFolder = prefixFolder;
        Set(GameLaunchPhase.Starting, "Starting the Windows session.");
        _screenShown = true;
        await _screen.ShowAsync(config.Graphics);
        try
        {
            _session.Start(config, prefixFolder);
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Starting the session failed ({exception.Status}).");
            HideScreen();
            switch (exception.Status)
            {
                case JitNotReady:
                    _jit.Refresh();
                    Set(GameLaunchPhase.NeedsJit, "JIT is not ready. Enable JIT, then start the game again.");
                    break;
                case SessionExists:
                    SessionUsed = true;
                    Set(GameLaunchPhase.Ended, "A session has already run since Paneport was opened.");
                    break;
                case { } status when s_refusedBeforeStart.Contains(status):
                    Set(GameLaunchPhase.Failed, $"The Windows session could not start ({status}).");
                    break;
                default:
                    SessionUsed = true;
                    Set(GameLaunchPhase.Ended, $"The Windows session could not start ({exception.Status}).");
                    break;
            }

            return;
        }

        SessionUsed = true;
        Set(GameLaunchPhase.Launching, "Starting the game.");
        _exitedEarly.Clear();
        ulong process;
        try
        {
            process = await _session.LaunchAsync(config);
        }
        catch (NativeHostException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Launching the program failed ({exception.Status}).");
            await EndAfterFailureAsync($"The game's program could not start ({exception.Status}).");
            return;
        }

        if (Phase != GameLaunchPhase.Launching)
        {
            // The session ended while the program started.
            return;
        }

        _process = process;
        Set(GameLaunchPhase.Running, string.Empty);
        Started?.Invoke(this, config);
        if (_exitedEarly.Contains(process))
        {
            ExitCode = _exitCodes[process];
            BeginStop(ExitMessage(_exitCodes[process]));
        }
    }

    private void OnHostEvent(object? sender, HostEventInfo hostEvent)
    {
        switch (hostEvent.Kind)
        {
            case SessionEvents.ProcessExited:
                // A program can exit before the call that launched it returns here.
                _exitedEarly.Add(hostEvent.Handle);
                _exitCodes[hostEvent.Handle] = hostEvent.Code;
                if (Phase == GameLaunchPhase.Running && hostEvent.Handle == _process)
                {
                    ExitCode = hostEvent.Code;
                    BeginStop(ExitMessage(hostEvent.Code));
                }

                break;
            case SessionEvents.SessionEnded:
                if (Phase is GameLaunchPhase.Launching or GameLaunchPhase.Running)
                {
                    BeginStop(hostEvent.Code == 0
                        ? "The Windows session ended."
                        : string.Create(CultureInfo.InvariantCulture, $"The Windows session ended with status {hostEvent.Code}."));
                }

                break;
            default:
                break;
        }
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

    private Task EndAfterFailureAsync(string message)
    {
        if (SessionUsed)
        {
            BeginStop(message);
        }
        else
        {
            HideScreen();
            Set(GameLaunchPhase.Failed, message);
        }

        return Task.CompletedTask;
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

        if (stopped)
        {
            CleanValveCache();
        }

        _process = null;
        HideScreen();
        Set(GameLaunchPhase.Ended, message);
        Finished?.Invoke(this, EventArgs.Empty);
    }

    // C-0007 section 3: Valve's cached login state in the session's prefix goes once the session has
    // stopped, never while it runs; a session whose stop failed may still run, so the next launch of the
    // app cleans it. This runs after every session, a Direct one too, where it finds nothing. A failure
    // never changes how the session ends.
    private void CleanValveCache()
    {
        if (_sessionPrefixFolder is not { } prefixFolder)
        {
            return;
        }

        try
        {
            _ = _valveCache.CleanPrefix(prefixFolder);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Cleaning Valve's cached login state failed with {exception.GetType().Name}.");
        }
    }

    private void HideScreen()
    {
        if (_screenShown)
        {
            _screenShown = false;
            _screen.Hide();
        }
    }

    private static string ExitMessage(long code) => code switch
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
}

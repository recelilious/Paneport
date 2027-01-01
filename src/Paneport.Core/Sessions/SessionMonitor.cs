// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Paneport.Core.Diagnostics;
using Paneport.Core.Display;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;

namespace Paneport.Core.Sessions;

/// <summary>
/// Watches a game session (docs/design/session-flow.md sections 7 and 8): it reads the times of the
/// presents, works out the frame rates that the performance HUD shows, measures them over ten
/// minutes when the user asks, and writes the session's record, with the processor time that the
/// groups of threads used.
/// </summary>
/// <remarks>
/// It follows the <see cref="GameSessionController"/> from the start of its session to its end.
/// Every member runs on the UI thread.
/// </remarks>
public sealed class SessionMonitor : IDisposable
{
    /// <summary>How often the monitor reads: the HUD redraws at most this often.</summary>
    public static readonly TimeSpan TickPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>The span that the recent frame rates cover.</summary>
    public static readonly TimeSpan RecentSpan = TimeSpan.FromSeconds(5);

    /// <summary>How long a measurement lasts.</summary>
    public static readonly TimeSpan MeasurementSpan = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long the record of a session that is over waits for the host's session-ended event, which
    /// comes after the session's last lines and which a start that the host refused never brings.
    /// </summary>
    public static readonly TimeSpan LastLinesWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long a game runs without a present, with the app active, before the player and the record are
    /// told so.
    /// </summary>
    public static readonly TimeSpan PictureWait = TimeSpan.FromSeconds(30);

    // The memory is read, and the measurement's rates are worked out again, every so many ticks.
    private const int MemoryEveryTicks = 2;
    private const int MeasurementEveryTicks = 4;

    // The thread times are read every so many ticks, and then not right after a reading that something else
    // asked for, since a reading asks the system about every thread.
    private const int ThreadsEveryTicks = 4;
    private static readonly TimeSpan s_threadsAtLeast = TimeSpan.FromSeconds(1);

    private const int ReadLength = 1024;
    private const string LogSource = nameof(SessionMonitor);

    private readonly GameSessionController _controller;
    private readonly IFrameSource _frames;
    private readonly MemoryWatch _memory;
    private readonly IRuntimeHost _host;
    private readonly IDeviceInfo _device;
    private readonly BuildStamp _build;
    private readonly IReadOnlyList<EntitlementReading> _entitlements;
    private readonly SessionRecordStore _records;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly TimeSpan _period;
    private readonly IInputUse? _input;
    private readonly IThreadTimeSource? _threadTimes;
    private readonly IGraphicsMemory? _graphicsMemory;
    // One for each session, whose threads it numbers.
    private ThreadTimeTally _tally = new();

    private readonly ulong[] _times = new ulong[ReadLength];
    private readonly Queue<double> _recent = new();
    private readonly List<double> _measured = [];
    private double _recentSeconds;
    private long _presentedAt;
    private ulong _next;
    private ulong? _last;
    private long _startedAt;
    private long _measurementStartedAt;
    private AppPresence _presence;
    private long _leftAt;
    private DateTimeOffset _leftUtc;
    private int _ticks;
    private int _titleCap;
    private bool _framesFailed;
    private bool _threadsFailed;
    private bool _graphicsFailed;
    private bool _limitFailed;

    // The session's heat caps and what it learns about the game's own rate; the caps that the host was
    // last given in this session; the frame times that were not yet looked at and the cap that paced them.
    private readonly IOwnRateStore? _ownRates;
    private readonly List<double> _unjudged = [];
    private TitleId? _title;
    private HeatSession? _heat;
    private HeatCaps? _caps;
    private bool _capsFailed;
    private int _capInForce;

    // When the thread times were last read, and the presents since then.
    private long _threadsReadAt;
    private long _presents;
    private bool _hostEnded;
    private RecordEnd? _recordEnd;
    private SessionRecorder? _recorder;

    // How long the program has run with the app active and since when it does so now, which the time played and
    // the wait for a first picture go by; and whether the presents before the session could be told from its own.
    private bool _presentsKnown;
    private bool _lastReadFailed;
    private bool _missingPictureNoted;
    private TimeSpan _ranActive;

    // How much of that time went by before the game's own program ran, or null as long as it has not.
    private TimeSpan? _beforeGame;
    private long? _runningSince;
    private ITimer? _timer;
    private ITimer? _lastLinesTimer;

    // The smallest difference yet between the session's clock and the present times' clock, in seconds, since
    // the last change of where the app is; null before a present. And the latest frames line's time.
    private double? _clockOffset;
    private double _framesAt;

    // When the player tapped Play, and what the record has been told of the start since.
    private long? _playAt;
    private TimeSpan? _playToSession;
    private bool _programNoted;
    private bool _pictureNoted;

    // The input at the session's start and at its end. The on-screen gamepad counts from the program's start,
    // from which the overlay shows it, and without the time away from the app.
    private InputUse? _inputAtStart;
    private InputUse? _sessionInput;
    private TimeSpan _onScreenFrom;
    private TimeSpan _onScreenAtLeft;
    private TimeSpan _onScreenUnseen;

    /// <summary>Creates the monitor, which follows the controller from now on.</summary>
    /// <param name="controller">The launch flow.</param>
    /// <param name="frames">The times of the presents.</param>
    /// <param name="memory">The memory and thermal readout.</param>
    /// <param name="host">The host, for its log lines.</param>
    /// <param name="device">The device.</param>
    /// <param name="build">The build stamp.</param>
    /// <param name="entitlements">The app's entitlements.</param>
    /// <param name="records">Where the records go.</param>
    /// <param name="dispatcher">Runs a tick on the UI thread.</param>
    /// <param name="time">The clock.</param>
    /// <param name="log">The log.</param>
    /// <param name="period">
    /// How often it reads; <see cref="TickPeriod"/> when null. A test that calls <see cref="Tick"/>
    /// itself passes <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </param>
    /// <param name="input">What reaches the game, for the record; null where nothing does.</param>
    /// <param name="threadTimes">The threads' processor times, for the record; null where none are read.</param>
    /// <param name="ownRates">Where a game's own rate is kept; null where it is not kept.</param>
    /// <param name="graphicsMemory">
    /// What Metal has allocated, for the record; null where it is not read.
    /// </param>
    public SessionMonitor(
        GameSessionController controller,
        IFrameSource frames,
        MemoryWatch memory,
        IRuntimeHost host,
        IDeviceInfo device,
        BuildStamp build,
        IReadOnlyList<EntitlementReading> entitlements,
        SessionRecordStore records,
        IUiDispatcher dispatcher,
        TimeProvider time,
        ILog log,
        TimeSpan? period = null,
        IInputUse? input = null,
        IThreadTimeSource? threadTimes = null,
        IOwnRateStore? ownRates = null,
        IGraphicsMemory? graphicsMemory = null)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(entitlements);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _controller = controller;
        _frames = frames;
        _memory = memory;
        _host = host;
        _device = device;
        _build = build;
        _entitlements = entitlements;
        _records = records;
        _dispatcher = dispatcher;
        _time = time;
        _log = log;
        _period = period ?? TickPeriod;
        _input = input;
        _threadTimes = threadTimes;
        _ownRates = ownRates;
        _graphicsMemory = graphicsMemory;
        _controller.PropertyChanged += OnControllerChanged;
    }

    /// <summary>Raised after the readings changed, at most once per tick besides the start and the end.</summary>
    public event EventHandler? Updated;

    /// <summary>Gets whether a session is watched now.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Gets the frame rates of about the last five seconds.</summary>
    public GameFrameRates Recent { get; private set; } = GameFrameRates.None;

    /// <summary>Gets the frame rates of the running or the last measurement, or null before one.</summary>
    public GameFrameRates? Measurement { get; private set; }

    /// <summary>Gets whether a measurement runs now.</summary>
    public bool IsMeasuring { get; private set; }

    /// <summary>Gets how long the running or the last measurement has run, without the time away from the app.</summary>
    public TimeSpan MeasurementElapsed { get; private set; }

    /// <summary>Gets how often the app left the front during the running or the last measurement.</summary>
    public int MeasurementInterruptions { get; private set; }

    /// <summary>
    /// Gets whether the game of a session on the Direct path has run for <see cref="PictureWait"/> without
    /// a present. It turns false again at the first one.
    /// </summary>
    public bool IsPictureMissing { get; private set; }

    /// <summary>
    /// Gets how long the game of the session that ended last ran, without the time that the app was away and,
    /// on the Dock path, without the time in which Steam prepared it; or null before a session has ended, and
    /// when the game's own program never ran.
    /// </summary>
    public TimeSpan? PlayedFor { get; private set; }

    /// <summary>
    /// Gets whether the game of the session that runs is known to have shown no picture yet. It is false from the
    /// first present on, and wherever nobody can tell: on the Dock path, while the presents cannot be read, and
    /// without a session.
    /// </summary>
    public bool IsAwaitingPicture =>
        IsRunning && !_controller.IsDockPath && _presentsKnown && !_lastReadFailed && !_pictureNoted;

    /// <summary>Gets the latest memory reading, or null.</summary>
    public MemoryStatus? Memory => _memory.Status;

    /// <summary>Gets the frame rate limit that is in force, read as often as the memory.</summary>
    public FrameLimit Limit { get; private set; }

    /// <summary>
    /// Gets whether the screen is to be asked for 80 Hz: a session runs, the app is active and the cap
    /// in force is 80 frames per second, which 120 Hz does not pace evenly.
    /// </summary>
    public bool Asks80Hertz => IsRunning && !IsAway && Limit.FramesPerSecond == 80;

    private bool IsAway => _presence != AppPresence.Active;

    /// <summary>Starts a ten-minute measurement; one that runs starts over.</summary>
    public void StartMeasurement()
    {
        if (!IsRunning)
        {
            return;
        }

        // The presents up to now belong to what went before, and so does the processor time.
        ReadFrames();
        ReadThreads();
        JudgeFrames();
        _measured.Clear();
        Measurement = GameFrameRates.None;
        MeasurementElapsed = TimeSpan.Zero;
        MeasurementInterruptions = 0;
        _measurementStartedAt = _time.GetTimestamp();
        IsMeasuring = true;
        _recorder?.Measurement(Seconds(), started: true);

        // A gate measurement runs under Balanced, whatever the preset is.
        ApplyHeatCaps();
        Updated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ends the measurement now.</summary>
    public void StopMeasurement()
    {
        if (!IsMeasuring)
        {
            return;
        }

        ReadFrames();
        ReadThreads();
        EndMeasurement();
        Updated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Notes where the app is, as the scene reports it. No game presents while the app is away, so that
    /// time is neither the time of a frame nor a part of a measurement, and the record names it.
    /// </summary>
    /// <param name="presence">Where the app is from now on.</param>
    public void NotePresence(AppPresence presence)
    {
        if (presence == _presence)
        {
            return;
        }

        if (IsRunning)
        {
            // The presents up to now belong to what went before, and no frame reaches over the change.
            ReadFrames();
            JudgeFrames();
            _heat?.Interrupt();
            _last = null;

            // One of the two clocks can stand still while the phone sleeps.
            _clockOffset = null;
        }

        if (presence != AppPresence.Active)
        {
            StopCountingTheRun();
        }
        else if (IsRunning && _controller.Phase == GameLaunchPhase.Running)
        {
            _runningSince = _time.GetTimestamp();
        }

        double? awaySeconds = null;
        if (!IsAway)
        {
            NoteLeft();
            _onScreenAtLeft = OnScreen();

            // What was used up to here was used in the app.
            ReadThreads();
            if (IsMeasuring)
            {
                MeasurementInterruptions++;
            }
        }
        else if (presence == AppPresence.Active)
        {
            // The clock of the session can stand still while the phone sleeps, and the wall clock can be
            // set back.
            awaySeconds = Math.Max(
                _time.GetElapsedTime(_leftAt).TotalSeconds, (_time.GetUtcNow() - _leftUtc).TotalSeconds);
            _measurementStartedAt += _time.GetTimestamp() - MeasurementPausedAt();
            _onScreenUnseen += OnScreen() - _onScreenAtLeft;
        }

        _presence = presence;
        if (presence == AppPresence.Active)
        {
            // No interval reaches over a trip out of the app.
            TakeThreadBaseline();
        }

        // A session that is over may still wait for its last lines. The flush comes before iOS can
        // suspend or end the app.
        _recorder?.App(_recordEnd?.Seconds ?? Seconds(), presence, awaySeconds);
        _recorder?.Flush();
        if (IsRunning)
        {
            Updated?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Reads once. The timer calls it.</summary>
    public void Tick()
    {
        if (!IsRunning)
        {
            return;
        }

        _ticks++;
        ReadFrames();
        CheckPicture();
        Recent = GameFrameRates.Compute(_recent);
        if (_ticks % MemoryEveryTicks == 0)
        {
            RecordMemory();

            JudgeFrames();

            // The screen's refresh rate is known once the game screen shows, and the trial may start or end.
            _heat?.Advance(_memory.Status?.Thermal, _controller.ScreenRefreshRate, IsMeasuring);
            ApplyHeatCaps();
        }

        if (IsMeasuring)
        {
            MeasurementElapsed = MeasuredTime();
            if (MeasurementElapsed >= MeasurementSpan)
            {
                ReadThreads();
                EndMeasurement();
            }
            else if (_ticks % MeasurementEveryTicks == 0)
            {
                Measurement = GameFrameRates.Compute(_measured);
            }
        }

        if (_ticks % ThreadsEveryTicks == 0 && _time.GetElapsedTime(_threadsReadAt) >= s_threadsAtLeast)
        {
            ReadThreads();
        }

        _recorder?.Flush();
        Updated?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _controller.PropertyChanged -= OnControllerChanged;
        if (IsRunning)
        {
            End("Paneport closed the session's record.");
        }

        CloseRecord();
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs change)
    {
        // On the Dock path the start of the game's own program changes the message alone.
        if (change.PropertyName == nameof(GameSessionController.Message))
        {
            NoteTheGame();
        }

        if (change.PropertyName != nameof(GameSessionController.Phase))
        {
            return;
        }

        switch (_controller.Phase)
        {
            case GameLaunchPhase.Checking:
                _playAt = _time.GetTimestamp();
                break;
            case GameLaunchPhase.Starting when !IsRunning && _controller.Config is { } config:
                Begin(config);
                break;
            case GameLaunchPhase.Running when IsRunning:
                ApplyHeatCaps();
                if (!_programNoted)
                {
                    NoteProgram();
                }

                if (!IsAway)
                {
                    _runningSince = _time.GetTimestamp();
                }

                NoteTheGame();
                break;
            case GameLaunchPhase.Ended or GameLaunchPhase.Failed or GameLaunchPhase.NeedsJit when IsRunning:
                End(_controller.RecordMessage);
                break;
            default:
                break;
        }
    }

    private void Begin(GameSessionConfig config)
    {
        // A session that the host refused a moment ago may still hold its record open.
        CloseRecord();
        _hostEnded = false;
        _recent.Clear();
        _measured.Clear();
        _recentSeconds = 0;
        _last = null;
        _ticks = 0;
        _framesFailed = false;
        _threadsFailed = false;
        _graphicsFailed = false;
        _tally = new ThreadTimeTally();
        _limitFailed = false;
        Limit = default;
        _titleCap = config.Graphics.FrameRateCap ?? 0;
        _title = config.Id;
        _heat = new HeatSession(
            config.HeatPreset, config.CustomHeatPoints, config.Graphics.FrameRateCap is not null, config.OwnRate);
        _caps = null;
        _capsFailed = false;
        _capInForce = 0;
        _unjudged.Clear();
        Recent = GameFrameRates.None;
        Measurement = null;
        IsMeasuring = false;
        MeasurementElapsed = TimeSpan.Zero;
        MeasurementInterruptions = 0;
        _startedAt = _time.GetTimestamp();
        _playToSession = _playAt is { } play ? _time.GetElapsedTime(play, _startedAt) : null;
        _clockOffset = null;
        _framesAt = 0;
        _programNoted = false;
        _pictureNoted = false;
        _inputAtStart = _input?.ReadUse();
        _sessionInput = null;
        _onScreenUnseen = TimeSpan.Zero;
        _onScreenAtLeft = _inputAtStart?.OnScreen ?? TimeSpan.Zero;
        if (IsAway)
        {
            // The time away before the session is not the session's.
            NoteLeft();
        }

        // Only the presents from here on are the session's.
        _next = 0;
        _presentsKnown = false;
        _lastReadFailed = false;
        _missingPictureNoted = false;
        _ranActive = TimeSpan.Zero;
        _beforeGame = null;
        _runningSince = null;
        IsPictureMissing = false;
        try
        {
            _next = _frames.Read(ulong.MaxValue, []).Total;
            _presentsKnown = true;
        }
        catch (NativeHostException exception)
        {
            NoteFrameFailure(exception);
        }

        _memory.Refresh();
        _recorder = _records.Create(Header(config));

        // The start of the session holds the UI thread, and the app may not live to the next tick.
        _recorder?.App(0, _presence, awaySeconds: null);
        _recorder?.Flush();

        if (_heat.OwnRate > 0)
        {
            _recorder?.OwnRate(0, _heat.OwnRate, remembered: true);
        }

        // Before the session starts. The host keeps the caps of the session before this one.
        ApplyHeatCaps();
        IsRunning = true;
        TakeThreadBaseline();
        _host.LinesReceived += OnLines;
        _host.EventReceived += OnHostEvent;
        if (_period != Timeout.InfiniteTimeSpan)
        {
            _timer = _time.CreateTimer(_ => _dispatcher.Post(Tick), null, _period, _period);
        }

        Updated?.Invoke(this, EventArgs.Empty);
    }

    private void End(string reason)
    {
        _timer?.Dispose();
        _timer = null;
        StopCountingTheRun();
        PlayedFor = _ranActive - _beforeGame;
        ReadFrames();
        RecordMemory();
        JudgeFrames();
        if (IsMeasuring)
        {
            // Without a reading: the game's threads are gone, so the interval would have its frames and not
            // their time.
            EndMeasurement();
        }

        // The start and the stop of a session hold the UI thread, so the lines that say why it failed
        // still wait for it here. The record takes them in until the host reports the session's end.
        _sessionInput = SessionInput();
        _recorder?.Flush();
        _recordEnd = new RecordEnd(Seconds(), reason, _controller.ExitCode, _controller.QuitEnding);
        IsPictureMissing = false;
        IsRunning = false;
        if (_hostEnded)
        {
            CloseRecord();
        }
        else
        {
            _lastLinesTimer = _time.CreateTimer(
                _ => _dispatcher.Post(CloseRecord), null, LastLinesWait, Timeout.InfiniteTimeSpan);
        }

        Updated?.Invoke(this, EventArgs.Empty);
    }

    // Ends the record of a session that is over; nothing when none waits.
    private void CloseRecord()
    {
        if (_recordEnd is not { } end)
        {
            return;
        }

        _recordEnd = null;
        _lastLinesTimer?.Dispose();
        _lastLinesTimer = null;
        _host.LinesReceived -= OnLines;
        _host.EventReceived -= OnHostEvent;
        if (_sessionInput is { } input)
        {
            _recorder?.Input(input);
        }

        // The last lines can bring the cause after the session's end, so it is asked for here.
        if (_controller.Cause is { } cause)
        {
            _recorder?.Cause(end.Seconds, cause);
        }

        _recorder?.End(end.Seconds, end.Reason, end.ExitCode, end.Quit);
        _recorder = null;
    }

    // The next interval starts here.
    private void TakeThreadBaseline()
    {
        _tally.Reset();
        ReadThreads();
    }

    // Writes what the groups of threads used since the reading before this one; the first reading after a
    // reset writes nothing. The presents are read before it, so that they are the interval's. Nothing is
    // read while the app is away or without a session.
    private void ReadThreads()
    {
        if (_threadTimes is null || _threadsFailed || !IsRunning || IsAway)
        {
            return;
        }

        IReadOnlyList<ThreadTime> reading;
        try
        {
            reading = _threadTimes.Read();
        }
        catch (NativeHostException exception)
        {
            _threadsFailed = true;
            _log.Write(LogLevel.Warning, LogSource, $"Reading the thread times failed with the status {exception.Status}.");
            return;
        }

        var now = _time.GetTimestamp();
        if (_tally.Add(reading) is { } use)
        {
            _recorder?.Cpu(Seconds(), _time.GetElapsedTime(_threadsReadAt, now).TotalSeconds, _presents, use);
        }

        _threadsReadAt = now;
        _presents = 0;
    }

    // Looks at the frame times since the last look, under the lower of the caps that were in force around
    // them, so that our own cap is never taken for the game's rate. Without a limit from the host, the cap
    // is not known and nothing is looked at.
    private void JudgeFrames()
    {
        var before = _capInForce;
        ReadLimit();
        _capInForce = Limit.FramesPerSecond;
        var cap = before == 0 || (_capInForce != 0 && _capInForce < before) ? _capInForce : before;
        if (!_limitFailed && _heat is { } heat && heat.Observe(_unjudged, cap, _controller.ScreenRefreshRate))
        {
            NoteOwnRate(heat.OwnRate);
        }

        _unjudged.Clear();
    }

    private void NoteOwnRate(int rate)
    {
        _log.Write(LogLevel.Information, LogSource, $"The game holds {rate} frames per second by itself.");
        _recorder?.OwnRate(Seconds(), rate, remembered: false);
        if (_ownRates is not null && _title is { } title)
        {
            // The store fails no one; what goes wrong is in the log.
            _ = _ownRates.SaveAsync(title, rate, CancellationToken.None);
        }
    }

    private void EndMeasurement()
    {
        IsMeasuring = false;
        MeasurementElapsed = MeasuredTime();
        Measurement = GameFrameRates.Compute(_measured);
        _recorder?.Measurement(Seconds(), started: false);
        _recorder?.Flush();
        ApplyHeatCaps();
    }

    // Gives the host the caps of the session, when they are not the ones that it has. An older host has no
    // such call; the log says so once.
    private void ApplyHeatCaps()
    {
        if (_heat is null || _capsFailed)
        {
            return;
        }

        var caps = _heat.Caps(_controller.ScreenRefreshRate, IsMeasuring);
        if (caps == _caps)
        {
            return;
        }

        try
        {
            _frames.SetHeatCaps(caps);
            _caps = caps;

            // The new cap paces from now on.
            ReadLimit();
            _capInForce = Limit.FramesPerSecond;
        }
        catch (NativeHostException exception)
        {
            _capsFailed = true;
            _log.Write(LogLevel.Warning, LogSource, $"Setting the heat caps failed with the status {exception.Status}.");
        }
    }

    private void NoteLeft()
    {
        _leftAt = _time.GetTimestamp();
        _leftUtc = _time.GetUtcNow();
    }

    // Where the clock of a measurement stands while the app is away. A return moves the measurement's
    // start on by the time since then.
    private long MeasurementPausedAt() => Math.Max(_leftAt, _measurementStartedAt);

    private TimeSpan MeasuredTime() =>
        _time.GetElapsedTime(_measurementStartedAt, IsAway ? MeasurementPausedAt() : _time.GetTimestamp());

    private void ReadFrames()
    {
        // Intervals that follow one another, each run with the present that begins it.
        List<(ulong Begins, List<double> Intervals)> runs = [];
        List<double>? run = null;
        ulong? first = null;
        _lastReadFailed = false;
        try
        {
            while (true)
            {
                var read = _frames.Read(_next, _times);
                if (read.First > _next)
                {
                    // Presents were overwritten before they were read: the time across the gap is
                    // not the time of one frame.
                    _last = null;
                    run = null;
                }

                if (read.Count > 0)
                {
                    _presentedAt = _time.GetTimestamp();

                    // A read never comes before the present it reads, so the smallest difference is right
                    // to within a frame.
                    var offset = Seconds() - (_times[read.Count - 1] / 1e9);
                    _clockOffset = Math.Min(_clockOffset ?? offset, offset);
                    first ??= _times[0];
                }

                for (var index = 0; index < read.Count; index++)
                {
                    var time = _times[index];
                    if (_last is { } last && time > last)
                    {
                        if (run is null)
                        {
                            run = [];
                            runs.Add((last, run));
                        }

                        run.Add((time - last) / 1e6);
                    }
                    else
                    {
                        run = null;
                    }

                    _last = time;
                }

                // Also those that were overwritten before this read.
                _presents += read.Next > _next ? (long)(read.Next - _next) : 0;
                _next = read.Next;
                if (read.Count < _times.Length)
                {
                    break;
                }
            }
        }
        catch (NativeHostException exception)
        {
            _lastReadFailed = true;
            NoteFrameFailure(exception);
        }

        // The session's first present, whether or not it ends a frame.
        if (!_pictureNoted && first is { } picture && _clockOffset is { } to)
        {
            NotePicture(Math.Max(0, (picture / 1e9) + to));
        }

        foreach (var milliseconds in runs.SelectMany(one => one.Intervals))
        {
            var seconds = milliseconds / 1000;
            _recent.Enqueue(seconds);
            _recentSeconds += seconds;
            if (IsMeasuring && !IsAway)
            {
                _measured.Add(seconds);
            }

            if (!IsAway)
            {
                _unjudged.Add(seconds);
            }
        }

        // A stall as long as the window leaves no recent frame, rather than the rates from before it.
        if (_recent.Count > 0 && _time.GetElapsedTime(_presentedAt) >= RecentSpan)
        {
            _recent.Clear();
            _recentSeconds = 0;
        }

        // The margin keeps the rounding of the running sum from holding one frame too many.
        while (_recent.Count > 1 && _recentSeconds - _recent.Peek() >= RecentSpan.TotalSeconds - 1e-6)
        {
            _recentSeconds -= _recent.Dequeue();
        }

        foreach (var (begins, intervals) in runs)
        {
            // No line goes back before the one that stands before it.
            var seconds = Math.Max((begins / 1e9) + (_clockOffset ?? 0), _framesAt);
            _framesAt = _recorder?.Frames(seconds, intervals) ?? seconds;
        }
    }

    private void NoteProgram()
    {
        _programNoted = true;

        // The overlay shows the on-screen gamepad from here on.
        _onScreenFrom = OnScreen();
        _onScreenAtLeft = _onScreenFrom;
        _onScreenUnseen = TimeSpan.Zero;

        var seconds = Seconds();
        _recorder?.Started(seconds, "program", _playToSession + TimeSpan.FromSeconds(seconds));
        _recorder?.Flush();
    }

    private void NotePicture(double seconds)
    {
        _pictureNoted = true;
        _recorder?.Started(seconds, "picture", _playToSession + TimeSpan.FromSeconds(seconds));
    }

    private TimeSpan OnScreen() => _input?.ReadUse().OnScreen ?? TimeSpan.Zero;

    // What reached the game since the session's start.
    private InputUse? SessionInput()
    {
        if (_input?.ReadUse() is not { } now || _inputAtStart is not { } start)
        {
            return null;
        }

        var unseen = _onScreenUnseen + (IsAway ? now.OnScreen - _onScreenAtLeft : TimeSpan.Zero);
        var shown = _programNoted ? now.OnScreen - _onScreenFrom - unseen : TimeSpan.Zero;
        return new InputUse(
            now.Events.ToDictionary(pair => pair.Key, pair => pair.Value - start.Events.GetValueOrDefault(pair.Key)),
            shown > TimeSpan.Zero ? shown : TimeSpan.Zero,
            now.ControllerStates - start.ControllerStates,
            now.ControllerStates > start.ControllerStates ? now.Controller : null);
    }

    private void NoteTheGame()
    {
        if (IsRunning && _controller is { Phase: GameLaunchPhase.Running, GameRan: true })
        {
            _beforeGame ??= _ranActive + (_runningSince is { } since ? _time.GetElapsedTime(since) : TimeSpan.Zero);
        }
    }

    private void StopCountingTheRun()
    {
        if (_runningSince is { } since)
        {
            _ranActive += _time.GetElapsedTime(since);
            _runningSince = null;
        }
    }

    // Once a session: a game that ran long enough without a present. A reading that failed says nothing
    // about presents.
    private void CheckPicture()
    {
        if (_pictureNoted)
        {
            IsPictureMissing = false;
            return;
        }

        if (_missingPictureNoted || _lastReadFailed || !_presentsKnown || _controller.IsDockPath
            || _controller.Phase != GameLaunchPhase.Running || _runningSince is not { } since
            || _ranActive + _time.GetElapsedTime(since) < PictureWait)
        {
            return;
        }

        _missingPictureNoted = true;
        IsPictureMissing = true;
        _recorder?.Picture(Seconds());
    }

    private void NoteFrameFailure(NativeHostException exception)
    {
        if (!_framesFailed)
        {
            _framesFailed = true;
            _log.Write(LogLevel.Warning, LogSource, $"Reading the present times failed with the status {exception.Status}.");
        }
    }

    // An older host has no such call; the limit then stays unknown, and the log says so once.
    private void ReadLimit()
    {
        if (_limitFailed)
        {
            return;
        }

        try
        {
            var limit = _frames.ReadLimit();
            Limit = limit with
            {
                TitleFramesPerSecond = _titleCap,
                IsHot = IsHotCap(limit.ThermalFramesPerSecond),
                IsOwnRate = IsOwnRateCap(limit.ThermalFramesPerSecond),
            };
        }
        catch (NativeHostException exception)
        {
            _limitFailed = true;
            Limit = default;
            _log.Write(LogLevel.Warning, LogSource, $"Reading the frame rate limit failed with the status {exception.Status}.");
        }
    }

    // The state now is serious or critical, or the cap is below that of the fair state: the host holds the
    // cap of a hotter state for a minute after the phone cools.
    private bool IsHotCap(int cap) => cap > 0
        && (_memory.Status?.Thermal is ThermalState.Serious or ThermalState.Critical
            || _caps is { } caps && (caps.Fair == 0 || cap < caps.Fair));

    // The game's own rate holds the cap of the state now above the preset's.
    private bool IsOwnRateCap(int cap) => cap > 0 && _heat is { } heat && cap == heat.OwnRate
        && _memory.Status is { } status && heat.IsRaisedByOwnRate(status.Thermal, _controller.ScreenRefreshRate, IsMeasuring);

    private void RecordMemory()
    {
        if (_memory.Refresh() && _memory.Status is { } status)
        {
            _recorder?.Memory(Seconds(), status, ReadGraphicsMemory());
        }
    }

    // No reading may stop the record, whatever the source throws.
    private ulong? ReadGraphicsMemory()
    {
        if (_graphicsMemory is null || _graphicsFailed)
        {
            return null;
        }

        try
        {
            return _graphicsMemory.Read();
        }
        catch (Exception exception)
        {
            _graphicsFailed = true;
            _log.Write(LogLevel.Warning, LogSource, $"Reading the graphics memory failed with {exception.GetType().Name}.");
            return null;
        }
    }

    // The host's lines reach the UI thread in order with its events, so the session-ended event comes
    // after the session's last lines.
    private void OnHostEvent(object? sender, HostEventInfo hostEvent)
    {
        if (hostEvent.Kind == SessionEvents.SessionEnded)
        {
            _hostEnded = true;
            CloseRecord();
        }
    }

    private void OnLines(object? sender, IReadOnlyList<HostLogEntry> entries)
    {
        _recorder?.Log(_recordEnd?.Seconds ?? Seconds(), entries);

        // These lines can say why the whole app is about to die, which the next tick may not live to
        // write. The captured ones are in no other file, and what ships bounds how many come.
        if (entries.Any(entry => entry.IsCaptured || entry.Level >= LogLevel.Error))
        {
            _recorder?.Flush();
        }
    }

    private double Seconds() => _time.GetElapsedTime(_startedAt).TotalSeconds;

    private SessionHeader Header(GameSessionConfig config)
    {
        var status = _memory.Status;
        var locale = config.Environment.FirstOrDefault(pair => pair.Key == "LANG").Value;
        return new SessionHeader(
            _time.GetUtcNow(),
            config.Id.ToString(),
            config.GameBuild,
            _build.Version,
            _build.Commit,
            _build.Configuration,
            _device.ModelIdentifier,
            _device.SystemVersion,
            _device.SystemBuild,
            [.. _entitlements.Select(entry => KeyValuePair.Create(entry.Name, entry.Effective))],
            status?.Budget.GameModeLevelReached,
            status?.Budget.LimitBytes / (1024 * 1024),
            status is { JitPoolBytes: > 0 } jit ? jit.JitPoolBytes / (1024 * 1024) : null,
            locale,
            config.Graphics,
            config.TouchMouse.Movement,
            config.ScanCost,
            config.LastDownload,
            ShaderCacheSize.Of(config.ShaderCacheFolder))
        {
            HeatPreset = config.HeatPreset,
        };
    }

    // How a session ended, while its record waits for the last lines.
    private readonly record struct RecordEnd(double Seconds, string Reason, long? ExitCode, GameQuit? Quit);
}

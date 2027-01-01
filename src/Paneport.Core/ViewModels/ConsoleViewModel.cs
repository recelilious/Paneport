// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The console of S4.0.2: it runs one Windows test program in the launch's session, shows what the
/// program and the runtime write, and sums up the run for the evidence record. Only the device test
/// flavor's developer menu opens it.
/// </summary>
/// <remarks>
/// <para>
/// The app head makes one instance for the life of the app. It follows the host's lines and events
/// from its constructor on and never stops, so the output is still there when the tester comes back
/// to the page, and the summary goes on while the page is hidden. Everything runs on the UI thread.
/// </para>
/// <para>
/// A program can start others. The status, the exit code and the Terminate button stay with the program
/// that the page ran, and the output and the summary tell of the others.
/// </para>
/// <para>
/// A launch runs one session, and a session that ended cannot start again, so a second run in the
/// same launch is refused by the host; the page then says to open Paneport again. A refused run
/// leaves the output and the summary of the earlier run as they are.
/// </para>
/// </remarks>
public sealed partial class ConsoleViewModel : PageViewModel
{
    /// <summary>The most lines that the page shows, the newest ones.</summary>
    public const int MaxLines = 500;

    /// <summary>The most lines that are kept for the export, so that it holds a long run whole; older ones go first.</summary>
    public const int MaxKeptLines = 4000;

    /// <summary>How long a kept line grows by the pieces that continue it; the next piece starts a new one.</summary>
    public const int MaxLineLength = 4096;

    /// <summary>The text that says a session has already run in this launch.</summary>
    public const string RelaunchText =
        "A session has already run in this launch. Close Paneport in the app switcher, open it again, enable JIT and run the program again.";

    /// <summary>The text that says that a game or another test prepares the launch's one session.</summary>
    public const string TakenText = "A game or another test is about to use this launch's one session.";

    private const string LogSource = nameof(ConsoleViewModel);
    private const string AddressMapPrefix = "address map: ";
    private const string AddressMapSummary = "address map: max_address ";
    private const string PrefixBeingInstalled = "The template prefix is being installed.";
    private const string NotRead = "Not read";

    private readonly IGuestSession _session;
    private readonly AppServices _services;
    private readonly INavigator _navigator;
    private readonly TimeProvider _time;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDeviceInfo _device;
    private readonly MemoryMonitor _memory;
    private readonly IGameScreen? _screen;
    private readonly DetachClock? _detach;
    private readonly Func<Task<string>>? _export;
    private readonly LaunchSession _launchSession;
    private readonly List<OutputLine> _lines = [];
    private readonly Task _prefixObserved;
    private int _removed;
    private PrefixInstallResult? _prefix;
    private Run? _run;
    private bool _starting;
    private bool _sessionRan;
    private bool _stopping;
    private ulong? _process;
    private bool _jitOffered;
    private bool _screenShown;
    private string? _lastProgram;

    /// <summary>Creates the page and starts to follow the host.</summary>
    /// <param name="session">The session that runs the programs.</param>
    /// <param name="services">The app's services: the host, the JIT flow and the diagnostics sources.</param>
    /// <param name="navigator">Opens the JIT setup page.</param>
    /// <param name="time">The clock of the summary's times.</param>
    /// <param name="dispatcher">Runs the blocking stop after the page has shown that it stops.</param>
    /// <param name="screen">
    /// The game screen that a program which uses the display runs on; null when the build has none,
    /// and such a program is then refused.
    /// </param>
    /// <param name="detachClock">
    /// Tells the time since the debugger detached, which prefixes each output line as <c>[mm:ss.f] </c>
    /// once it is known; null for lines without a prefix.
    /// </param>
    /// <param name="export">
    /// Writes the diagnostics export and returns the sentence to show; null when the build cannot
    /// export, and the page then has no button for it.
    /// </param>
    /// <param name="launchSession">
    /// Who has this launch's one session, the launch flow's own object; null where nothing else starts one.
    /// </param>
    public ConsoleViewModel(
        IGuestSession session,
        AppServices services,
        INavigator navigator,
        TimeProvider time,
        IUiDispatcher dispatcher,
        IGameScreen? screen = null,
        DetachClock? detachClock = null,
        Func<Task<string>>? export = null,
        LaunchSession? launchSession = null)
        : base((services ?? throw new ArgumentNullException(nameof(services))).Log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(navigator);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(dispatcher);
        _session = session;
        _services = services;
        _navigator = navigator;
        _time = time;
        _dispatcher = dispatcher;
        _screen = screen;
        _detach = detachClock;
        _export = export;
        _launchSession = launchSession ?? new LaunchSession();
        _launchSession.Changed += (_, _) => ShowWhetherTheSessionIsFree();
        _device = services.Diagnostics.Device;
        _memory = services.Diagnostics.Memory;
        services.Host.LinesReceived += OnLines;
        services.Host.EventReceived += OnEvent;
        services.Jit.Changed += OnJitChanged;
        _memory.Sampled += OnSampled;
        UpdateStatus();
        ShowWhetherTheSessionIsFree();
        _prefixObserved = ObservePrefixAsync();
    }

    /// <summary>Gets the page's heading.</summary>
    public override string Header => "Console";

    /// <summary>Gets the programs that the page offers.</summary>
    public IReadOnlyList<GuestProgram> Programs => _session.Programs;

    /// <summary>Gets why nothing can run in this build, or null when programs can run.</summary>
    public string? UnavailableText =>
        _session.Unavailable is null ? null : UiLanguage.InEnglish(() => _session.Unavailable ?? string.Empty);

    /// <summary>Gets what the programs and the runtime wrote, one line each, and what the console itself said.</summary>
    [ObservableProperty]
    public partial string Output { get; private set; } = string.Empty;

    /// <summary>Gets one short sentence about what is going on.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether this launch's session runs, from its start until it has ended. The head keeps
    /// the screen on meanwhile.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSessionRunning { get; private set; }

    /// <summary>Gets what became of the template prefix, or that it is being installed.</summary>
    [ObservableProperty]
    public partial string PrefixText { get; private set; } = PrefixBeingInstalled;

    /// <summary>Gets a value indicating whether the page offers JIT setup, because a run needs JIT and it is not ready.</summary>
    [ObservableProperty]
    public partial bool JitOfferVisible { get; private set; }

    /// <summary>Gets the sentence of the JIT offer.</summary>
    public string JitOfferText { get; } = "Windows programs need JIT. Open JIT setup, enable JIT, and come back.";

    /// <summary>Gets the message that a session has already run in this launch, or null.</summary>
    [ObservableProperty]
    public partial string? RelaunchMessage { get; private set; }

    /// <summary>Gets what went wrong with the last run, termination or stop, or null.</summary>
    [ObservableProperty]
    public partial string? FailureText { get; private set; }

    /// <summary>Gets a value indicating whether a run began, so that the summary is shown.</summary>
    [ObservableProperty]
    public partial bool SummaryVisible { get; private set; }

    /// <summary>Gets the summary of the run that began last, as label and value rows.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DiagnosticsRow> SummaryRows { get; private set; } = [];

    /// <summary>Gets a value indicating whether the page offers the diagnostics export.</summary>
    public bool ExportVisible => _export is not null;

    /// <summary>Gets the sentence about the last export, or null before the first.</summary>
    [ObservableProperty]
    public partial string? ExportText { get; private set; }

    /// <summary>
    /// Gets the lines that are kept, with the time prefix they got, oldest first, for the diagnostics
    /// export. They are more than the page shows. A line that a continuation grew is one entry.
    /// </summary>
    public IReadOnlyList<string> KeptLines => [.. _lines.Select(line => line.Text)];

    /// <summary>Gets how many older lines are no longer kept.</summary>
    public int RemovedLines => _removed;

    /// <summary>Runs the sample program, <c>console.exe</c>.</summary>
    /// <returns>A task that completes when the program has started, or the page has said why it did not.</returns>
    [RelayCommand(CanExecute = nameof(CanRunSample))]
    private Task RunSampleAsync() => RunProgramAsync(_session.Sample);

    /// <summary>Runs a program of the list.</summary>
    /// <param name="program">The program.</param>
    /// <returns>A task that completes when the program has started, or the page has said why it did not.</returns>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task RunAsync(GuestProgram? program) => RunProgramAsync(program);

    /// <summary>Pushes the JIT setup page.</summary>
    /// <param name="cancellationToken">Cancels the page's load.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    [RelayCommand]
    private Task OpenJitSetupAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new JitSetupViewModel(_services.Jit, _device, _memory, Log), cancellationToken);

    // The export works at any time, with or without a run. A second tap waits for the first.
    [RelayCommand]
    private async Task ExportAsync()
    {
        if (_export is not { } export)
        {
            return;
        }

        ExportText = "Writing the diagnostics export.";
        try
        {
            ExportText = await export();
            Log.Write(LogLevel.Information, LogSource, "The diagnostics export was written.");
        }
        catch (Exception exception)
        {
            // Only the type: a message of the file system names a path.
            ExportText = $"Writing the diagnostics export failed ({exception.GetType().Name}).";
            Log.Write(LogLevel.Warning, LogSource, $"The diagnostics export failed with {exception.GetType().Name}.");
        }
    }

    /// <summary>
    /// Adds a line of the console's own, with the time prefix and "console: " in front. The device
    /// test flavor uses it to put the summary of a run on the page.
    /// </summary>
    /// <param name="text">The sentence.</param>
    public void AddNote(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        AddConsoleLine(text);
    }

    [RelayCommand(CanExecute = nameof(CanTerminate))]
    private void Terminate()
    {
        if (_process is not { } process)
        {
            return;
        }

        try
        {
            _session.Terminate(process);
        }
        catch (Exception exception)
        {
            Fail("Ending the process", exception);
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void StopSession()
    {
        // The host's stop blocks the UI thread, so the page shows the state first.
        _stopping = true;
        UpdateStatus();
        NotifyStopCommands();
        _dispatcher.PostBackground(StopNow);
    }

    private void StopNow()
    {
        try
        {
            _session.Stop();
        }
        catch (Exception exception)
        {
            Fail("Stopping the session", exception);
        }
        finally
        {
            _stopping = false;
            UpdateStatus();
            NotifyStopCommands();
        }
    }

    private bool CanRun() => _session.Unavailable is null && !_starting && !IsSessionRunning && !IsSessionTaken;

    private bool IsSessionTaken => _launchSession.IsTakenFor(SessionUser.Console);

    // A game or the first try can take the session, and give it back when it started none.
    private void ShowWhetherTheSessionIsFree()
    {
        if (IsSessionTaken)
        {
            RelaunchMessage = _launchSession.IsUsed ? RelaunchText : TakenText;
        }
        else if (RelaunchMessage == TakenText)
        {
            RelaunchMessage = null;
        }

        NotifyRunCommands();
    }

    private bool CanRunSample() => CanRun() && _session.Sample is not null;

    private bool CanTerminate() => _process is not null;

    private bool CanStop() => IsSessionRunning && !_stopping;

    // Observes the installer's run once, so that its end is never an unobserved exception.
    private async Task ObservePrefixAsync()
    {
        string sentence;
        try
        {
            _prefix = await _session.PrefixInstall;
            sentence = PrefixSentence(_prefix);
        }
        catch (Exception exception)
        {
            sentence = "The template prefix could not be installed.";
            Log.Write(LogLevel.Warning, LogSource, $"The prefix installer failed with {exception.GetType().Name}.");
        }

        PrefixText = sentence;
        AddConsoleLine(sentence);
    }

    private static string PrefixSentence(PrefixInstallResult result)
    {
        var materialized = result.MaterializedFiles > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $" {result.MaterializedFiles:N0} files were materialized in {(long)result.MaterializeTime.TotalMilliseconds:N0} ms.")
            : string.Empty;
        return result.Outcome switch
        {
            PrefixInstallOutcome.Installed => $"The template prefix was installed into {result.PrefixFolder}.{materialized}",
            PrefixInstallOutcome.Updated => $"The template prefix in {result.PrefixFolder} was updated.{materialized}",
            PrefixInstallOutcome.AlreadyCurrent => $"The template prefix in {result.PrefixFolder} is up to date; nothing was installed.",
            PrefixInstallOutcome.NoTemplate => "This build holds no template prefix, so nothing was installed.",
            PrefixInstallOutcome.TemplateOlder =>
                $"The prefix in {result.PrefixFolder} comes from a newer template than this build's; it was left as it is.",
            PrefixInstallOutcome.Unmanaged => $"The prefix in {result.PrefixFolder} was not made by Paneport; it was left as it is.",
            _ => $"Installing the template prefix failed: {result.FailureReason ?? "no reason given"}.",
        };
    }

    private async Task RunProgramAsync(GuestProgram? program)
    {
        if (program is null || !CanRun() || !_launchSession.TryHold(SessionUser.Console))
        {
            return;
        }

        _starting = true;
        _lastProgram = program.Name;
        UpdateStatus();
        NotifyRunCommands();
        try
        {
            await StartAsync(program);
        }
        catch (Exception exception)
        {
            // Cancellation too: nothing may leave the command, where nothing would handle it.
            Fail("Running the program", exception);
        }
        finally
        {
            _starting = false;

            // Nothing happens here once the session was used.
            _launchSession.Release(SessionUser.Console);
            UpdateStatus();
            NotifyRunCommands();
        }
    }

    private async Task StartAsync(GuestProgram program)
    {
        var tap = _time.GetTimestamp();
        FailureText = null;
        RelaunchMessage = null;

        // Readings at the tap go into a record that replaces the last run's only once the host
        // accepted the start, so that a refused run leaves the earlier summary alone.
        var run = new Run(program.Name, tap);
        TakeReading(run);

        _services.Jit.Refresh();
        var ready = _services.Jit.Status is { State: JitState.Ready };
        if (!ready && !_sessionRan)
        {
            OfferJit();
            return;
        }

        await _prefixObserved;
        if (_prefix is not { PrefixExists: true })
        {
            FailureText = "The template prefix is not installed, so the program cannot run. " + PrefixText;
            return;
        }

        // The host admits one session in a launch and refuses a second before anything is drawn, so
        // a run after a session leaves the screen alone.
        if (program.UsesDisplay && !_sessionRan)
        {
            if (_screen is null)
            {
                FailureText = $"{program.Name} draws to the game screen, which this build does not have, so it cannot run.";
                return;
            }

            await _screen.ShowAsync(GameGraphics.Default);
            _screenShown = true;
        }

        try
        {
            _session.Start();
        }
        catch (NativeHostException exception) when (exception.Status == "JitNotReady")
        {
            HideScreen();
            OfferJit();
            return;
        }
        catch (NativeHostException exception) when (exception.Status == "SessionExists")
        {
            HideScreen();
            _launchSession.MarkUsed(SessionUser.Console);
            RelaunchMessage = RelaunchText;
            return;
        }
        catch
        {
            HideScreen();
            throw;
        }

        _sessionRan = true;
        _launchSession.MarkUsed(SessionUser.Console);
        IsSessionRunning = true;
        _process = null;
        _run = run;
        _jitOffered = false;
        JitOfferVisible = false;
        SummaryVisible = true;
        TakeReading(run);
        NotifyRunCommands();
        UpdateSummary();
        UpdateStatus();
        NotifyStopCommands();

        // The host sends no event for the start of a session, so the console says it.
        AddConsoleLine("Session started.");
        ulong process;
        try
        {
            process = await _session.LaunchAsync(program);
        }
        catch when (run.Phase == RunPhase.Started)
        {
            // The session still runs, without a program; the caller shows the failure.
            run.Phase = RunPhase.NotLaunched;
            HideScreen();
            throw;
        }
        catch
        {
            HideScreen();
            throw;
        }

        if (_run == run && run is { ProcessExited: false, Frozen: false })
        {
            _process = process;
            run.Phase = RunPhase.Running;
        }

        UpdateStatus();
        NotifyStopCommands();
    }

    // Takes the game screen away once for each time it was shown.
    private void HideScreen()
    {
        if (!_screenShown)
        {
            return;
        }

        _screenShown = false;
        try
        {
            _screen?.Hide();
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, LogSource, $"Hiding the game screen failed with {exception.GetType().Name}.");
        }
    }

    private void OfferJit()
    {
        _jitOffered = true;
        JitOfferVisible = true;
    }

    private void OnJitChanged(object? sender, EventArgs e)
    {
        if (_jitOffered && _services.Jit.Status is { State: JitState.Ready })
        {
            _jitOffered = false;
            JitOfferVisible = false;
        }
    }

    private void OnSampled(object? sender, EventArgs e)
    {
        if (_run is { Frozen: false } run && IsSessionRunning)
        {
            TakeReading(run);
            UpdateSummary();
        }
    }

    private void OnHostEvent(HostEventInfo hostEvent)
    {
        switch (hostEvent.Kind)
        {
            case SessionEvents.ProcessStarted or SessionEvents.ProcessExited when hostEvent.Parent != 0:
                OnChildEvent(hostEvent);
                break;
            case SessionEvents.ProcessStarted:
                AddConsoleLine("Process started.");
                if (_run is { Frozen: false, ProcessExited: false } started)
                {
                    _process = hostEvent.Handle;
                    started.Phase = RunPhase.Running;
                    Observe(started);
                }

                break;
            case SessionEvents.ProcessExited:
                var code = ExitCodeText(hostEvent.Code);
                AddConsoleLine($"Process exited with exit code {code}.");
                if (_run is { Frozen: false } exited)
                {
                    exited.ProcessExited = true;
                    exited.ExitCode = code;
                    exited.RunTime = _time.GetElapsedTime(exited.Tap);
                    exited.Phase = RunPhase.Exited;
                    Observe(exited);
                }

                _process = null;

                // What the program started may draw on; the session's end takes the screen away then.
                if (_run is not { HasChildren: true })
                {
                    HideScreen();
                }

                break;
            case SessionEvents.SessionEnded:
                AddConsoleLine(hostEvent.Code == 0
                    ? "Session ended."
                    : string.Create(CultureInfo.InvariantCulture, $"Session ended with status {hostEvent.Code}."));
                if (hostEvent.LeftBehind > 0)
                {
                    AddConsoleLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Processes left behind: {hostEvent.LeftBehind}. Restarting Paneport frees their memory."));
                }

                IsSessionRunning = false;
                _process = null;
                HideScreen();
                NotifyRunCommands();
                if (_run is { Frozen: false } ended)
                {
                    TakeReading(ended);
                    ended.LeftBehind = hostEvent.LeftBehind;
                    ended.Phase = RunPhase.Ended;
                    ended.Frozen = true;
                    UpdateSummary();
                }

                break;
            default:
                return;
        }

        UpdateStatus();
        NotifyStopCommands();
    }

    private void OnEvent(object? sender, HostEventInfo hostEvent) => OnHostEvent(hostEvent);

    // The start or the end of a program that another one started. An end without a start is that of a
    // program that was ended, or could not be created, before it ran.
    private void OnChildEvent(HostEventInfo hostEvent)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"Process {hostEvent.Handle}");
        var run = _run is { Frozen: false } current ? current : null;
        if (hostEvent.Kind == SessionEvents.ProcessStarted)
        {
            var helper = hostEvent.Role == ProgramRole.Helper ? " as a helper" : string.Empty;
            AddConsoleLine(string.Create(CultureInfo.InvariantCulture, $"{name} started by process {hostEvent.Parent}{helper}."));
            run?.Children.Add(hostEvent.Handle);
        }
        else
        {
            var early = run is not null && !run.Children.Contains(hostEvent.Handle) ? " before it ran" : string.Empty;
            AddConsoleLine($"{name} exited with exit code {ExitCodeText(hostEvent.Code)}{early}.");
            run?.EndedChildren.Add(hostEvent.Handle);
        }

        if (run is not null)
        {
            Observe(run);
        }
    }

    // The summary changes at a session event with a fresh reading too.
    private void Observe(Run run)
    {
        TakeReading(run);
        UpdateSummary();
    }

    private static string ExitCodeText(long code) => code is > 255 or < 0
        ? string.Create(CultureInfo.InvariantCulture, $"{code} (0x{unchecked((uint)code):X8})")
        : code.ToString(CultureInfo.InvariantCulture);

    // Reads the memory budget, the thermal state and the JIT pool; a reading that fails is skipped.
    private void TakeReading(Run run)
    {
        var elapsed = _time.GetElapsedTime(run.Tap);
        try
        {
            run.Observe(_services.Host.GetMemoryBudget());
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Debug, LogSource, $"Reading the memory budget failed with {exception.GetType().Name}.");
        }

        try
        {
            run.Observe(elapsed, _device.ReadThermalState());
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Debug, LogSource, $"Reading the thermal state failed with {exception.GetType().Name}.");
        }

        if (_services.Jit.Status is { } jit)
        {
            run.PoolMiB = jit.PoolMiB;
        }
    }

    private void OnLines(object? sender, IReadOnlyList<HostLogEntry> entries)
    {
        var now = _time.GetTimestamp();
        foreach (var entry in entries)
        {
            if (_run is { Frozen: false } run)
            {
                run.Dropped += entry.DroppedLines;
                if (entry is { Source: HostLineSource.GuestOutput, DroppedLines: 0 } && run.FirstOutput is null)
                {
                    run.FirstOutput = _time.GetElapsedTime(run.Tap, now);
                }
            }

            Add(entry);
        }

        Show();
        if (_run is { Frozen: false })
        {
            UpdateSummary();
        }
    }

    // Adds a line of the host's log to the output, without showing it yet.
    private void Add(HostLogEntry entry)
    {
        if (entry.Source == HostLineSource.Host
            && entry.Text.StartsWith(AddressMapPrefix, StringComparison.Ordinal)
            && !entry.Text.StartsWith(AddressMapSummary, StringComparison.Ordinal))
        {
            return;
        }

        var prefix = PrefixOf(entry.Source);
        if (entry.DroppedLines > 0)
        {
            _lines.Add(new OutputLine(string.Create(CultureInfo.InvariantCulture, $"{TimePrefix()}{prefix}[{entry.DroppedLines} lines dropped]"), null, 0));
        }
        else if (entry.IsContinuation && _lines.Count > 0 && _lines[^1] is { Source: { } last } tail
            && last == entry.Source && tail.Process == entry.Process
            && tail.Text.Length + entry.Text.Length <= MaxLineLength)
        {
            _lines[^1] = tail with { Text = tail.Text + entry.Text };
        }
        else
        {
            _lines.Add(new OutputLine(TimePrefix() + prefix + entry.Text, entry.Source, entry.Process));
        }

        Trim();
    }

    private void AddConsoleLine(string text)
    {
        _lines.Add(new OutputLine(TimePrefix() + "console: " + text, null, 0));
        Trim();
        Show();
    }

    // The time since the detach as "[mm:ss.f] ", or nothing while it is not known.
    private string TimePrefix() => _detach?.SinceDetach is { } since ? $"[{DetachClock.Text(since)}] " : string.Empty;

    private void Trim()
    {
        if (_lines.Count > MaxKeptLines)
        {
            var excess = _lines.Count - MaxKeptLines;
            _lines.RemoveRange(0, excess);
            _removed += excess;
        }
    }

    // Sets the output once, however many lines were added.
    private void Show()
    {
        var text = string.Join('\n', _lines.TakeLast(MaxLines).Select(line => line.Text));
        var hidden = _removed + Math.Max(0, _lines.Count - MaxLines);
        Output = hidden > 0
            ? string.Create(CultureInfo.InvariantCulture, $"[{hidden} earlier lines not shown]\n") + text
            : text;
    }

    private static string PrefixOf(HostLineSource source) => source switch
    {
        HostLineSource.GuestOutput => string.Empty,
        HostLineSource.GuestErrors => "stderr: ",
        HostLineSource.Runtime => "runtime: ",
        _ => "host: ",
    };

    private void Fail(string what, Exception exception)
    {
        FailureText = exception is NativeHostException { Status: { } status } host
            ? $"{what} failed ({status}): {host.Message}"
            : exception is NativeHostException hostWithoutStatus
                ? $"{what} failed: {hostWithoutStatus.Message}"
                : $"{what} failed ({exception.GetType().Name}).";
        Log.Write(
            LogLevel.Warning,
            LogSource,
            exception is NativeHostException { Status: { } name }
                ? $"{what} failed ({name})."
                : $"{what} failed with {exception.GetType().Name}.");
    }

    private void UpdateStatus()
    {
        if (_session.Unavailable is not null)
        {
            Status = "Programs cannot run in this build.";
        }
        else if (_stopping)
        {
            Status = "Stopping the session.";
        }
        else if (_starting)
        {
            Status = $"Starting {_lastProgram}.";
        }
        else
        {
            Status = _run switch
            {
                null => "Nothing has run yet.",
                { Phase: RunPhase.Started } run => $"Starting {run.Program}.",
                { Phase: RunPhase.Running } run => $"Running {run.Program}.",
                { Phase: RunPhase.NotLaunched } run => $"{run.Program} did not start.",
                { Phase: RunPhase.Exited, ChildrenRun: true } run =>
                    $"{run.Program} exited with exit code {run.ExitCode}, and a program that it started still runs.",
                { Phase: RunPhase.Exited } run => $"{run.Program} exited with exit code {run.ExitCode}.",
                _ => "The session ended.",
            };
        }
    }

    private void UpdateSummary()
    {
        if (_run is not { } run)
        {
            return;
        }

        SummaryRows =
        [
            new("Program", run.Program),
            new("Exit code", run.ExitCode ?? "Not yet"),
            .. ProcessRows(run),
            new("Time from tap to first output line", run.FirstOutput is { } first ? Milliseconds(first) : "Not yet"),
            new("Run time", run.RunTime is { } time ? Milliseconds(time) : "Not yet"),
            new("Peak memory footprint", run.HasBudget ? Megabytes(run.PeakFootprintBytes) : NotRead),
            new("Memory limit", run.HasBudget ? $"lowest {Megabytes(run.LowestLimitBytes)}, highest {Megabytes(run.HighestLimitBytes)}" : NotRead),
            new("Thermal states", run.Thermal.Count == 0 ? NotRead : ThermalText(run.Thermal)),
            new("JIT pool granted", run.PoolMiB is { } pool ? string.Create(CultureInfo.InvariantCulture, $"{pool} MiB") : NotRead),
            new("Lines dropped", run.Dropped.ToString("N0", CultureInfo.InvariantCulture)),
        ];
    }

    // The rows of a run with more than its one program, and of one that did not end cleanly.
    private static IEnumerable<DiagnosticsRow> ProcessRows(Run run)
    {
        if (run.HasChildren)
        {
            var neverRan = run.EndedChildren.Count(handle => !run.Children.Contains(handle));
            var counts = string.Create(
                CultureInfo.InvariantCulture, $"{run.Children.Count} started, {run.EndedChildren.Count - neverRan} ended");
            yield return new("Programs it started", neverRan == 0
                ? counts
                : string.Create(CultureInfo.InvariantCulture, $"{counts}, {neverRan} never ran"));
        }

        if (run.LeftBehind > 0)
        {
            yield return new("Processes left behind", run.LeftBehind.ToString("N0", CultureInfo.InvariantCulture));
        }
    }

    private static string Milliseconds(TimeSpan time) =>
        string.Create(CultureInfo.InvariantCulture, $"{(long)time.TotalMilliseconds:N0} ms");

    // Whole megabytes, rounded down, as the Diagnostics page shows them.
    private static string Megabytes(ulong bytes) =>
        string.Create(CultureInfo.InvariantCulture, $"{bytes / MemoryLimitCheck.BytesPerMegabyte:N0} MB");

    private static string ThermalText(IReadOnlyList<(TimeSpan Elapsed, ThermalState State)> changes) => string.Join(
        ", ",
        changes.Select(change => string.Create(
            CultureInfo.InvariantCulture,
            $"{SteamGateTexts.Thermal(change.State)} at {change.Elapsed.TotalSeconds:F1} s")));

    private void NotifyRunCommands()
    {
        RunSampleCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
    }

    private void NotifyStopCommands()
    {
        TerminateCommand.NotifyCanExecuteChanged();
        StopSessionCommand.NotifyCanExecuteChanged();
    }

    private enum RunPhase
    {
        Started,
        NotLaunched,
        Running,
        Exited,
        Ended,
    }

    private readonly record struct OutputLine(string Text, HostLineSource? Source, ulong Process);

    // What one run reads and sums up. A new record replaces the last one when the host accepts a start.
    private sealed class Run(string program, long tap)
    {
        public string Program { get; } = program;

        public long Tap { get; } = tap;

        public RunPhase Phase { get; set; } = RunPhase.Started;

        public bool ProcessExited { get; set; }

        public bool Frozen { get; set; }

        public string? ExitCode { get; set; }

        public TimeSpan? FirstOutput { get; set; }

        public TimeSpan? RunTime { get; set; }

        public ulong Dropped { get; set; }

        public bool HasBudget { get; private set; }

        public ulong PeakFootprintBytes { get; private set; }

        public ulong LowestLimitBytes { get; private set; }

        public ulong HighestLimitBytes { get; private set; }

        public uint? PoolMiB { get; set; }

        // The processes that the program and its children started, by handle, and those that ended.
        public HashSet<ulong> Children { get; } = [];

        public HashSet<ulong> EndedChildren { get; } = [];

        public bool HasChildren => Children.Count > 0 || EndedChildren.Count > 0;

        public bool ChildrenRun => Children.Any(handle => !EndedChildren.Contains(handle));

        public uint LeftBehind { get; set; }

        public List<(TimeSpan Elapsed, ThermalState State)> Thermal { get; } = [];

        public void Observe(MemoryBudget budget)
        {
            PeakFootprintBytes = Math.Max(PeakFootprintBytes, budget.FootprintBytes);
            LowestLimitBytes = HasBudget ? Math.Min(LowestLimitBytes, budget.LimitBytes) : budget.LimitBytes;
            HighestLimitBytes = Math.Max(HighestLimitBytes, budget.LimitBytes);
            HasBudget = true;
        }

        public void Observe(TimeSpan elapsed, ThermalState state)
        {
            if (Thermal.Count == 0 || Thermal[^1].State != state)
            {
                Thermal.Add((elapsed, state));
            }
        }
    }
}

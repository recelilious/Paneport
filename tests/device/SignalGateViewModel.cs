// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Foundation;
using Paneport.Core.Diagnostics;
using Paneport.Core.Gates;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Interop;
using UIKit;

namespace Paneport.DeviceTest;

// The signal gate page (L2 steps 11 to 13 and 15, docs/design/signals.md section 9): the startup
// check, a run of four hours or of ten minutes with live counters, and the result screen, which
// shows the run's record: the build, the device, the counters, the verdict and the run's memory
// and thermal state (S2.0.2). While a run lasts the screen stays on, and the run turns invalid if
// the app leaves the foreground. The record store keeps the run in a file, so that its result
// outlives the app. The page lives on the UI thread.
internal sealed class SignalGateViewModel : PageViewModel
{
    private const string LogSource = "SignalGate";
    private const string NoRunStatus = "No run yet.";

    // The null-reference exceptions that each refresh throws on the main thread, each with its read
    // through a null pointer.
    private const int MainThreadExceptions = 64;

    private static readonly TimeSpan s_refreshInterval = TimeSpan.FromSeconds(1);

    // How often the record of a run that goes on is written.
    private static readonly TimeSpan s_recordInterval = TimeSpan.FromMinutes(1);

    private readonly DiagnosticsSources _diagnostics;
    private readonly SignalGateRecordStore _records;
    private readonly PersonalDataRedactor _redactor;
    private SignalGateRun? _run;
    private GateRunMetrics _metrics = new();
    private IDisposable? _following;
    private DateTimeOffset _started;
    private TimeSpan _recordedAt;
    private IDisposable? _timer;
    private NSObject? _backgroundObserver;
    private string _startupCheck = string.Empty;
    private string _status = NoRunStatus;
    private string _counters = string.Empty;
    private string _result = string.Empty;

    public SignalGateViewModel(
        DiagnosticsSources diagnostics, SignalGateRecordStore records, PersonalDataRedactor redactor, ILog log)
        : base(log)
    {
        _diagnostics = diagnostics;
        _records = records;
        _redactor = redactor;
        StartGateRunCommand = new RelayCommand(() => Start(SignalGate.GateDuration), CanStart);
        StartShortRunCommand = new RelayCommand(() => Start(SignalGate.ShortDuration), CanStart);
        StopCommand = new RelayCommand(StopEarly, () => _run is { Finished: false });
        CheckStartup();
    }

    public override string Header => "Signal gate";

    public static string Description =>
        "Runs the signal dispatcher's stress test: a managed null-reference loop that also reads through a "
            + "null pointer, marked native threads that fault on a guard page and a read-only page, unmarked "
            + "threads that fault in a guest reservation, garbage collections and a heartbeat. Start the run, "
            + "leave the app in the foreground without touching it, and read the result when the timer ends.";

    public RelayCommand StartGateRunCommand { get; }

    public RelayCommand StartShortRunCommand { get; }

    public RelayCommand StopCommand { get; }

    // L2 step 11: the call that turned off Mono's crash chaining, and the dispatcher's six signals.
    public string StartupCheck
    {
        get => _startupCheck;
        private set => SetProperty(ref _startupCheck, value);
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    // L2 step 12: the live counters.
    public string Counters
    {
        get => _counters;
        private set => SetProperty(ref _counters, value);
    }

    // L2 steps 13 and 15: the record of the run that ended, or of an earlier launch, as it was written.
    public string Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    private static string SignalName(int signal) => signal switch
    {
        4 => "SIGILL",
        5 => "SIGTRAP",
        6 => "SIGABRT",
        8 => "SIGFPE",
        10 => "SIGBUS",
        11 => "SIGSEGV",
        _ => string.Create(CultureInfo.InvariantCulture, $"signal {signal}"),
    };

    protected override void OnShown()
    {
        if (_run is null)
        {
            CheckStartup();
        }
    }

    // Until a run starts in this launch, the page shows what an earlier launch recorded.
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (_run is not null)
        {
            return;
        }

        var reading = await _records.ReadAsync(cancellationToken);
        if (_run is null)
        {
            Status = reading == SignalGateRecordReading.None ? NoRunStatus : reading.Message;
            Result = reading.Text;
        }
    }

    private bool CanStart() => _run is null or { Finished: true };

    private void CheckStartup()
    {
        string dispatcher;
        try
        {
            var replaced = HostTestExports.CheckSignalsInstalled();
            dispatcher = replaced == 0
                ? "installed for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT"
                : $"not installed: {SignalName(replaced)} has another handler";
        }
        catch (Exception exception)
        {
            dispatcher = $"not checked ({exception.GetType().Name})";
        }

        StartupCheck = $"Crash chaining: {_diagnostics.CrashChaining.Description}\nDispatcher: {dispatcher}";
    }

    private void Start(TimeSpan target)
    {
        SignalGateRun run;
        try
        {
            run = new SignalGateRun(target, TimeProvider.System);
            run.Start();
            _run = run;
            _started = TimeProvider.System.GetUtcNow();
        }
        catch (Exception exception)
        {
            if (_run is null)
            {
                // The text of an earlier launch must not stand under this line as its result.
                Result = string.Empty;
            }

            // A message can hold a local path, as a library that fails to load does.
            Status = _redactor.Redact($"FAIL: the run did not start ({exception.GetType().Name}: {exception.Message})");
            Log.Write(LogLevel.Warning, LogSource, $"The run did not start ({exception.GetType().Name}).");
            return;
        }

        _following?.Dispose();
        _metrics = new GateRunMetrics();
        _following = _metrics.Follow(_diagnostics.Memory);
        UIApplication.SharedApplication.IdleTimerDisabled = true;
        _backgroundObserver = UIApplication.Notifications.ObserveDidEnterBackground((_, _) => _run?.MarkLeftForeground());
        _timer = DispatcherTimer.Run(Refresh, s_refreshInterval);
        Result = string.Empty;
        Status = $"Running: leave the app in the foreground for {SignalGate.Clock(target)}.";
        Log.Write(LogLevel.Information, LogSource, $"A run of {SignalGate.Clock(target)} started.");
        UpdateCommands();
        _ = SaveAsync(MakeRecord(run, SignalGateRunStatus.Running, run.Snapshot(), null));
        Refresh();
    }

    private bool Refresh()
    {
        if (_run is not { Finished: false } run)
        {
            return false;
        }

        if (run.Elapsed >= run.Target)
        {
            Finish(run, SignalGateRunStatus.Ended, "The run ended at its target.");
            return false;
        }

        run.ThrowOnCallingThread(MainThreadExceptions);
        var counters = run.Snapshot();
        Counters = SignalGateRecord.CountersText(counters, run.Target);
        if (counters.Duration - _recordedAt >= s_recordInterval)
        {
            _ = SaveAsync(MakeRecord(run, SignalGateRunStatus.Running, counters, null));
        }

        return true;
    }

    private void StopEarly()
    {
        if (_run is { Finished: false } run)
        {
            Finish(run, SignalGateRunStatus.Stopped, "The run was stopped before its target.");
        }
    }

    private void Finish(SignalGateRun run, SignalGateRunStatus end, string status)
    {
        var counters = run.Stop();
        var result = SignalGate.Evaluate(counters, run.Target);
        var record = MakeRecord(run, end, counters, result);
        _following?.Dispose();
        _following = null;
        SaveEnd(record);
        _timer?.Dispose();
        _timer = null;
        _backgroundObserver?.Dispose();
        _backgroundObserver = null;
        UIApplication.SharedApplication.IdleTimerDisabled = false;

        // The record holds the counters and the verdict, so the page shows it alone.
        Counters = string.Empty;
        Result = record.ToText(_redactor).TrimEnd('\n');
        Status = $"{status} Verdict: {result.Verdict}.";
        Log.Write(LogLevel.Information, LogSource, $"A run of {SignalGate.Clock(run.Target)} ended: {result.Verdict}.");
        UpdateCommands();
    }

    // Keeps the end of a run. iOS may suspend the app a moment after the lock button is pressed, so the write
    // has a background task, which ends once: when the write completes, or when iOS takes the time back.
    private void SaveEnd(SignalGateRecord record)
    {
        var application = UIApplication.SharedApplication;
        var task = UIApplication.BackgroundTaskInvalid;
        var ended = 0;

        void endTask()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0 && task != UIApplication.BackgroundTaskInvalid)
            {
                application.EndBackgroundTask(task);
            }
        }

        // iOS calls the handler on the main thread, where this method runs, so never before the
        // assignment. EndBackgroundTask may be called on any thread.
        task = application.BeginBackgroundTask(endTask);
        _ = EndAfterAsync(SaveAsync(record), endTask);
    }

    private static async Task EndAfterAsync(Task write, Action end)
    {
        await write.ConfigureAwait(false);
        end();
    }

    // Keeps the run in the record file. The store writes on a thread of the thread pool and logs a write
    // that fails, so nothing here waits for the storage or changes the run.
    private Task SaveAsync(SignalGateRecord record)
    {
        _recordedAt = record.Counters.Duration;
        return _records.SaveAsync(record);
    }

    private SignalGateRecord MakeRecord(
        SignalGateRun run, SignalGateRunStatus status, SignalGateCounters counters, SignalGateResult? result) =>
        new(_diagnostics.Build.Version, _diagnostics.Build.Commit, _started, TimeProvider.System.GetUtcNow(), run.Target, status, counters, result)
        {
            BuildAndDevice = [$"Build: {GateSummary.BuildText(_diagnostics.Build)}", GateSummary.DeviceLine(_diagnostics.Device)],
            MemoryAndThermal = _metrics.Lines(),
        };

    private void UpdateCommands()
    {
        StartGateRunCommand.NotifyCanExecuteChanged();
        StartShortRunCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }
}

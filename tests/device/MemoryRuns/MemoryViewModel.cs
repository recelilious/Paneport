// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The memory page (docs/design/memory.md sections 2, 9 and 11): what the governor reads now, the canary of
// the memory tier, and the runs that measure how memory grows near the limit and how iOS answers. Three of
// the runs end the app on purpose, so everything goes into a file as it happens, and the page shows the
// file's runs when it opens. Opening the page starts nothing. The menu keeps one page for the life of the
// app, because a run goes on while the tester looks elsewhere. No iOS type, so that Paneport.Core.Tests
// compiles it too.
internal sealed partial class MemoryViewModel : PageViewModel
{
    public const string ClosesTheApp =
        "The three runs that fill \"until iOS closes the app\" end with the app gone from the screen. That is the measurement, not a fault: open the app again, come back to this page, and it shows the run.";

    private const string LogSource = "MemoryRuns";
    private const string NoRecord = "No run recorded yet.";
    private const string LeftTheScreen = "the app left the screen";
    private const string ProgramRuns = "Not started: a Windows program is running, and only the watch goes beside one.";

    // How many runs the page shows. The file keeps them all.
    private const int ShownRuns = 8;

    // How often a run renews the page's line: its readings come up to a hundred times a second.
    private const double ProgressMilliseconds = 250;

    private readonly IMemoryRunDevice _device;
    private readonly MemoryRecordFile _record;
    private readonly string _build;
    private readonly TimeProvider _time;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<string, Task> _share;
    private readonly Action<bool> _keepScreenOn;
    private readonly Func<bool> _isProgramRunning;
    private MemoryRunner? _runner;
    private MemoryRunPlan? _plan;

    public MemoryViewModel(
        IMemoryRunDevice device,
        MemoryRecordFile record,
        string commit,
        TimeProvider time,
        IUiDispatcher dispatcher,
        Func<string, Task> share,
        Action<bool> keepScreenOn,
        Func<bool> isProgramRunning,
        ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(commit);
        _device = device;
        _record = record;
        _build = commit.Length > 7 && !commit.Contains(' ', StringComparison.Ordinal) ? commit[..7] : commit;
        _time = time;
        _dispatcher = dispatcher;
        _share = share;
        _keepScreenOn = keepScreenOn;
        _isProgramRunning = isProgramRunning;
    }

    public override string Header => "Memory";

    public static string Description =>
        "Shows the memory limit, the footprint, its peak, the Game Mode flag and the thermal state, and measures how iOS answers when memory runs out. "
            + "Each reading and each pressure report goes to a file at once. Start a run with no game and no Windows program running, except the one that watches a game. "
            + "The canary writes 512 MiB through the memory tier's file and passes when the footprint grows by less than an eighth of that. Not yet verified on device.";

    // What the governor reads now, once the tester asked for it.
    [ObservableProperty]
    public partial string MemoryNow { get; private set; } = string.Empty;

    // What the page does now, or how the last run ended.
    [ObservableProperty]
    public partial string Status { get; private set; } = "Nothing runs.";

    // The runs of the record, the newest first.
    [ObservableProperty]
    public partial string Results { get; private set; } = NoRecord;

    // The app went to the background. A run that holds its fill ends there, because iOS would close the
    // suspended app for its memory and the record would not say why; the other runs only note it, and so
    // does a fill that has freed its memory, whose reports after a trip to the background are asked for.
    public void EnteredBackground()
    {
        _runner?.Note("the app entered the background");
        if (_plan is { Fills: true } && _runner is { HasFreed: false })
        {
            _runner?.Stop(LeftTheScreen);
        }
    }

    public void EnteredForeground() => _runner?.Note("the app came back to the foreground");

    // The record is read once a run has ended, never while one writes.
    protected override Task OnLoadAsync(CancellationToken cancellationToken) =>
        _runner is null ? ShowRecordAsync(cancellationToken) : Task.CompletedTask;

    [RelayCommand]
    private void ReadStatus()
    {
        try
        {
            MemoryNow = Describe(_device.ReadStatus());
        }
        catch (Exception exception)
        {
            MemoryNow = $"FAIL: {exception.GetType().Name}";
        }
    }

    // One run at a time: the command cannot run again until this returns.
    [RelayCommand]
    private async Task StartAsync(MemoryRunPlan? plan)
    {
        if (plan is null)
        {
            return;
        }

        if (plan.Kind != MemoryRunKind.Watch && _isProgramRunning())
        {
            Status = ProgramRuns;
            return;
        }

        var runner = new MemoryRunner(_device, _record, _time);
        var shown = double.NegativeInfinity;
        void progress(MemoryRunReading reading)
        {
            if (reading.Milliseconds - shown >= ProgressMilliseconds)
            {
                shown = reading.Milliseconds;
                _dispatcher.Post(() => ShowProgress(runner, plan, reading));
            }
        }

        _runner = runner;
        _plan = plan;
        Status = $"{plan.Title}: starting.";
        Log.Write(LogLevel.Information, LogSource, $"The run {plan.Id} started.");
        StopCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        if (plan.Kind != MemoryRunKind.Watch)
        {
            _keepScreenOn(true);
        }

        var end = await Task.Factory.StartNew(
            () => runner.Run(plan, _build, progress), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        _runner = null;
        _plan = null;
        if (plan.Kind != MemoryRunKind.Watch)
        {
            _keepScreenOn(false);
        }

        Status = end;
        Log.Write(LogLevel.Information, LogSource, $"The run {plan.Id} is over. {end}");
        StopCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        await ShowRecordAsync(CancellationToken.None);
    }

    // The canary ends by itself, in seconds, and cannot be stopped.
    private bool CanStop() => _runner is not null && _plan is { Kind: not MemoryRunKind.TierCanary };

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => _runner?.Stop("stopped by the tester");

    private bool CanExport() => _runner is null;

    // The file itself, which holds times, sizes and the build, and nothing personal.
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (!File.Exists(_record.Path))
        {
            Status = "Nothing to export: no run is recorded yet.";
            return;
        }

        await _share(_record.Path);
    }

    private void ShowProgress(MemoryRunner runner, MemoryRunPlan plan, MemoryRunReading reading)
    {
        // A line that waited behind the run's end must not cover how it ended.
        if (ReferenceEquals(runner, _runner))
        {
            Status = string.Create(
                CultureInfo.InvariantCulture,
                $"{plan.Title}: {reading.Milliseconds / 1000:F1} s, {reading.WrittenMebibytes} MiB written, footprint {reading.FootprintMebibytes:F0} MiB, {reading.AvailableMebibytes:F0} MiB left of {reading.LimitMebibytes:F0}.");
        }
    }

    private async Task ShowRecordAsync(CancellationToken cancellationToken)
    {
        try
        {
            Results = await Task.Run(ReadRecord, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Results = "The record could not be read.";
        }
    }

    private string ReadRecord()
    {
        var runs = _record.Read();
        return runs.Count == 0
            ? NoRecord
            : string.Join("\n\n", runs.Reverse().Take(ShownRuns).Select(run => run.Describe()));
    }

    private static string Describe(MemoryStatus status) => string.Create(
        CultureInfo.InvariantCulture,
        $"Limit {Mib(status.Budget.LimitBytes)} MiB, available {Mib(status.Budget.AvailableBytes)} MiB, footprint {Mib(status.Budget.FootprintBytes)} MiB, peak {Mib(status.PeakFootprintBytes)} MiB, highest limit {Mib(status.HighestLimitBytes)} MiB.\nGame Mode level: {(status.Budget.GameModeLevelReached ? "reached" : "not reached")}. Thermal state: {status.Thermal}. Pressure: {status.Pressure}.\nJIT pool {Mib(status.JitPoolBytes)} MiB; physical memory reported to Windows {Mib(status.PhysicalMemoryBytes)} MiB.");

    private static ulong Mib(ulong bytes) => bytes / (1024 * 1024);
}

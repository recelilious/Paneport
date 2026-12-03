// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Jit;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The JIT setup screen: the steps that the user follows, the Enable JIT button, the state of the
/// host's JIT provider with a progress indicator, the reason of a failure, the foreign-debugger
/// message, the warning for an iOS build that is not on the verified list, and the figures that
/// the evidence record of L3 asks for (C-0006 sections 3, 5 and 6).
/// </summary>
/// <remarks>
/// <para>
/// While the page is shown it follows <see cref="JitFlow.Changed"/> and the memory timeline's
/// samples, which the app head takes once a second on the UI thread: a mapped region and a debugger
/// that is not StikDebug raise no host event, so the timeline's tick is what reads them. The host
/// reads the debugger flags on its own only once StikDebug was asked for, so while the state is not
/// enabled, the tick, like showing the page, has the host read them afresh.
/// </para>
/// <para>
/// The page never shows or logs the bundle identifier or the process identifier, which the request
/// holds (C-0012 section 4).
/// </para>
/// </remarks>
public sealed partial class JitSetupViewModel : PageViewModel
{
    private readonly JitFlow _flow;
    private readonly IDeviceInfo _device;
    private readonly MemoryMonitor _memory;

    /// <summary>Creates the page.</summary>
    /// <param name="flow">The app's JIT flow.</param>
    /// <param name="device">The device, whose model and iOS build the page shows and checks against the verified list.</param>
    /// <param name="memory">The memory timeline, whose samples drive the page's readings.</param>
    /// <param name="log">The log.</param>
    public JitSetupViewModel(JitFlow flow, IDeviceInfo device, MemoryMonitor memory, ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(memory);
        _flow = flow;
        _device = device;
        _memory = memory;
        BuildWarning = BuildWarningOf(device, flow.VerifiedBuilds);
        Update();
    }

    /// <summary>Gets the page's heading.</summary>
    public override string Header => "JIT setup";

    /// <summary>Gets the sentence above the steps.</summary>
    public string Intro { get; } =
        "Paneport needs JIT to run Windows programs. iOS runs newly written code only from memory that a debugger has prepared, "
        + "so Paneport asks StikDebug, a separate app, to attach for a moment. You do this once each time Paneport starts.";

    /// <summary>Gets the steps, in order.</summary>
    public IReadOnlyList<string> Steps { get; } =
    [
        "1. Install StikDebug and finish its own setup once: import the pairing file and install LocalDevVPN.",
        "2. Turn LocalDevVPN on.",
        "3. Tap Enable JIT below. iOS opens StikDebug.",
        "4. Wait until Paneport is back, or switch back to it yourself.",
        "5. The state below must reach ready.",
    ];

    /// <summary>Gets the state in plain words with the contract's name, such as <c>Not enabled (not_debugged)</c>.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    /// <summary>Gets one sentence about the state.</summary>
    [ObservableProperty]
    public partial string StateMessage { get; private set; } = string.Empty;

    /// <summary>Gets whether the state is one in which Paneport is working: show a progress indicator.</summary>
    [ObservableProperty]
    public partial bool IsWorking { get; private set; }

    /// <summary>Gets how far the request is, such as <c>2 of 4 regions</c>, while the pool is requested; otherwise null.</summary>
    [ObservableProperty]
    public partial string? ProgressText { get; private set; }

    /// <summary>Gets the reason of a failure and what to do, or null unless the state is failed.</summary>
    [ObservableProperty]
    public partial string? FailureText { get; private set; }

    /// <summary>Gets the message about a debugger that is not StikDebug's, or null when there is none.</summary>
    [ObservableProperty]
    public partial string? ForeignDebuggerText { get; private set; }

    /// <summary>Gets the message that iOS did not open StikDebug, or null.</summary>
    [ObservableProperty]
    public partial string? OpenFailedText { get; private set; }

    /// <summary>Gets the warning that JIT is not verified on this iOS build, or null when it is.</summary>
    public string? BuildWarning { get; }

    /// <summary>Gets the figures of the evidence record, as label and value rows.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DiagnosticsRow> DetailRows { get; private set; } = [];

    /// <summary>Gets the states that the app observed, oldest first, each with its UTC time to the millisecond.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Timeline { get; private set; } = [];

    /// <inheritdoc />
    protected override void OnShown()
    {
        _flow.Changed += OnFlowChanged;
        _memory.Sampled += OnSampled;
        _flow.NoteForeground();
        Update();
    }

    /// <inheritdoc />
    protected override void OnHidden()
    {
        _flow.Changed -= OnFlowChanged;
        _memory.Sampled -= OnSampled;
    }

    /// <summary>
    /// Opens StikDebug, which attaches to Paneport. It is enabled only while the state is not
    /// enabled, also with a foreign debugger, and while no attempt is waiting for iOS.
    /// </summary>
    /// <returns>A task that completes when iOS has answered.</returns>
    [RelayCommand(CanExecute = nameof(CanEnable))]
    private Task EnableAsync() => _flow.EnableAsync();

    private bool CanEnable() =>
        _flow.Status is { State: JitState.NotDebugged } && !_flow.Opening;

    private void OnFlowChanged(object? sender, EventArgs e) => Update();

    // The sample comes once a second; reading the state then shows the regions. While JIT is not
    // enabled, the host reads the debugger flags only when it is told to, so the tick tells it, and
    // a foreign debugger shows that came or left while the page is open.
    private void OnSampled(object? sender, EventArgs e)
    {
        if (_flow.Status is { State: JitState.NotDebugged })
        {
            _flow.NoteForeground();
        }
        else
        {
            _flow.Refresh();
        }
    }

    private static string? BuildWarningOf(IDeviceInfo device, VerifiedIosBuilds verified) =>
        verified.IsVerified(device.SystemBuild)
            ? null
            : $"JIT has not been verified on iOS {device.SystemVersion} (build {device.SystemBuild}). "
                + "You can go on, but it may not work.";

    private static string YesNo(bool value) => value ? "Yes" : "No";

    private static string Milliseconds(ulong value) => string.Create(CultureInfo.InvariantCulture, $"{value:N0} ms");

    private void Update()
    {
        var status = _flow.Status;
        StateText = JitTexts.State(status);
        StateMessage = JitTexts.Message(status);
        var state = status?.State;
        IsWorking = state is JitState.DebuggerAttached or JitState.Requesting or JitState.WaitingDetach or JitState.Verifying;
        ProgressText = status is { State: JitState.Requesting, RegionsPlanned: > 0 } requesting
            ? string.Create(CultureInfo.InvariantCulture, $"{requesting.RegionsMapped} of {requesting.RegionsPlanned} regions")
            : null;
        FailureText = status is { State: JitState.Failed } failed
            ? $"{JitTexts.FailureReason(failed.Failure)} {JitTexts.FailureAdvice}"
            : null;
        ForeignDebuggerText = status is { State: JitState.NotDebugged, ForeignDebugger: true }
            ? "A debugger other than StikDebug is attached, such as Xcode's. Paneport sends it nothing. Detach it, then tap Enable JIT."
            : null;
        OpenFailedText = _flow.OpenFailed
            ? "iOS did not open StikDebug. Check that StikDebug is installed, then tap Enable JIT again."
            : null;
        DetailRows = DetailRowsOf(status);
        Timeline = [.. _flow.Timeline.Select(entry =>
            $"{entry.Time.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} UTC  {JitTexts.Name(entry.State)}")];
        EnableCommand.NotifyCanExecuteChanged();
    }

    private List<DiagnosticsRow> DetailRowsOf(JitStatus? status)
    {
        List<DiagnosticsRow> rows =
        [
            new("iOS version", _device.SystemVersion),
            new("iOS build", _device.SystemBuild),
            new("Model identifier", _device.ModelIdentifier),
        ];
        if (status is not { } read)
        {
            rows.Add(new("JIT state", "Cannot be read"));
            return rows;
        }

        rows.AddRange(
        [
            new("Debugged since launch", YesNo(read.DebuggedSinceLaunch)),
            new("Debugger attached now", YesNo(read.AttachedNow)),
            new("Pool asked", string.Create(CultureInfo.InvariantCulture, $"{read.RequestedMiB} MiB")),
            new("Pool granted", string.Create(CultureInfo.InvariantCulture, $"{read.PoolMiB} MiB")),
            new("Regions", string.Create(CultureInfo.InvariantCulture, $"{read.RegionsMapped} of {read.RegionsPlanned} mapped")),
            new("Authorization time", read.AuthorizationMilliseconds == 0 ? "Not yet" : Milliseconds(read.AuthorizationMilliseconds)),
            new("Time in the current state", Milliseconds(read.InStateMilliseconds)),
            new("Time in debugger_attached", Milliseconds(read.DebuggerAttachedMilliseconds)),
            new("Time in requesting", Milliseconds(read.RequestingMilliseconds)),
            new("Time in waiting_detach", Milliseconds(read.WaitingDetachMilliseconds)),
            new("Time in verifying", Milliseconds(read.VerifyingMilliseconds)),
        ]);
        return rows;
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Foundation;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The page "Exception probes" (managed-exception-record.md section 10): one button for each way an
// exception can go unhandled, for the device check of the managed exception record. The view binds
// the commands directly. They never run through DeveloperToolViewModel.RunAsync, whose catch-all
// would keep the app alive and show the exception's message, which is the opposite of what a probe
// is for. Each probe's exception is an ExceptionProbeException, and nothing here catches it. The page
// lives on the UI thread.
internal sealed partial class ExceptionProbesViewModel : PageViewModel
{
    private const string LogSource = "ExceptionProbes";

    // How long the unobserved task may take to fault before the collection goes on without it.
    private static readonly TimeSpan s_faultLimit = TimeSpan.FromSeconds(2);

    public ExceptionProbesViewModel(ILog log)
        : base(log)
    {
        Status = "No probe has run yet.";
    }

    public override string Header => "Exception probes";

    public static string Description =>
        "Each button but the last throws an exception that nothing catches, which ends the app. "
            + "Start the app again and open Diagnostics: its crash record section shows the exception's "
            + "type and the names of its frames, with the entry point that saw it, beside the host's "
            + "record of the abort. Each exception's message holds a made-up path and a made-up token, "
            + "and neither may show anywhere. \"Throw on the next rotation\" only arms the probe; turn "
            + "the phone afterwards. The last button faults a task that nothing awaits and does not end "
            + "the app: look for the log line that names the exception's type.";

    // The control that the layout probes arm. The view puts it into the page's tree.
    public ExceptionProbeControl LayoutProbe { get; } = new();

    [ObservableProperty]
    public partial string Status { get; private set; }

    // Expected entry point: dispatcher.
    [RelayCommand]
    private void ThrowInPostedJob()
    {
        Announce("Throw in a posted job");
        Dispatcher.UIThread.Post(() => throw new ExceptionProbeException("posted job"));
    }

    // Expected entry point: dispatcher. The layout pass is queued, and the dispatcher's render job runs it.
    [RelayCommand]
    private void ThrowInLayoutPass()
    {
        Announce("Throw in a layout pass");
        LayoutProbe.ArmForNextLayoutPass();
    }

    // Expected entry point: dispatcher, then the native boundary, recorded once. The command throws
    // from the tap's own input call.
    [RelayCommand]
    private void ThrowInThisTap()
    {
        Announce("Throw in this tap");
        throw new ExceptionProbeException("tap");
    }

    // Expected entry point: native-boundary. The timer's block is a callback from UIKit.
    [RelayCommand]
    private void ThrowInUiKitCallback()
    {
        Announce("Throw in a UIKit callback");
        NSTimer.CreateScheduledTimer(0.1, false, _ => throw new ExceptionProbeException("UIKit callback"));
    }

    // Expected entry point: native-boundary. The platform's layout pass after a resize runs outside
    // any dispatcher operation, so only the native boundary sees what it throws.
    [RelayCommand]
    private void ThrowOnNextRotation()
    {
        Announce("Throw on the next rotation. Turn the phone now");
        LayoutProbe.ArmForNextResize();
    }

    // Expected entry point: thread, on another thread than the main one.
    [RelayCommand]
    private void ThrowOnManagedThread()
    {
        Announce("Throw on a managed thread");
        new Thread(() => throw new ExceptionProbeException("managed thread")) { IsBackground = true, Name = "ExceptionProbe" }.Start();
    }

    // No record and no end: a faulted task is not an unhandled exception. The collection lets the task's
    // finalizer report it, and the log line names the exception's type.
    [RelayCommand]
    private void FaultATaskNothingAwaits()
    {
        Announce("Fault a task that nothing awaits");
        FaultAndForgetATask();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Status = "Done. The app goes on. The log has a line that starts with \"A task faulted\" and names "
            + "the exception's type, and Diagnostics shows no new record.";
    }

    // Starts the task and waits until it has faulted without looking at its exception, which would
    // observe it. The reference ends with this call, so that the collection can take the task.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FaultAndForgetATask()
    {
        Action fault = () => throw new ExceptionProbeException("unobserved task");
        var task = Task.Run(fault);
        SpinWait.SpinUntil(() => task.IsFaulted, s_faultLimit);
    }

    // Says which probe runs, in the log and on the page, before it throws: nothing is shown after.
    private void Announce(string probe)
    {
        Log.Write(LogLevel.Information, LogSource, $"Probe: {probe}.");
        Status = $"{probe}.";
    }
}

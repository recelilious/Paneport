// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.IOS;

// What the composition root made at launch, once per process: the frame of the pages over the device's
// services with the start of the run, or the message that the root view controller shows instead
// of the pages when the native host did not start. The start belongs here rather than to a view
// controller, because iOS may connect the scene again in the same process with a new controller,
// which must not start a second memory timer. The lifecycle carries the scene's returns to the
// foreground to the services that follow them.
internal sealed class AppComposition
{
    private AppComposition(
        FrameViewModel? frame,
        AppStart? start,
        Task<PrefixInstallResult>? prefixInstall,
        string? failureMessage,
        ILog log,
        AppLifecycle lifecycle)
    {
        Frame = frame;
        Start = start;
        PrefixInstall = prefixInstall;
        FailureMessage = failureMessage;
        Log = log;
        Lifecycle = lifecycle;
    }

    // The pages; null when the app did not start.
    public FrameViewModel? Frame { get; }

    // The start of the run, which keeps the memory timeline's timer; null when the app did not start.
    public AppStart? Start { get; }

    // The run of the prefix installer, which started at launch on a worker thread and reports a failure
    // as a result rather than throwing; null when the app did not start. The session start awaits it
    // before it uses a prefix (runtime-ios.md section 7).
    public Task<PrefixInstallResult>? PrefixInstall { get; }

    public string? FailureMessage { get; }

    public ILog Log { get; }

    public AppLifecycle Lifecycle { get; }

    // The root view controller that shows the app now, set by the controller in ViewDidLoad, so that
    // a page reaches the screen lazily (game-view-and-overlay.md section 8).
    public RootViewController? Screen { get; set; }

    // The pictures of the native pages have a frame without a start of the run.
    public static AppComposition Running(
        FrameViewModel frame,
        AppStart? start,
        Task<PrefixInstallResult>? prefixInstall,
        ILog log,
        AppLifecycle lifecycle) =>
        new(frame, start, prefixInstall, null, log, lifecycle);

    public static AppComposition Failed(string message, ILog log) => new(null, null, null, message, log, new AppLifecycle());
}

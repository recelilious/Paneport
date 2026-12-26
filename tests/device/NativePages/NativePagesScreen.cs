// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The developer menu's way to the native pages: full screen over the running app, over its own services. A game
// shows in the app's own view, so the pages go away when one starts.
internal static class NativePagesScreen
{
    // Closes the open pages without the animation; null while none are open.
    public static Action? Close { get; private set; }

    public static void Open(AppServices services)
    {
        var window = UIApplication.SharedApplication.ConnectedScenes
            .OfType<UIWindowScene>()
            .Select(scene => scene.KeyWindow)
            .FirstOrDefault(found => found is not null);
        var root = window?.RootViewController ?? throw new InvalidOperationException("No window shows.");
        var model = new FrameViewModel(services, new MainQueueDispatcher(), TimeProvider.System);
        var launches = services.Games?.Controller;

        // Each tab's first page gets the way back, which the app's own frame has no need of. It closes this very frame,
        // so the variable stands before the frame is made.
        FrameController? frame = null;
        frame = new FrameController(model, services.Log, page =>
            page.NavigationItem.LeftBarButtonItem = new UIBarButtonItem(
                UIAction.Create("Close", null, null, _ => close(animated: true))))
        {
            // FullScreen would take the app's view out of the window, and with it the screen's rate and
            // size and the window scene that the request for landscape goes to.
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen,

            // Without this the app's view, which hides the status bar, would go on deciding it.
            ModalPresentationCapturesStatusBarAppearance = true,
        };
        Presenting.Topmost(root).PresentViewController(frame, true, null);
        if (launches is not null)
        {
            launches.Started += onStarted;
        }

        Close = () => close(animated: false);

        void onStarted(object? sender, GameSessionConfig config) => close(animated: false);
        void close(bool animated)
        {
            Close = null;
            if (launches is not null)
            {
                launches.Started -= onStarted;
            }

            // Closing takes no page off its tab's stack, and a page that Avalonia draws gives its view back only when
            // it leaves one.
            root.DismissViewController(animated, () =>
            {
                foreach (var tab in frame?.Tabs ?? [])
                {
                    (tab.ViewController as UINavigationController)?.SetViewControllers([], false);
                }
            });
        }
    }
}

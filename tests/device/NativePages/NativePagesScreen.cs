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
    public static void Open(AppServices services)
    {
        var window = UIApplication.SharedApplication.ConnectedScenes
            .OfType<UIWindowScene>()
            .Select(scene => scene.KeyWindow)
            .FirstOrDefault(found => found is not null);
        var root = window?.RootViewController ?? throw new InvalidOperationException("No window shows.");
        var model = new FrameViewModel(services, new MainQueueDispatcher(), TimeProvider.System);

        // Each tab's first page gets the way back, which the app's own frame has no need of.
        var frame = new FrameController(model, services.Log, page =>
            page.NavigationItem.LeftBarButtonItem = new UIBarButtonItem(
                UIAction.Create("Close", null, null, _ => root.DismissViewController(true, null))))
        {
            ModalPresentationStyle = UIModalPresentationStyle.FullScreen,
        };
        Presenting.Topmost(root).PresentViewController(frame, true, null);
        if (services.Games?.Controller is { } controller)
        {
            controller.Started += onStarted;
            void onStarted(object? sender, GameSessionConfig config)
            {
                controller.Started -= onStarted;
                root.DismissViewController(false, null);
            }
        }
    }
}

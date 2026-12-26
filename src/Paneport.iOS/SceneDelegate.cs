// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using UIKit;

namespace Paneport.IOS;

// The delegate of the app's window scene, which Info.plist names by its Objective-C name. UIKit
// creates it, and it gives the scene a window that shows the root view controller over the app
// that AppDelegate composed. Avalonia's own scene delegate is never used (ios-app-head.md
// section 2).
[Register("PaneportSceneDelegate")]
internal sealed partial class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    [Export("window")]
    public UIWindow? Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene || AppDelegate.Composition is not { } composition)
        {
            return;
        }

        UIViewController? instead = null;
        ShowInstead(ref instead);
        Window = new UIWindow(windowScene)
        {
            RootViewController = instead ?? new RootViewController(composition),
        };
        Window.MakeKeyAndVisible();
    }

    // UIKit calls it when the scene returns from the background, and also once when the scene
    // connects (Apple's scene life cycle). The JIT flow listens from launch, and that first call
    // only has the host read the debugger flags, which is harmless. SteamAppLifecycle counts the
    // first call as no return from the background. Another stage that subscribes at launch must
    // expect it too.
    [Export("sceneWillEnterForeground:")]
    public void WillEnterForeground(UIScene scene) => AppDelegate.Composition?.Lifecycle.NotifyEnteredForeground();

    // UIKit calls it when the scene goes to the background. The Steam library counts only the
    // foreground as a time for background time and for downloads that the user did not start.
    [Export("sceneDidEnterBackground:")]
    public void DidEnterBackground(UIScene scene) => AppDelegate.Composition?.Lifecycle.NotifyEnteredBackground();

    // The scene loses focus: the input layer lets go of every key, button and stick that is held
    // (docs/design/input.md section 7).
    [Export("sceneWillResignActive:")]
    public void WillResignActive(UIScene scene) => AppDelegate.Composition?.Lifecycle.NotifyDeactivated();

    // The scene is active again, also once at launch; the root view controller asks for the pointer
    // lock again, which iOS grants only to a scene that is active.
    [Export("sceneDidBecomeActive:")]
    public void DidBecomeActive(UIScene scene) => AppDelegate.Composition?.Lifecycle.NotifyActivated();

    // The device test flavor shows the native pages over invented titles when its launch asks for them. The main
    // app has no such part.
    static partial void ShowInstead(ref UIViewController? controller);
}

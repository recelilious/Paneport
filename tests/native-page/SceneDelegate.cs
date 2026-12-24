// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using UIKit;

namespace Paneport.NativePage;

[Register("PaneportNativePageSceneDelegate")]
internal sealed class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    [Export("window")]
    public UIWindow? Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene)
        {
            return;
        }

        Window = new UIWindow(windowScene) { TintColor = UIColor.Label };
        try
        {
            Window.RootViewController = PageSignal.Page == "menu" ? new GameMenuViewController() : CreateShell();
        }
        catch (Exception exception)
        {
            PageSignal.Failed(exception);
            Window.RootViewController = new UIViewController();
        }

        Window.MakeKeyAndVisible();
    }

    private static UITabBarController CreateShell()
    {
        var shelf = LargeNavigation(new ShelfViewController(PageSignal.Page == "scrolled"));
        var search = new UIViewController();
        search.View!.BackgroundColor = UIColor.SystemGroupedBackground;
        search.NavigationItem.SearchController = new UISearchController((UIViewController?)null);
        var searchNavigation = LargeNavigation(search);

        var tabs = new UITabBarController
        {
            Tabs = new UITab[]
            {
                Tab("shelf", "square.grid.2x2", shelf),
                Tab("downloads", "arrow.down.circle", EmptyPage("tab.downloads")),
                Tab("files", "folder", EmptyPage("tab.files")),
                Tab("settings", "gearshape", EmptyPage("tab.settings")),
                new UISearchTab(_ => searchNavigation),
            },
        };
        tabs.BottomAccessory = new UITabAccessory(new DownloadStrip(SampleProgram.Garden));

        if (PageSignal.Page == "title")
        {
            shelf.PushViewController(new TitlePageViewController(SampleProgram.Fog), false);
        }

        return tabs;
    }

    private static UITab Tab(string name, string symbol, UIViewController controller)
    {
        return new UITab(Texts.Get("tab." + name), UIImage.GetSystemImage(symbol), name, _ => controller);
    }

    private static UINavigationController EmptyPage(string titleKey)
    {
        var page = new UIViewController();
        page.View!.BackgroundColor = UIColor.SystemGroupedBackground;
        page.NavigationItem.Title = Texts.Get(titleKey);
        return LargeNavigation(page);
    }

    private static UINavigationController LargeNavigation(UIViewController root)
    {
        var navigation = new UINavigationController(root);
        navigation.NavigationBar.PrefersLargeTitles = true;
        return navigation;
    }
}

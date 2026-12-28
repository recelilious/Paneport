// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core;
using Paneport.Core.Heat;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of the downloads, the settings and the developer mode show
// (docs/design/native-pages.md sections 13 to 15, 23 and 25).
internal static class SettingsPictures
{
    private const int TapsOnTheVersion = 7;

    public static bool Has(string name) => name is "downloads" or "downloads-end" or "downloads-question"
        or "downloads-empty" or "settings" or "settings-end" or "settings-question" or "defaults"
        or "defaults-end" or "defaults-menu" or "heat" or "heat-custom" or "licenses" or "license"
        or "developer" or "diagnostics";

    public static bool NeedsTheDeveloperMode(string name) =>
        name is "settings-end" or "developer" or "diagnostics" or "title-developer";

    public static async Task OpenAsync(
        string name, AppServices services, FrameViewModel frame, FrameController controller)
    {
        if (name.StartsWith("downloads", StringComparison.Ordinal))
        {
            await frame.SelectAsync(FrameTabKind.Downloads);
            var downloads = (DownloadsPageViewModel)frame.SelectedPages.Top;
            await NativePageShow.UntilAsync(
                () => downloads.Groups.Count > 0 || downloads.Empty is not null, "The downloads");
            if (name == "downloads-end")
            {
                await ScrollToTheEndAsync(controller);
            }
            else if (name == "downloads-question")
            {
                await ListAsync(controller);
                downloads.Groups[0].Rows[0].Menu[^1].Command.Run();
            }

            return;
        }

        await frame.SelectAsync(FrameTabKind.Settings);
        var settings = (SettingsPageViewModel)frame.SelectedPages.Top;
        await NativePageShow.UntilAsync(() => !settings.IsLoading && settings.Groups.Count > 0, "The settings");
        var about = settings.Groups.First(group => group.Key == "about").Rows.Cast<PlainRowViewModel>().ToList();
        switch (name)
        {
            case "settings-end":
                await ScrollToTheEndAsync(controller);
                break;
            case "defaults" or "defaults-end" or "defaults-menu":
                await OpenTheDefaultsAsync(frame, controller, settings);
                if (name == "defaults-end")
                {
                    await ScrollToTheEndAsync(controller);
                }
                else if (name == "defaults-menu")
                {
                    await TitlePictures.OpenAMenuAsync(await ListAsync(controller));
                }

                break;
            case "heat" or "heat-custom":
                var defaults = await OpenTheDefaultsAsync(frame, controller, settings);
                var heat = await OpenAndSeeAsync(
                    frame, controller, defaults.Groups[0].Rows.OfType<PlainRowViewModel>().Single());
                if (name == "heat-custom")
                {
                    var curve = (HeatCurveRowViewModel)heat.Groups[0].Rows[0];
                    curve.Choose(HeatPreset.Custom);
                    curve.Move(new HeatPoints(100, 45));
                    curve.EndMove();
                }

                break;
            case "settings-question":
                await ScrollToTheEndAsync(controller);
                for (var tap = 0; tap < TapsOnTheVersion; tap++)
                {
                    about[0].Command!.Run();
                }

                break;
            case "licenses":
                await OpenAsync(frame, about.First(row => row.Kind == RowKind.Page));
                break;
            case "license":
                var licenses = await OpenAsync(frame, about.First(row => row.Kind == RowKind.Page));
                await OpenAsync(frame, (PlainRowViewModel)((RowsPageViewModel)licenses).Groups[0].Rows[0]);
                break;
            case "developer":
                await OpenAsync(frame, (PlainRowViewModel)settings.Groups[^1].Rows[0]);
                break;
            case "diagnostics":
                var page = new DiagnosticsViewModel(services.Host, services.Diagnostics, services.Log);
                await frame.SelectedPages.PushAsync(page, CancellationToken.None);
                break;
        }
    }

    public static async Task ScrollToTheEndAsync(FrameController controller)
    {
        var list = await ListAsync(controller);
        var section = list.NumberOfSections() - 1;
        list.ScrollToItem(
            NSIndexPath.FromRowSection(list.NumberOfItemsInSection(section) - 1, section),
            UICollectionViewScrollPosition.Bottom,
            false);
    }

    // The list of the page over the shelf, or on another tab. UIKit's pages follow the view model a turn of the main
    // loop later, so the shelf may still show when this is asked for.
    public static async Task<UICollectionView> ListAsync(FrameController controller)
    {
        UICollectionView? list = null;
        await NativePageShow.UntilAsync(
            () => (list = ListIn(controller.SelectedTab?.ViewController))?.NumberOfSections() > 0, "The list");
        await Task.Delay(700);
        list!.LayoutIfNeeded();
        return list;
    }

    private static Task<RowsPageViewModel> OpenTheDefaultsAsync(
        FrameViewModel frame, FrameController controller, SettingsPageViewModel settings) =>
        OpenAndSeeAsync(
            frame, controller, (PlainRowViewModel)settings.Groups.First(group => group.Key == "programs").Rows[0]);

    // The list below stays for a moment after a page was asked for, so this waits for UIKit's page.
    private static async Task<RowsPageViewModel> OpenAndSeeAsync(
        FrameViewModel frame, FrameController controller, PlainRowViewModel row)
    {
        var page = await OpenAsync(frame, row);
        await NativePageShow.UntilAsync(
            () => controller.SelectedTab?.ViewController is UINavigationController navigation
                && navigation.TopViewController?.NavigationItem.Title == page.Header,
            $"UIKit's page of {row.Name}");
        return (RowsPageViewModel)page;
    }

    private static async Task<PageViewModel> OpenAsync(FrameViewModel frame, PlainRowViewModel row)
    {
        var count = frame.SelectedPages.Pages.Count;
        row.Command!.Run();
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Pages.Count > count && !frame.SelectedPages.Top.IsLoading,
            $"The page of {row.Name}");
        return frame.SelectedPages.Top;
    }

    private static UICollectionView? ListIn(UIViewController? tab) =>
        (tab as UINavigationController)?.TopViewController
            is not ShelfController and { ViewIfLoaded: { Window: not null } view }
            ? ListIn(view)
            : null;

    private static UICollectionView? ListIn(UIView view) =>
        view as UICollectionView ?? view.Subviews.Select(ListIn).FirstOrDefault(found => found is not null);
}

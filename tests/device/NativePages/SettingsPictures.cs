// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of the downloads, the settings and the developer mode show
// (docs/design/native-pages.md sections 13 to 15).
internal static class SettingsPictures
{
    private const int TapsOnTheVersion = 7;

    public static bool Has(string name) => name is "downloads" or "downloads-end" or "downloads-question"
        or "downloads-empty" or "settings" or "settings-end" or "settings-question" or "settings-menu" or "licenses"
        or "license" or "developer" or "diagnostics";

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
            case "settings-menu":
                await TitlePictures.OpenAMenuAsync(await ListAsync(controller));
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

    private static async Task ScrollToTheEndAsync(FrameController controller)
    {
        var list = await ListAsync(controller);
        var section = list.NumberOfSections() - 1;
        list.ScrollToItem(
            NSIndexPath.FromRowSection(list.NumberOfItemsInSection(section) - 1, section),
            UICollectionViewScrollPosition.Bottom,
            false);
    }

    // The list of rows on the screen. UIKit's tab follows the view model a turn of the main loop later, so the shelf may
    // still show when this is asked for.
    private static async Task<RowsList> ListAsync(FrameController controller)
    {
        RowsList? list = null;
        await NativePageShow.UntilAsync(
            () => (list = ListIn(controller.SelectedTab?.ViewController)) is { } found && found.NumberOfSections() > 0,
            "The list");
        await Task.Delay(700);
        list!.LayoutIfNeeded();
        return list;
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

    private static RowsList? ListIn(UIViewController? tab) =>
        (tab as UINavigationController)?.TopViewController?.ViewIfLoaded is { Window: not null } view
            ? ListIn(view)
            : null;

    private static RowsList? ListIn(UIView view) =>
        view as RowsList ?? view.Subviews.Select(ListIn).FirstOrDefault(found => found is not null);
}

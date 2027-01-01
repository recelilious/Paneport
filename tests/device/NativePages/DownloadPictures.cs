// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures show of downloads while Steam is not there for them (docs/design/native-pages.md section 11):
// what a tap leads to, which is the sign-in with what comes after it, or a row and a page that wait for the connection;
// and downloads that wait in the queue, also for Wi-Fi, on each page that shows them.
internal static class DownloadPictures
{
    public const string SignIn = "sign-in-download";

    private const string Shelf = "shelf-connecting";
    private const string Title = "title-connecting";

    // Each goes on with what the downloads lack.
    private const string WaitingOnTheShelf = "waiting-shelf-";
    private const string WaitingInTheList = "waiting-downloads-";
    private const string WaitingOnThePage = "waiting-title-";

    public static bool Has(string name) => name == SignIn || Waits(name) || LackOf(name) != DownloadWait.None;

    // A sign-in is kept, and the try to connect never ends.
    public static bool Waits(string name) => name is Shelf or Title;

    // What the downloads in the queue lack.
    public static DownloadWait LackOf(string name)
    {
        string[] pages = [WaitingOnTheShelf, WaitingInTheList, WaitingOnThePage];
        var page = pages.FirstOrDefault(page => name.StartsWith(page, StringComparison.Ordinal));
        return name[(page?.Length ?? 0)..] switch
        {
            _ when page is null => DownloadWait.None,
            "sign-in" => DownloadWait.SignIn,
            "connecting" => DownloadWait.Connection,
            "out-of-reach" => DownloadWait.NewTry,
            "wifi" => DownloadWait.Wifi,
            _ => DownloadWait.None,
        };
    }

    public static Task OpenAsync(string name, FrameViewModel frame, FrameController controller) => name switch
    {
        SignIn => SignInAsync(frame),
        Title => WaitOnThePageAsync(frame),
        Shelf => WaitOnTheShelfAsync(frame, controller),
        _ when name.StartsWith(WaitingOnThePage, StringComparison.Ordinal) =>
            TitlePictures.OpenAsync(frame, SampleTitles.Downloading),
        _ when name.StartsWith(WaitingInTheList, StringComparison.Ordinal) => ShowTheDownloadsAsync(frame),
        _ => ScrollToTheDownloadsAsync(controller),
    };

    private static async Task<DownloadsPageViewModel> ShowTheDownloadsAsync(FrameViewModel frame)
    {
        await frame.SelectAsync(FrameTabKind.Downloads);
        var downloads = (DownloadsPageViewModel)frame.SelectedPages.Top;
        await NativePageShow.UntilAsync(() => downloads.Groups.Count > 0, "The downloads");
        return downloads;
    }

    // The titles that are not on the phone begin with those that download.
    private static Task ScrollToTheDownloadsAsync(FrameController controller)
    {
        NativePageShow.ListIn(controller.View!)!.ScrollToItem(
            NSIndexPath.FromRowSection(2, 1), UICollectionViewScrollPosition.CenteredVertically, false);
        return Task.CompletedTask;
    }

    private static async Task SignInAsync(FrameViewModel frame)
    {
        var downloads = await ShowTheDownloadsAsync(frame);
        downloads.Groups.First(group => group.Kind == DownloadGroupKind.Stopped).Rows[0].RunCommand.Run();
        await NativePageShow.UntilAsync(() => frame.SelectedPages.Top is SignInViewModel, "The sign-in");
    }

    private static async Task WaitOnThePageAsync(FrameViewModel frame)
    {
        var page = await TitlePictures.OpenAsync(frame, SampleTitles.NotDownloaded);
        page.ActCommand.Run();
        await NativePageShow.UntilAsync(() => page.IsBusy, "The page that waits");
    }

    private static async Task WaitOnTheShelfAsync(FrameViewModel frame, FrameController controller)
    {
        var (group, place) = (frame.Shelf.Groups.Count - 1, 0);
        var rows = frame.Shelf.Groups[group].Rows;
        while (rows[place].Name != SampleTitles.NotDownloaded)
        {
            place++;
        }

        rows[place].RunCommand.Run();
        await NativePageShow.UntilAsync(() => rows[place].Action == ShelfAction.None, "The row that waits");
        NativePageShow.ListIn(controller.View!)!.ScrollToItem(
            NSIndexPath.FromRowSection(place, group), UICollectionViewScrollPosition.CenteredVertically, false);
    }
}

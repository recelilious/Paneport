// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what a tap on a download leads to while Steam is not there for it (docs/design/native-pages.md section 11):
// the sign-in, which says what comes after it, and a row and a page that wait for the connection.
internal static class DownloadPictures
{
    public const string SignIn = "sign-in-download";

    private const string Shelf = "shelf-connecting";
    private const string Title = "title-connecting";

    public static bool Has(string name) => name == SignIn || Waits(name);

    // A sign-in is kept, and the try to connect never ends.
    public static bool Waits(string name) => name is Shelf or Title;

    public static Task OpenAsync(string name, FrameViewModel frame, FrameController controller) => name switch
    {
        SignIn => SignInAsync(frame),
        Title => WaitOnThePageAsync(frame),
        _ => WaitOnTheShelfAsync(frame, controller),
    };

    private static async Task SignInAsync(FrameViewModel frame)
    {
        await frame.SelectAsync(FrameTabKind.Downloads);
        var downloads = (DownloadsPageViewModel)frame.SelectedPages.Top;
        await NativePageShow.UntilAsync(() => downloads.Groups.Count > 0, "The downloads");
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

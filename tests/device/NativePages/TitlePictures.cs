// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of a title's page and of the sheet that adds a program show, over the shelf
// (docs/design/native-pages.md sections 11 and 12).
internal static class TitlePictures
{
    // The walk over the page of a game that may be tried without Steam.
    public const string WithoutSteamWalk = "without-steam-walk";

    // The same page once the player has chosen to try it.
    public const string WithoutSteamOn = "title-without-steam-on";

    // The same page while the account's list is not there: nobody is signed in, or Steam is out of reach.
    public const string SignedOut = "title-signed-out";
    public const string OutOfReach = "title-out-of-reach";

    public static bool Has(string name) => AsksAboutOwnFiles(name) || ShowsAStartWithoutSteam(name)
        || name is "title" or "title-menu" or "title-question" or "title-export" or "title-get" or "title-busy"
        or "title-added" or "title-check" or "title-developer" or "title-advanced" or "title-presets" or "add"
        or "add-program";

    // The pages of the titles that SampleSteamGames invents.
    public static bool ShowsAStartWithoutSteam(string name) => HasNoList(name)
        || name is WithoutSteamWalk or WithoutSteamOn
        or "title-without-steam" or "title-without-steam-question" or "title-protected" or "title-older-download"
        or "title-older-download-menu";

    public static bool HasNoList(string name) => name is SignedOut or OutOfReach;

    // The question about a title that has Windows files of its own.
    public static bool AsksAboutOwnFiles(string name) => name == "title-question-own";

    public static Task OpenAsync(string name, FrameViewModel frame, FrameController controller) => name switch
    {
        "add" => OpenTheSheetAsync(frame),
        "add-program" => ChooseTheFolderAsync(frame),
        "title-get" => OpenAsync(frame, SampleTitles.NotDownloaded),
        "title-busy" => OpenAsync(frame, SampleTitles.Downloading),
        "title-added" => OpenAsync(frame, SampleTitles.AddedName),
        "title-check" => OpenAsync(frame, GameCheckTexts.Name),
        "title-developer" => OpenAtTheEndAsync(frame, controller),
        "title-advanced" => OpenTheAdvancedAsync(frame),
        "title-presets" => OpenAtThePresetsAsync(frame, controller),
        "title-question" or "title-question-own" => AskAsync(frame),
        "title-export" => ExportFromTheQuestionAsync(frame, controller),
        "title-menu" => OpenTheMenuAsync(frame, controller),
        "title-without-steam" => OpenTheTriableAsync(frame),
        SignedOut or OutOfReach => OpenAsync(frame, SampleTitles.Triable),
        WithoutSteamOn => OpenAtTheSwitchAsync(frame, controller),
        "title-without-steam-question" => AskToTryAsync(frame),
        "title-protected" => OpenAsync(frame, SampleTitles.Protected),
        "title-older-download" => OpenAsync(frame, SampleTitles.OlderDownload),
        "title-older-download-menu" => OpenTheProgramsAsync(frame, controller),
        _ => OpenAsync(frame, SampleTitles.First),
    };

    public static async Task<TitlePageViewModel> OpenAsync(FrameViewModel frame, string name)
    {
        frame.Shelf.Groups.SelectMany(group => group.Rows).First(row => row.Name == name).OpenCommand.Run();
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is TitlePageViewModel { IsLoading: false }, "The title's page");
        return (TitlePageViewModel)frame.SelectedPages.Top;
    }

    public static async Task OpenTheSheetAsync(FrameViewModel frame)
    {
        frame.Shelf.AddItems[^1].Command.Run();
        await NativePageShow.UntilAsync(() => frame.Shelf.Adding is { IsLoading: false }, "The sheet");
    }

    public static async Task ChooseTheFolderAsync(FrameViewModel frame)
    {
        await OpenTheSheetAsync(frame);
        var adding = frame.Shelf.Adding!;
        adding.ChooseCommand.Execute(adding.Folders.First(folder => folder.Name == SampleTitles.WaitingFolder));
        await NativePageShow.UntilAsync(() => adding is { HasCandidate: true, IsBusy: false }, "The folder");
    }

    private static async Task OpenTheAdvancedAsync(FrameViewModel frame)
    {
        var page = await OpenAsync(frame, SampleTitles.First);
        page.Settings!.Advanced.Command!.Run();
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is TitleAdvancedViewModel { IsLoading: false }, "The advanced settings");
    }

    private static async Task OpenAtTheEndAsync(FrameViewModel frame, FrameController controller)
    {
        await OpenAsync(frame, SampleTitles.First);
        await SettingsPictures.ScrollToTheEndAsync(controller);
    }

    // The page of the game that may be tried, at its top: Start and the line under it.
    private static async Task OpenTheTriableAsync(FrameViewModel frame)
    {
        var page = await OpenAsync(frame, SampleTitles.Triable);
        await NativePageShow.UntilAsync(() => page.OffersSwitch && page.CanAct, "The switch");
    }

    // The same page at its end: the switch's note stands under the switch, in the section's footer. What lies
    // below the screen has an estimated height until the list lays it out, so the end moves on while the list goes
    // there.
    private static async Task OpenAtTheSwitchAsync(FrameViewModel frame, FrameController controller)
    {
        await OpenTheTriableAsync(frame);
        var list = await SettingsPictures.ListAsync(controller);
        for (var round = 0; round < 10; round++)
        {
            var top = -list.AdjustedContentInset.Top;
            var end = list.ContentSize.Height + list.AdjustedContentInset.Bottom - list.Bounds.Height;
            var place = end > top ? end : top;
            if (Math.Abs(list.ContentOffset.Y - place) < 1)
            {
                return;
            }

            list.SetContentOffset(new CGPoint(list.ContentOffset.X, place), false);
            list.LayoutIfNeeded();
        }
    }

    // A tap on Start asks before anything starts.
    private static async Task AskToTryAsync(FrameViewModel frame)
    {
        var page = await OpenAsync(frame, SampleTitles.Triable);
        await NativePageShow.UntilAsync(() => page.CanAct, "The button");
        await Task.Delay(700);
        page.ActCommand.Run();
    }

    // The page scrolled so that the card of the presets is in the middle. Its section follows the head and the
    // settings.
    private static async Task OpenAtThePresetsAsync(FrameViewModel frame, FrameController controller)
    {
        const int Section = 2;
        var page = await OpenAsync(frame, SampleTitles.First);
        await NativePageShow.UntilAsync(() => page.Settings?.Presets?.Preset is not null, "The card of the presets");
        var list = await SettingsPictures.ListAsync(controller);
        list.ScrollToItem(
            NSIndexPath.FromRowSection(0, Section), UICollectionViewScrollPosition.CenteredVertically, false);
    }

    // The last entry of the menu removes the title.
    private static async Task AskAsync(FrameViewModel frame)
    {
        var page = await OpenAsync(frame, SampleTitles.First);
        await Task.Delay(700);
        page.Menu[^1][^1].Command.Run();
    }

    // The question's button above the others, once the question has come, and then the page with the result.
    private static async Task ExportFromTheQuestionAsync(FrameViewModel frame, FrameController controller)
    {
        await AskAsync(frame);
        await NativePageShow.UntilAsync(
            () => Presenting.Topmost(controller) is UIAlertController { ViewIfLoaded.Window: not null } alert
                && alert.GetTransitionCoordinator() is null,
            "The question");
        var page = (TitlePageViewModel)frame.SelectedPages.Top;
        page.Question!.First!.Run();
        await NativePageShow.UntilAsync(
            () => Presenting.Topmost(controller) is not UIAlertController
                && page.Line.Contains(SaveTexts.OpenFiles, StringComparison.Ordinal),
            "The result of the export");
    }

    // The menu of the first setting, as a tap on its value opens it.
    private static async Task OpenTheMenuAsync(FrameViewModel frame, FrameController controller)
    {
        await OpenAsync(frame, SampleTitles.First);
        await OpenAMenuAsync(await SettingsPictures.ListAsync(controller));
    }

    // The menu of the programs, as a tap on the main button opens it. The button is in the first cell.
    private static async Task OpenTheProgramsAsync(FrameViewModel frame, FrameController controller)
    {
        await OpenAsync(frame, SampleTitles.OlderDownload);
        var list = await SettingsPictures.ListAsync(controller);
        await OpenAMenuAsync(list.CellForItem(NSIndexPath.FromRowSection(0, 0))!);
    }

    // The menu of the first button that has one.
    public static async Task OpenAMenuAsync(UIView within)
    {
        UIButton? button = null;
        await NativePageShow.UntilAsync(
            () => (button = MenuButtonsIn(within).FirstOrDefault()) is not null, "A button with a menu");
        await Task.Delay(700);
        button!.PerformPrimaryAction();
    }

    // UIKit leaves an open menu in the window when the page under it goes.
    public static void CloseTheMenu(FrameController controller)
    {
        foreach (var button in MenuButtonsIn(controller.View!))
        {
            button.ContextMenuInteraction?.DismissMenu();
        }
    }

    private static IEnumerable<UIButton> MenuButtonsIn(UIView view) =>
        view is UIButton { ShowsMenuAsPrimaryAction: true, Hidden: false } button && button.Window is not null
            ? [button]
            : view.Subviews.SelectMany(MenuButtonsIn);
}

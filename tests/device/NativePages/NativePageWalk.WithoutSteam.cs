// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The pages of games that may be tried without Steam (docs/design/start-without-steam.md section
// 6): Start asks first, a cancel leaves all as it was, and the switch turns on through the same
// question and off without one. Where nobody knows the program, the button asks for it first, and
// where the player's list is not there, for what brings it. A download does the same where it needs
// Steam (docs/design/native-pages.md section 11).
internal sealed partial class NativePageWalk
{
    public async Task RunWithoutSteamAsync()
    {
        await UntilAsync(ShelfDiffers, "The shelf");

        // Start on the shelf opens the page, which asks.
        TapButton(ShelfAction.Start, SampleTitles.Triable);
        await UntilAsync(
            () => PagesDiffer(2) ?? (TitlePage().Header == SampleTitles.Triable ? null : "another page opened"),
            "The page after a start on the shelf");
        await AnswerAsync(TitlePage(), yes: false);
        await UntilAsync(() => ChoiceDiffers(on: false), "The page of a game that may be tried");
        Start();
        await AnswerAsync(TitlePage(), yes: false);
        await UntilAsync(() => ChoiceDiffers(on: false), "The page after a start that was cancelled");

        foreach (var yes in (bool[])[false, true])
        {
            SwitchTo(true);
            await AnswerAsync(TitlePage(), yes);
            await UntilAsync(() => ChoiceDiffers(on: yes), $"The switch after the answer {(yes ? "yes" : "no")}");
        }

        SwitchTo(false);
        await UntilAsync(
            () => TitlePage().Question is not null ? "it asks" : ChoiceDiffers(on: false), "The switch turned off");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers(), "The shelf after the way back");
        await ChooseAProgramAsync();
        await SignInFromTheGameAsync();
        await SignInForADownloadAsync();
        await WaitForTheConnectionAsync();
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    // Start on the shelf opens the page of the older download, which neither asks nor starts. Its
    // button opens the menu of the programs, and the one that is chosen makes it a game that may be
    // tried.
    private async Task ChooseAProgramAsync()
    {
        TapButton(ShelfAction.Start, SampleTitles.OlderDownload);
        await UntilAsync(
            () => PagesDiffer(2)
                ?? (TitlePage().Header != SampleTitles.OlderDownload ? "another page opened"
                    : TitlePage().Question is not null ? "it asks"
                    : TitlePage() is not { Action: TitleAction.ChooseProgram, CanAct: true } ? "it asks for no program"
                    : TitlePage().Line != TitlePageTexts.ProgramNotKnown ? $"the line is {TitlePage().Line}"
                    : !TitlePage().OffersPrograms ? "the page has no row of programs"
                    : TitlePage().OffersSwitch ? "the page has a switch"
                    : MainMenuDiffers() ?? TitleDiffers()),
            "The page of a game whose program is not known");
        TitlePage().ActionMenu[0][0].Command.Run();
        await UntilAsync(
            () => ChoiceDiffers(on: false)
                ?? (TitlePage().Line != LaunchTexts.MaybeProtectedCanBeTried ? $"the line is {TitlePage().Line}"
                    : TitlePage().Program.Value != TitlePage().Program.Menu[0][0].Text ? "the row names no program"
                    : MainMenuDiffers()),
            "The page after a program was chosen");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers(), "The shelf after the choice");
    }

    // Nobody is signed in: the button opens the sign-in, whose end leads back to the same page. That reads the list
    // and then offers Start. Later the network is gone, and the button only tries again.
    private async Task SignInFromTheGameAsync()
    {
        var list = steam.State;
        Session.Say(SampleSteamService.SignedOut);
        steam.Publish(SampleTitles.WithoutAList(list));
        await UntilAsync(() => GroupsDiffer(1) ?? ShelfDiffers(), "The shelf of a player who is not signed in");
        TapButton(ShelfAction.Start, SampleTitles.Triable);
        await UntilAsync(
            () => OfferDiffers(TitleAction.SignIn, TitlePageTexts.SignInToTry),
            "The page of a game while nobody is signed in");
        var page = TitlePage();
        Start();
        await SignInAsync(pages: 3, note: string.Empty);
        await UntilAsync(
            () => OfferDiffers(TitleAction.Start, LibraryTexts.ReadingFromSteam, canAct: false)
                ?? (ReferenceEquals(TitlePage(), page) ? null : "it is another page"),
            "The page after the sign-in");
        steam.Publish(list);
        await UntilAsync(() => ChoiceDiffers(on: false), "The page once the list is there");

        Session.Say(SampleSteamService.OutOfReach);
        steam.Publish(SampleTitles.WithoutAList(list));
        await UntilAsync(
            () => OfferDiffers(TitleAction.AskSteamAgain, TitlePageTexts.ListOutOfReach),
            "The page of a game while Steam is out of reach");
        Start();
        await UntilAsync(
            () => OfferDiffers(TitleAction.Start, LibraryTexts.ConnectingToSteam, canAct: false),
            "The page while it connects again");
        Session.Say(SampleSteamService.LoggedOn);
        steam.Publish(list);
        await UntilAsync(() => ChoiceDiffers(on: false), "The page once it is connected");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers(), "The shelf after the sign-in");
    }

    // Resume among the downloads opens the sign-in over them, which says what comes next. Its end leads back there,
    // and the library is asked again without another tap.
    private async Task SignInForADownloadAsync()
    {
        Session.Say(SampleSteamService.SignedOut);
        TapTab(FrameTabKind.Downloads);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Downloads, strip: false) ?? DownloadsDiffer(groups: 4),
            "The downloads of a player who is not signed in");
        steam.Requests.Clear();
        var (row, button) = ButtonOf(DownloadGroupKind.Stopped);
        button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        var left = steam.State.Downloads.First(download => download.AppId == row.AppId);
        await SignInAsync(
            pages: 2,
            SignInTexts.ThenDownloads(row.Name, LibraryText.Size(left.TotalBytes!.Value - left.WrittenBytes)));
        await UntilAsync(
            () => PagesDiffer(1) ?? AskedTwiceDiffers($"resume {row.AppId}") ?? DownloadsDiffer(groups: 4),
            "The downloads after the sign-in");
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf after the downloads");
    }

    // Only the network is gone: the row waits while the sign-in that is kept connects, and nobody is asked for
    // another. Then the library is asked once more.
    private async Task WaitForTheConnectionAsync()
    {
        Session.Say(SampleSteamService.OutOfReach);
        steam.Requests.Clear();
        var row = frame.Shelf.Groups[^1].Rows.First(row => row.Name == SampleTitles.NotDownloaded);
        TapButton(ShelfAction.Download, row.Name);
        await UntilAsync(
            () => (row.Action, row.Line) != (ShelfAction.None, LibraryTexts.ConnectingToSteam)
                ? $"the row offers {row.Action} under {row.Line}"
                : PagesDiffer(1) ?? ShelfDiffers(),
            "The shelf while a download waits for the connection");
        Session.Say(SampleSteamService.LoggedOn);
        await UntilAsync(
            () => row.Action != ShelfAction.Download ? "the row still waits"
                : AskedTwiceDiffers($"install {row.Id.SteamAppId}") ?? PagesDiffer(1) ?? ShelfDiffers(),
            "The shelf once it is connected");
        for (var round = 0; round < 4; round++)
        {
            await WaitOnThePageAsync(row);
        }
    }

    // The page of the title waits in the same way. It is tapped while it still comes in: iOS then misses now and then
    // that the line makes the head higher, unless the cell says so itself (CellHeights).
    private async Task WaitOnThePageAsync(ShelfRowViewModel row)
    {
        Session.Say(SampleSteamService.OutOfReach);
        steam.Requests.Clear();
        (await TitlePictures.OpenAsync(frame, row.Name)).ActCommand.Run();
        await UntilAsync(
            () => OfferDiffers(TitleAction.Download, LibraryTexts.ConnectingToSteam, canAct: false),
            "The page of a title that waits for the connection");
        Session.Say(SampleSteamService.LoggedOn);
        await UntilAsync(
            () => AskedTwiceDiffers($"install {row.Id.SteamAppId}")
                ?? (TitlePage().CanAct ? TitleDiffers() : "the page still waits"),
            "The page once it is connected");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers(), "The shelf after the wait");
    }

    // The sign-in comes as the last of so many pages, with this note at its top or none, and a player signs in there.
    private async Task SignInAsync(int pages, string note)
    {
        await UntilAsync(
            () => PagesDiffer(pages)
                ?? (Page() is not SignInController { View: { } view } ? "another page opened"
                    : Navigation().GetTransitionCoordinator() is not null ? "the page still comes"
                    : signIn().Note != note ? $"its note is \"{signIn().Note}\""
                    : note.Length > 0 && !LabelsIn(view).Any(label => label is { Hidden: false } && label.Text == note)
                        ? "the note does not show"
                    : null),
            "The sign-in");
        signIn().UseQrCodeCommand.Run();
        Attempt().End(SignInOutcome.LoggedOn);

        SignInViewModel signIn() => (SignInViewModel)frame.SelectedPages.Top;
    }

    private string? AskedTwiceDiffers(string request) =>
        steam.Requests.SequenceEqual([request, request])
            ? null
            : $"the library was asked for \"{string.Join(", ", steam.Requests)}\"";

    // The page offers this under this line, a tap on the button does it, and nothing asks or has begun.
    private string? OfferDiffers(TitleAction action, string line, bool canAct = true) =>
        PagesDiffer(2) ?? SheetIsLeft()
        ?? (Launches.Phase != GameLaunchPhase.Idle ? $"the launch is at {Launches.Phase}"
            : TitlePage().Action != action ? $"the page offers {TitlePage().Action}"
            : TitlePage().Line != line ? $"the line is {TitlePage().Line}"
            : MainButton()?.Enabled != canAct ? "the button cannot be tapped as it should"
            : TitleDiffers());

    private UIButton? MainButton() =>
        ButtonsIn(Page()!.View!).FirstOrDefault(button => button.AccessibilityLabel == TitlePage().ActionLabel);

    // The main button opens the menu that the view model has for it, or none.
    private string? MainMenuDiffers()
    {
        var page = TitlePage();
        if (MainButton() is not { } button)
        {
            return "the button has another name";
        }

        var sections = button.Menu?.Children.OfType<UIMenu>() ?? [];
        var shown = sections.SelectMany(section => section.Children.OfType<UIAction>())
            .Select(entry => (entry.Title, entry.Subtitle ?? string.Empty));
        var wanted = page.ActionMenu.SelectMany(section => section)
            .Select(entry => (entry.Text, entry.Detail)).ToList();
        return button.ShowsMenuAsPrimaryAction != wanted.Count > 0 ? "a tap on the button does something else"
            : shown.SequenceEqual(wanted) ? null
            : "the menu of the button has other entries";
    }

    // The page offers Start, the switch and the view model agree, and nothing has begun.
    private string? ChoiceDiffers(bool on) =>
        PagesDiffer(2) ?? SheetIsLeft()
        ?? (Launches.Phase != GameLaunchPhase.Idle ? $"the launch is at {Launches.Phase}"
            : TitlePage() is not { Action: TitleAction.Start, CanAct: true } ? "the page offers no start"
            : !TitlePage().OffersSwitch ? "the page has no switch"
            : TitlePage().IsSwitchOn != on ? "the view model says otherwise"
            : Switch().On != on ? "the switch shows otherwise"

            // SwitchTo sends its event also to a switch that the player cannot touch.
            : !Switch().Enabled ? "the switch cannot be touched"
            : Switch().AccessibilityLabel != TitlePage().SwitchText ? "the switch has another label"
            : TitleDiffers());
}

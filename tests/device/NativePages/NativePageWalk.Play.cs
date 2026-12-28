// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Jit;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The line about the last run, the start of a game with the sheet that gets the phone ready, and the page after the
// game (docs/design/native-pages.md sections 20 to 22). SamplePhone does what the helper app and a game would do.
internal sealed partial class NativePageWalk
{
    private SamplePhone Phone => (SamplePhone)services.Host;

    private GameSessionController Launches => services.Games!.Controller;

    public async Task RunPlayAsync()
    {
        await ReadAboutTheLastRunAsync();
        await StartOnTheShelfAsync();
        await LeaveTheSheetAsync();
        await LackTheHelperAsync();
        await WaitForTheHelperAsync();
        await LeaveWhileItWorksAsync();
        await FailAsync();
        await PlayAsync();
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    private async Task ReadAboutTheLastRunAsync()
    {
        await UntilAsync(() => ShelfDiffers() ?? HeadDiffers() ?? LineDiffers(), "The line about the last run");
        await EnlargeAsync(Page()!, "The line about the last run", () => List().LastRunLine());

        // A list that is a little below its top keeps its title in the other view.
        ScrollFromTheTop(2);
        frame.Shelf.Menu[0][(int)ShelfView.Covers].Command.Execute(null);
        await UntilAsync(() => ShelfDiffers() ?? HeadDiffers() ?? LineDiffers(), "The line above the covers");
        frame.Shelf.Menu[0][(int)ShelfView.List].Command.Execute(null);
        await UntilAsync(() => ShelfDiffers() ?? HeadDiffers() ?? LineDiffers(), "The line above the list again");
        var run = frame.Shelf.LastRun!;
        var text = run.Text;
        Tap(List().LastRunLine()!, last: false);
        await UntilAsync(
            () => run.Text == text ? "it says nothing of the report" : LineDiffers(), "The line after the report");

        // The title has begun to leave the bar, and comes back when the line goes.
        ScrollFromTheTop(40);
        Tap(List().LastRunLine()!, last: true);
        await UntilAsync(
            () => frame.Shelf.LastRun is not null || List().LastRunLine() is not null
                ? "the line is still there"
                : ShelfDiffers() ?? HeadDiffers(),
            "The shelf without the line");

        // An animation would have moved the list by now.
        await Task.Delay(600);
        await UntilAsync(HeadDiffers, "The title of the shelf without the line, at rest");
    }

    private void ScrollFromTheTop(int points)
    {
        var list = List();
        list.ContentOffset = new CGPoint(list.ContentOffset.X, points - list.AdjustedContentInset.Top);
    }

    // The button of the row opens the program's page, and the page starts it, which begins with a question.
    private async Task StartOnTheShelfAsync()
    {
        TapButton(ShelfAction.Start, SampleTitles.AddedName);
        await UntilAsync(
            () => PagesDiffer(2) ?? (TitlePage().Header == SampleTitles.AddedName ? null : "another page opened"),
            "The page after a start on the shelf");
        await AnswerAsync(TitlePage(), yes: false);
        await UntilAsync(() => SheetIsLeft() ?? StartDiffers(), "The page of the program to start");
    }

    // The sheet comes after the question about the copy protection, whose alert still goes away then.
    private async Task LeaveTheSheetAsync()
    {
        Start();
        await AnswerAsync(TitlePage(), yes: true);
        await UntilAsync(() => SheetDiffers(PreparationStep.Asks), "The sheet that asks");
        await EnlargeAsync(Cover().TopViewController!, "The sheet that asks", () => Cover().TopViewController!.View!);
        await UntilAsync(() => SheetDiffers(PreparationStep.Asks), "The sheet in its own size");
        Press(PreparationTexts.Later);
        await UntilAsync(() => SheetIsLeft() ?? StartDiffers(), "The page after \"Not now\"");
    }

    private async Task LackTheHelperAsync()
    {
        Phone.HasTheHelper = false;
        Start();
        await UntilAsync(() => SheetDiffers(PreparationStep.Asks), "The sheet once more");
        Press(PreparationTexts.Continue);
        await UntilAsync(() => SheetDiffers(PreparationStep.NotOpened), "The sheet without the helper app");
        var height = Cover().View!.Bounds.Height;
        Press(PreparationTexts.MoreHelp);
        await UntilAsync(
            () => CoverPage<RowsPageController>(frame.Preparation, 2) is not { View: { } view }
                ? "the help does not show"
                : Cover().NavigationBarHidden ? "there is no way back"
                : Cover().View!.Bounds.Height <= height ? "the sheet did not grow"
                : Cover().PreferredContentSize.Width != 430 ? "it would have another width on its side"
                : TextsDiffer(view, ((RowsPageViewModel)frame.Preparation!.Top).Groups.SelectMany(TextsOf)),
            "The help on the sheet");
        Cover().PopViewController(true);
        await UntilAsync(() => SheetDiffers(PreparationStep.NotOpened), "The sheet after the help");
        Phone.HasTheHelper = true;
    }

    // The helper app opens, nothing connects for a while, and then it does.
    private async Task WaitForTheHelperAsync()
    {
        Press(PreparationTexts.TryAgain);
        await UntilAsync(() => SheetDiffers(PreparationStep.Waits), "The sheet that waits");
        Phone.Skip(PlayPictures.WaitForTheHelper);
        services.Diagnostics.Memory.Sample();
        await UntilAsync(() => SheetDiffers(PreparationStep.NotConnected), "The sheet when nothing connects");
        Phone.GoTo(JitState.DebuggerAttached);
        await UntilAsync(() => SheetDiffers(PreparationStep.Works), "The sheet that works");
    }

    // The preparation goes on without its sheet, and no game starts by itself afterwards.
    private async Task LeaveWhileItWorksAsync()
    {
        await SwipeTheSheetAwayAsync();
        await UntilAsync(() => SheetIsLeft() ?? StartDiffers(), "The page after the swipe");
        Phone.GoTo(JitState.Ready);
        await Task.Delay(500);
        await UntilAsync(() => SheetIsLeft() ?? StartDiffers(), "The page when the phone is ready");
    }

    // From the first success on, a start opens the helper app by itself.
    private async Task FailAsync()
    {
        Phone.GoTo(JitState.NotDebugged);
        await services.Settings.UpdateAsync(
            saved => saved with { PreparationWorked = true }, CancellationToken.None);
        var openings = Phone.Openings;
        Start();
        await UntilAsync(
            () => Phone.Openings == openings ? "the helper app did not open" : SheetDiffers(PreparationStep.Waits),
            "The sheet that does not ask");
        Phone.GoTo(JitState.Failed);
        await UntilAsync(() => SheetDiffers(PreparationStep.Failed), "The sheet after a failure");
        Press(PreparationTexts.Later);
        await UntilAsync(() => SheetIsLeft() ?? StartDiffers(), "The page after the failure");
    }

    // The phone is ready before the sheet has come, which must not stay over the game.
    private async Task PlayAsync()
    {
        Phone.GoTo(JitState.NotDebugged);
        Start();
        await UntilAsync(() => frame.Preparation is null ? "there is none" : null, "The sheet before the game");
        Phone.GoTo(JitState.Ready);
        await UntilAsync(
            () => Launches.Phase != GameLaunchPhase.Running ? $"the launch is at {Launches.Phase}" : SheetIsLeft(),
            "The game that starts by itself");
        Phone.Skip(TimeSpan.FromMinutes(42));
        Phone.EndTheGame(0);
        await UntilAsync(
            () => frame.GameEnd?.Text.Contains("42", StringComparison.Ordinal) == false
                ? "it does not say how long the game ran"
                : EndDiffers(),
            "The page after the game");
        var end = controller.PresentedViewController!;
        await EnlargeAsync(end, "The page after the game", () => end.View!);
        ButtonsIn(end.View!).Single().PerformPrimaryAction();
        await UntilAsync(() => Phone.Closings > 0 ? null : "it was not asked for", "The end of the app");
    }

    private void Start() => ButtonsIn(Page()!.View!)
        .First(button => button.AccessibilityLabel == TitlePage().ActionLabel)
        .SendActionForControlEvents(UIControlEvent.TouchUpInside);

    private static void Tap(LastRunView line, bool last)
    {
        var buttons = ButtonsIn(line).ToList();
        buttons[last ? ^1 : 0].SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }

    private string? StartDiffers() =>
        Launches.Phase != GameLaunchPhase.Idle ? $"the launch is at {Launches.Phase}"
        : TitlePage().Action != TitleAction.Start ? $"the page offers {TitlePage().Action}"
        : TitleDiffers();

    // The line stands above the first row, as far to the left as that, and has the height that its card needs.
    private string? LineDiffers()
    {
        var list = List();
        if (frame.Shelf.LastRun is not { } run || list.LastRunLine() is not { } line
            || list.CellForItem(NSIndexPath.FromRowSection(0, 0)) is not { } row)
        {
            return "there is no line";
        }

        var card = line.Subviews[0];
        var place = card.ConvertRectToView(card.Bounds, list);
        return Math.Abs(place.Left - row.Frame.Left) > 1 || place.Bottom > row.Frame.Top
            ? $"the line is at {place}, and the first row at {row.Frame}"
            : Math.Abs(line.Bounds.Height - card.Frame.Bottom - card.Frame.Top) > 1
                ? $"the line is {line.Bounds.Height} high, and its card ends at {card.Frame.Bottom}"
            : TextsDiffer(line, [run.Text, run.Report.Text])
                ?? ButtonsDiffer(line)
                ?? OutOfReach(Page()!.View!, LabelsIn(line));
    }

    // The sheet is as tall as its page, so that nothing on it has to be scrolled, and the page below stays there.
    private string? SheetDiffers(PreparationStep step)
    {
        if (frame.Preparation?.Top is not PreparationViewModel { } model || model.Step != step)
        {
            return $"the view model is at {(frame.Preparation?.Top as PreparationViewModel)?.Step}";
        }

        if (CoverPage<PreparationController>(frame.Preparation, 1) is not { View: { } view })
        {
            return "the sheet does not show";
        }

        string[] buttons =
        [
            .. new[] { model.MainButton, model.SecondButton }.OfType<ShelfMenuItem>().Select(item => item.Text),
            model.Later.Text,
        ];
        var scroll = AllIn<UIScrollView>(view).First();
        var inset = scroll.AdjustedContentInset;
        var room = scroll.Bounds.Height - inset.Top - inset.Bottom;
        return Page() is null ? "the page below is gone from the window"
            : !Cover().NavigationBarHidden ? "the bar shows"
            : Math.Abs(room - scroll.ContentSize.Height) > 1
                ? $"the page is {scroll.ContentSize.Height} high, and the sheet has room for {room}"
            : AllIn<UIActivityIndicatorView>(view).Any() != model.IsWaiting ? "the sign of waiting is wrong"
            : TitlesDiffer(view, buttons)
                ?? TextsDiffer(view, [model.Heading, model.Text])
                ?? ButtonsDiffer(view)
                ?? OutOfReach(view, LabelsIn(view))
                ?? TitlesAreFaint(view);
    }

    // The page stands in the middle of what the screen leaves free, and its texts take the width that there is.
    private string? EndDiffers()
    {
        if (frame.GameEnd is not { } end
            || controller.PresentedViewController is not GameEndController { ViewIfLoaded: { Window: not null } view })
        {
            return "the page does not show";
        }

        if ((TitlesDiffer(view, [end.Close.Text]) ?? TextsDiffer(view, [end.Heading, end.Text])) is { } difference)
        {
            return difference;
        }

        var free = view.SafeAreaLayoutGuide.LayoutFrame;
        var page = AllIn<UIStackView>(view).First();
        var place = page.ConvertRectToView(page.Bounds, view);
        var heading = LabelsIn(view).First(label => label.Text == end.Heading);
        return Math.Abs(place.GetMidY() - free.GetMidY()) > 1
                ? $"the page is at {place}, and the screen leaves {free} free"
            : heading.Bounds.Width < Math.Min(free.Width - 60, 400) ? $"the heading is {heading.Bounds.Width} wide"
            : ButtonsDiffer(view) ?? OutOfReach(view, LabelsIn(view)) ?? TitlesAreFaint(view);
    }
}

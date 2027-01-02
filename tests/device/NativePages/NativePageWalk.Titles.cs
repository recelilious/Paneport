// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk's part on the pages of titles and in the sheet that adds a program (docs/design/native-pages.md
// sections 11 and 12). It compares the texts that show with those of the view models.
internal sealed partial class NativePageWalk
{
    private async Task WorkOnATitleAsync()
    {
        TapRow(0, 0);
        await UntilAsync(ValuesDiffer, "The values on the title's page");
        await UntilAsync(TitleDiffers, "The title's page");
        await UntilAsync(TitleCoverDiffers, "The cover on the title's page");
        var settings = TitlePage().Settings!;
        var limit = settings.Rows[1];
        var before = limit.Value;
        limit.Menu.SelectMany(section => section).Last(value => !value.IsChecked).Command.Execute(null);
        await UntilAsync(
            () => limit.Value == before ? "the limit is the old one" : ResetDiffers(), "The page after a choice");
        TapTheReset();
        await UntilAsync(
            () => settings.CanReset ? "a value is still the title's own" : TitleDiffers(), "The page after the reset");
        await AskToRemoveAsync(yes: false);
        await UntilAsync(TitleDiffers, "The page after the no");
        await ExportBeforeRemovingAsync();
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers(), "The shelf after the way back");
    }

    // The percentage on the page of a title that downloads leads to the downloads, and the page waits.
    private async Task FollowADownloadAsync()
    {
        await TitlePictures.OpenAsync(frame, SampleTitles.Downloading);
        await UntilAsync(TitleDiffers, "The page of a title that downloads");
        var page = TitlePage();
        var button = ButtonsIn(Page()!.View!).First(button => button.AccessibilityLabel == page.ActionLabel);
        button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        await UntilAsync(() => TabDiffers(FrameTabKind.Downloads, strip: false), "The downloads from the page");
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: false) ?? TitleDiffers(), "The page after the downloads");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers(), "The shelf after the page");
    }

    // The sheet closes with a swipe and adds a program, whose page offers its start at once and removes it.
    private async Task AddAProgramAsync()
    {
        var count = RowCount();
        await TitlePictures.ChooseTheFolderAsync(frame);
        await UntilAsync(SheetDiffers, "The sheet with a folder");
        await SwipeTheSheetAwayAsync();
        await UntilAsync(
            () => frame.Shelf.Adding is not null ? "the view model still adds" : SheetIsLeft() ?? ShelfDiffers(),
            "The shelf without the sheet");

        await TitlePictures.ChooseTheFolderAsync(frame);
        await UntilAsync(SheetDiffers, "The sheet once more");

        await TakeTheSheetAwayAsync();
        frame.Shelf.Adding!.ImportCommand.Execute(null);
        await UntilAsync(
            () => SheetIsLeft() ?? TitleDiffers() ?? (TitlePage().Header == SampleTitles.WaitingFolder
                ? null
                : "the page of another title shows"),
            "The page of the new program");
        ScrollTheListTo(ListOf(Page()!.View!)!.NumberOfSections() - 1, 0);
        await UntilAsync(ValuesDiffer, "The values on the page of the new program");
        await UntilAsync(
            () => !TitlePage().CanAct ? "the page offers no start"
                : TitlePage().OffersSwitch ? "the page has a switch"
                : TitlePage().Question is not null ? "it asks"
                : TitleDiffers(),
            "The new program, which can start without a question");

        // The yes then deletes its Windows files too, and the question has a third button.
        SampleGames.AddOwnWindowsFiles(services.Games!.Importer, TitlePage().Id);
        await AskToRemoveAsync(yes: true);
        await UntilAsync(
            () => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers()
                ?? (RowCount() == count ? null : $"there are {RowCount()} titles and not {count}"),
            "The shelf after the removal");
    }

    // As two quick taps in iOS's picker do: the picker and the sheet under it go, and nobody is told.
    private async Task TakeTheSheetAwayAsync()
    {
        var taken = Sheet();
        using var picker = new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.PageSheet };
        await taken!.PresentViewControllerAsync(picker, true);
        await controller.DismissViewControllerAsync(true);
        await UntilAsync(
            () => ReferenceEquals(Sheet(), taken) ? "the old sheet shows" : SheetDiffers(),
            "The sheet after something took it away");
    }

    // A request is refused while the sheet still comes, and in the moment in which it goes.
    private async Task RefuseAroundTheSheetAsync()
    {
        await TitlePictures.OpenTheSheetAsync(frame);
        await RefuseAsync(frame.Shelf, "over the sheet that comes");
        await RefuseAsync(
            frame.Shelf, "over the sheet that goes", () => frame.Shelf.CloseAddingCommand.Execute(null));
        await UntilAsync(() => SheetIsLeft() ?? ShelfDiffers(), "The shelf after the refusals");
    }

    // The last entry of the menu removes the title, and asks first. The yes comes while iOS still brings the
    // alert, when UIKit takes no change of the pages: the page has to go all the same (PageNavigation).
    private async Task AskToRemoveAsync(bool yes)
    {
        TitlePage().Menu[^1][^1].Command.Execute(null);
        if (!yes)
        {
            await AnswerAsync(TitlePage(), yes);
            return;
        }

        var page = TitlePage();
        await UntilAsync(
            () => Alert() is not { ViewIfLoaded.Window: not null } alert ? "no question shows"
                : QuestionDiffers(alert, page.Question),
            "The question that is answered while it comes");
        page.Question?.Yes.Execute(null);
        await UntilAsync(() => Alert() is null ? null : "it still shows", "No question after the early answer");
    }

    // The question's button above the others closes it and exports the title, and the page says how that
    // ended. Nothing is removed.
    private async Task ExportBeforeRemovingAsync()
    {
        var page = TitlePage();
        page.Menu[^1][^1].Command.Execute(null);
        await AnswerAsync(page, asking => ((TitlePageController)asking).AnswerFirst(), "the export");
        await UntilAsync(
            () => page.Line.Contains(SaveTexts.OpenFiles, StringComparison.Ordinal)
                ? TitleDiffers()
                : "the line has no result of the export",
            "The page after the export");
    }

    private Task AnswerAsync(IQuestionSource page, bool yes) =>
        AnswerAsync(page, asking => asking.Answer(yes), yes ? "yes" : "no");

    // Answers as a tap on a button does: UIKit takes the alert away, once it has come, and runs the button's
    // action at once, before the page can ask again.
    // asking is the page that shows the question, where that is not the one of the tab.
    private async Task AnswerAsync(
        IQuestionSource page, Action<IAskingPage> tap, string answer, IAskingPage? asking = null)
    {
        await UntilAsync(
            () => Alert() is not { ViewIfLoaded.Window: not null } alert ? "no question shows"
                : alert.GetTransitionCoordinator() is not null ? "the question still comes"
                : QuestionDiffers(alert, page.Question),
            $"The question whose answer is {answer}");
        if (Alert() is { } shown && (asking ?? Page() as IAskingPage) is { } asked)
        {
            shown.DismissViewController(true, () => tap(asked));
        }

        await UntilAsync(
            () => Alert() is not null ? "it still shows"
                : page.Question is not null ? "it still waits for an answer"
                : null,
            "No question after the answer");
    }

    private static string? QuestionDiffers(UIAlertController alert, TitleQuestion? question) =>
        question is null || alert.Title != question.Title ? "another question shows"
        : alert.Message != question.Text ? "the question has another text"
        : !alert.Actions.Select(action => action.Title).SequenceEqual(
            new[] { question.NoText, question.FirstText, question.OtherText, question.YesText }.OfType<string>())
            ? "the question has other buttons"
        : null;

    // The row that takes the title's own values away stands alone under the advanced settings.
    private void TapTheReset() => TapOnTheTitlePage(IsTheReset);

    private bool IsTheReset(UICollectionViewCell cell) =>
        LabelsIn(cell).Any(label => label.Text == TitlePage().Settings!.ResetText);

    // The sections of a title's page go by what the title has, so a row is found by its cell.
    private NSIndexPath? PathOnTheTitlePage(Func<UICollectionViewCell, bool> isIt)
    {
        var list = ListOf(Page()!.View!)!;
        for (var section = 0; section < list.NumberOfSections(); section++)
        {
            for (var row = 0; row < list.NumberOfItemsInSection(section); row++)
            {
                var path = NSIndexPath.FromRowSection(row, section);
                ScrollTheListTo(section, row);
                if (list.CellForItem(path) is { } cell && isIt(cell))
                {
                    return path;
                }
            }
        }

        return null;
    }

    private void TapOnTheTitlePage(Func<UICollectionViewCell, bool> isIt)
    {
        var path = PathOnTheTitlePage(isIt) ?? throw new InvalidOperationException("The page has no such row.");
        var list = ListOf(Page()!.View!)!;
        list.Delegate!.ItemSelected(list, path);
    }

    // The card of the presets stands in a section of its own, with the picture of the preset in use.
    private string? PresetCardDiffers()
    {
        if (TitlePage().Settings?.Presets is not { Preset: not null })
        {
            return "the card has no preset";
        }

        return PathOnTheTitlePage(cell => cell is PresetCardCell) is not { } path ? "it has no card of the presets"
            : ((PresetCardCell)ListOf(Page()!.View!)!.CellForItem(path)!).Picture is null ? "the card has no picture"
            : null;
    }

    // A row that goes still shows its text for a moment, so the list itself has to say that the reset is there.
    private string? ResetDiffers() =>
        !TitlePage().Settings!.CanReset ? "no value is the title's own"
        : TitleDiffers() ?? (PathOnTheTitlePage(IsTheReset) is null ? "the list has no reset" : null);

    // As a tap on the switch does it.
    private void SwitchTo(bool on)
    {
        var control = Switch();
        control.SetState(on, false);
        control.SendActionForControlEvents(UIControlEvent.ValueChanged);
    }

    // The switch of a start without Steam is in the last row.
    private UISwitch Switch()
    {
        var list = ListOf(Page()!.View!)!;
        var last = list.NumberOfSections() - 1;
        return Find<UISwitch>(ScrollTheListTo(last, list.NumberOfItemsInSection(last) - 1));
    }

    private UICollectionView ScrollTheListTo(nint section, nint row)
    {
        var list = ListOf(Page()!.View!)!;
        list.ScrollToItem(
            NSIndexPath.FromRowSection(row, section), UICollectionViewScrollPosition.CenteredVertically, false);
        list.LayoutIfNeeded();
        return list;
    }

    // As a swipe does it: UIKit takes the sheet away, and then says so.
    private async Task SwipeTheSheetAwayAsync()
    {
        if (Sheet() is { PresentationController: { } presentation } sheet)
        {
            await sheet.DismissViewControllerAsync(true);
            presentation.Delegate!.DidDismiss(presentation);
        }
    }

    private int RowCount() => frame.Shelf.Groups.Sum(group => group.Rows.Count);

    private TitlePageViewModel TitlePage() =>
        frame.SelectedPages.Top as TitlePageViewModel ?? throw new InvalidOperationException("No title's page shows.");

    private UINavigationController? Sheet() => Presenting.Topmost(controller) as UINavigationController;

    private string? SheetIsLeft() => Presenting.Topmost(controller) == controller ? null : "something covers the page";

    private string? StripDiffers(bool shows) =>
        controller.BottomAccessory is null == shows ? "the strip is not as it should be" : null;

    // The heights are looked at before the texts, for which the list scrolls.
    private string? TitleDiffers()
    {
        if ((PagesDiffer(2) ?? StripDiffers(false) ?? CellSizes.WrongIn(Page()!.View!)) is { } difference)
        {
            return difference;
        }

        var (page, view) = (TitlePage(), Page()!.View!);
        List<string> wanted = [page.Header, page.SourceLine, page.Line];
        if (page.Action != TitleAction.None)
        {
            wanted.Add(page.ActionText);
        }

        if (page.Rating is { } rating)
        {
            wanted.Add(rating.Text);
        }

        if (page is { HasSettings: true, Settings: { } settings })
        {
            wanted.AddRange([settings.Header, settings.Note, settings.CanReset ? settings.ResetText : string.Empty]);
            wanted.AddRange(settings.Rows.SelectMany(row => (string[])[row.Name, row.Value, row.MarkText]));
            wanted.AddRange([
                settings.Presets?.Name ?? string.Empty, settings.Presets?.Value ?? string.Empty,
                settings.Presets?.Kind ?? string.Empty, settings.Advanced.Name,
            ]);
        }

        if (page.HasSection)
        {
            wanted.AddRange([page.SectionHeader, page.OffersPrograms ? page.Program.Value : string.Empty]);
            wanted.AddRange(page.OffersSwitch ? [page.SwitchText, page.SwitchNote] : []);
        }

        wanted.AddRange([page.Facts.Count > 0 ? page.FactsHeader : string.Empty, .. page.Facts.SelectMany(TextsOf)]);
        return TextsDiffer(view, wanted) ?? ButtonsDiffer(view);
    }

    // Each button on the screen is large enough for a finger. The sign at the end of a row that opens a page may be a
    // button that takes no touch.
    private static string? ButtonsDiffer(UIView view) => ButtonsIn(view)
        .Where(button => button.UserInteractionEnabled
            && (button.Bounds.Width < Smallest || button.Bounds.Height < Smallest))
        .Select(button => $"a button is {button.Bounds.Width} by {button.Bounds.Height}")
        .FirstOrDefault();

    // As the page is, without a scroll: each value stands at the end of its row and takes no more room than it needs.
    private string? ValuesDiffer()
    {
        if (PagesDiffer(2) is { } difference)
        {
            return difference;
        }

        if (TitlePage().Settings?.Rows.Any(row => row.Value.Length == 0) == true)
        {
            return "a setting has no value yet";
        }

        var cells = ListOf(Page()!.View!)?.VisibleCells.OfType<SettingCell>().ToList() ?? [];
        return cells.Count == 0
            ? "no setting shows"
            : cells.Select(ValueDiffers).FirstOrDefault(found => found is not null);
    }

    private static string? ValueDiffers(SettingCell cell)
    {
        var content = cell.ContentView;
        UIView value = ButtonsIn(content).FirstOrDefault() is { } button ? button : LabelsIn(content).Last();
        var place = value.ConvertRectToView(value.Bounds, content);
        var end = content.LayoutMarginsGuide.LayoutFrame.Right;
        var needed = value is UIButton
            ? Math.Max(value.IntrinsicContentSize.Width, Smallest)
            : value.IntrinsicContentSize.Width;
        return Math.Abs(place.Right - end) <= 1 && place.Width <= needed + 1
            ? null
            : $"the value of {LabelsIn(content).First().Text} is {place.Width} wide and needs {needed}, "
                + $"and it ends at {place.Right} of {end}";
    }

    private string? SheetDiffers()
    {
        if (frame.Shelf.Adding is not { } adding
            || Sheet()?.TopViewController?.ViewIfLoaded is not { Window: not null } view)
        {
            return "no sheet shows";
        }

        // With one program there is nothing to choose, so the sheet does not name it.
        string[] programs = adding.Programs.Count > 1 ? [.. adding.Programs] : [];
        return TextsDiffer(
            view, [adding.Name, .. programs, adding.SizeText, adding.FreeSpaceText, adding.WayText]);
    }

    // The empty ones do not count: they say that the page has no such part.
    private static string? TextsDiffer(UIView view, IEnumerable<string> wanted)
    {
        var shown = TextsOf(view);
        return wanted.FirstOrDefault(text => text.Length > 0 && !shown.Contains(text)) is { } missing
            ? $"\"{missing}\" does not show"
            : null;
    }

    // What a page says from its top to its end: a list holds cells only for what is on the screen.
    private static HashSet<string> TextsOf(UIView view)
    {
        var texts = new HashSet<string>(StringComparer.Ordinal);
        if (ListOf(view) is not { } list || list.NumberOfSections() == 0)
        {
            Gather(view, texts);
            return texts;
        }

        // More rows than this fit on the screen of any iPhone.
        const int Step = 6;
        for (var section = list.NumberOfSections() - 1; section >= 0; section--)
        {
            for (var row = list.NumberOfItemsInSection(section) - 1; row >= 0; row -= Step)
            {
                list.ScrollToItem(
                    NSIndexPath.FromRowSection(row, section), UICollectionViewScrollPosition.CenteredVertically, false);
                list.LayoutIfNeeded();
                Gather(view, texts);
            }
        }

        return texts;
    }

    private static void Gather(UIView view, HashSet<string> texts)
    {
        if (view.Hidden)
        {
            return;
        }

        var text = view switch
        {
            UILabel label => label.Text,
            UITextField field => field.Text,
            _ => null,
        };
        texts.Add(text ?? string.Empty);
        foreach (var inner in view.Subviews)
        {
            Gather(inner, texts);
        }
    }

    private static UICollectionView? ListOf(UIView view) =>
        view as UICollectionView ?? view.Subviews.Select(ListOf).FirstOrDefault(found => found is not null);

    // The parts of iOS's stepper are its own.
    internal static IEnumerable<UIButton> ButtonsIn(UIView view) =>
        view.Hidden || view is UIStepper ? []
        : view is UIButton button ? [button]
        : view.Subviews.SelectMany(ButtonsIn);

    private static IEnumerable<UILabel> LabelsIn(UIView view) =>
        view.Hidden ? [] : view is UILabel label ? [label] : view.Subviews.SelectMany(LabelsIn);
}

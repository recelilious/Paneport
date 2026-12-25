// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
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
        await UntilAsync(TitleDiffers, "The title's page");
        var settings = TitlePage().Settings!;
        var limit = settings.Rows[1];
        var before = limit.Value;
        limit.Menu.SelectMany(section => section).Last(value => !value.IsChecked).Command.Execute(null);
        await UntilAsync(
            () => limit.Value == before ? "the limit is the old one" : TitleDiffers(), "The page after a choice");
        settings.ResetCommand.Execute(null);
        await UntilAsync(
            () => settings.CanReset ? "a value is still the title's own" : TitleDiffers(), "The page after the reset");
        await AskToRemoveAsync(yes: false);
        await UntilAsync(TitleDiffers, "The page after the no");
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

    // The sheet closes with a swipe and adds a program, whose page then removes it.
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
        frame.Shelf.Adding!.ImportCommand.Execute(null);
        await UntilAsync(
            () => SheetIsLeft() ?? TitleDiffers() ?? (TitlePage().Header == SampleTitles.WaitingFolder
                ? null
                : "the page of another title shows"),
            "The page of the new program");
        await AskToRemoveAsync(yes: true);
        await UntilAsync(
            () => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers()
                ?? (RowCount() == count ? null : $"there are {RowCount()} titles and not {count}"),
            "The shelf after the removal");
    }

    // The last entry of the menu removes the title, and asks first.
    private async Task AskToRemoveAsync(bool yes)
    {
        var page = TitlePage();
        page.Menu[^1][^1].Command.Execute(null);
        await UntilAsync(
            () => Alert() is not { } alert ? "no question shows"
                : alert.Title != page.Question?.Title ? "another question shows"
                : null,
            $"The question whose answer is {(yes ? "yes" : "no")}");
        if (page.Question is { } question)
        {
            (yes ? question.Yes : question.No).Execute(null);
        }

        await UntilAsync(() => Alert() is null ? null : "it still shows", "No question after the answer");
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

    private string? TitleDiffers()
    {
        if ((PagesDiffer(2) ?? StripDiffers(false)) is { } difference)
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
        }

        if (page.HasProgram)
        {
            wanted.AddRange([page.ProgramHeader, page.OffersPrograms ? page.Program.Value : string.Empty]);
            wanted.Add(page.OffersDeclaration ? page.DeclarationText : string.Empty);
        }

        return TextsDiffer(view, wanted) ?? ButtonsIn(view)
            .Where(button => button.Bounds.Width < Smallest || button.Bounds.Height < Smallest)
            .Select(button => $"a button is {button.Bounds.Width} by {button.Bounds.Height}")
            .FirstOrDefault();
    }

    private string? SheetDiffers()
    {
        if (frame.Shelf.Adding is not { } adding
            || Sheet()?.TopViewController?.ViewIfLoaded is not { Window: not null } view)
        {
            return "no sheet shows";
        }

        return TextsDiffer(
            view, [adding.Name, .. adding.Programs, adding.SizeText, adding.FreeSpaceText, adding.WayText]);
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

        var last = list.NumberOfSections() - 1;
        foreach (var (section, row) in ((nint, nint)[])[(last, list.NumberOfItemsInSection(last) - 1), (0, 0)])
        {
            list.ScrollToItem(
                NSIndexPath.FromRowSection(row, section), UICollectionViewScrollPosition.CenteredVertically, false);
            list.LayoutIfNeeded();
            Gather(view, texts);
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

    private static IEnumerable<UIButton> ButtonsIn(UIView view) =>
        view.Hidden ? [] : view is UIButton button ? [button] : view.Subviews.SelectMany(ButtonsIn);
}

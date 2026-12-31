// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core;
using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Works the native pages as a player and the Steam library would, over invented titles, and says each thing that
// the screen shows otherwise than the view models say (docs/design/native-pages.md section 8). A list whose rows
// and changes do not match ends the app, because UIKit raises an exception for that.
internal sealed partial class NativePageWalk(
    AppServices services,
    FrameViewModel frame,
    FrameController controller,
    SampleSteamLibrary steam,
    Action<string> say)
{
    private const int Smallest = 44;
    private const int MostDifferences = 3;

    // The import copies the program's files, one of them of 1.2 GB, before its page comes.
    private const int SecondsOfAnImport = 90;

    // On the page of a title, after the head and the settings.
    private const int SectionOfTheReset = 2;

    // The height of iOS's bar without a large title.
    private const int HeightOfTheButtons = 54;

    private int _differences;

    public async Task RunAsync()
    {
        await UntilAsync(ShelfDiffers, "The shelf");
        await UntilAsync(() => ShelfCoversDiffer(CoverSize.Row) ?? StripCoverDiffers(), "The covers in the rows");
        await Task.Delay(500);
        await UntilAsync(HeadDiffers, "The head of the shelf");
        await WorkOnATitleAsync();
        await FollowADownloadAsync();
        await AddAProgramAsync();
        await RefuseAroundTheSheetAsync();
        await WorkOnTheDownloadsAsync();
        await WorkOnTheSettingsAsync();
        await OpenDrawnPagesAsync();
        await ChangeTheViewAsync();
        await ChangeTheLibraryAsync();
        await RefuseAsync(frame.Shelf, "over the shelf");
        await SearchAsync();
        await LeaveAndReturnAsync();
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    private async Task ChangeTheViewAsync()
    {
        frame.Shelf.Menu[0][(int)ShelfView.Covers].Command.Execute(null);
        await UntilAsync(ShelfDiffers, "The covers");
        await WorkOnTheCoversAsync();
        ScrollTo(frame.Shelf.Groups.Count - 1, 0);
        frame.Shelf.Menu[0][(int)ShelfView.List].Command.Execute(null);
        await UntilAsync(ShelfDiffers, "The list after the covers");
    }

    // A download runs and ends, titles come and go, and a whole group goes and comes back.
    private async Task ChangeTheLibraryAsync()
    {
        var start = steam.State;
        var (running, waiting) = (start.Downloads[0], start.Downloads.Skip(1).ToList());
        for (var percent = 63; percent < 100; percent++)
        {
            var written = running.TotalBytes!.Value * percent / 100;
            var install = InstallState.Downloading(percent / 100d);
            steam.Publish(start with
            {
                Titles =
                [
                    .. start.Titles.Select(title => title.AppId == running.AppId ? title with { Install = install } : title),
                ],
                Downloads = [running with { WrittenBytes = written }, .. waiting],
            });
        }

        await UntilAsync(
            () => RowOf(running.AppId)?.ActionText != "99%" ? "the row is not at 99%" : ShelfDiffers(),
            "The shelf after the progress");
        steam.Publish(WithoutTheRunningDownload(start));
        await UntilAsync(
            () => IsOnThePhone(running.AppId) ? ShelfDiffers() : "the title is not on the phone", "The shelf after a download");
        steam.Publish(start with
        {
            Titles = [.. start.Titles.Where(title => title.IsInstalled)],
            Downloads = [],
            SyncGap = "Made up.",
        });
        await UntilAsync(() => GroupsDiffer(1) ?? ShelfDiffers(), "The shelf without a group");
        steam.Publish(start);
        await UntilAsync(() => GroupsDiffer(2) ?? ShelfDiffers(), "The shelf with both groups");
    }

    private async Task SearchAsync()
    {
        TapTab(FrameTabKind.Search);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Search, strip: false) ?? ResultsDiffer(any: true), "The search");
        var search = Page()!.NavigationItem.SearchController!;

        // iOS holds the first of these alerts back until the field is open.
        search.Active = true;
        await RefuseAsync(frame.Search, "over the search");
        Type(search.SearchBar, SampleTitles.FoundText);
        await UntilAsync(() => ResultsDiffer(any: true), "The search's results");
        search.SearchBar.SelectedScopeButtonIndex = (int)ShelfScope.NotDownloaded;
        search.SearchBar.Delegate!.SelectedScopeButtonIndexChanged(search.SearchBar, (int)ShelfScope.NotDownloaded);
        await UntilAsync(() => ResultsDiffer(any: true), "The results of a scope");

        // A result opens while the field is in use, and the results are still there on the way back.
        TapRow(0, 0);
        await UntilAsync(() => PagesDiffer(2), "The page of a result");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? ResultsDiffer(any: true), "The results after the way back");
        Type(search.SearchBar, SampleTitles.MissingText);
        await UntilAsync(() => ResultsDiffer(any: false), "The search without a result");
        search.Active = false;
        search.SearchBar.Delegate!.CancelButtonClicked(search.SearchBar);
        await UntilAsync(
            () => frame.Search.Text.Length > 0 ? "the text is left over" : ResultsDiffer(any: true),
            "The search after Cancel");
        frame.Search.Scope = ShelfScope.All;
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf after the search");
    }

    // The alert shows, also after the player closed an earlier one, and once only, although the page draws again.
    private async Task RefuseAsync(IRefusalSource page, string where, Action? meanwhile = null)
    {
        var start = steam.State;
        steam.Answer = InstallAnswer.Refused("Made up.");
        foreach (var time in (string[])["first", "second"])
        {
            TapButton(ShelfAction.Download);
            meanwhile?.Invoke();
            meanwhile = null;
            await Task.Delay(50);
            steam.Publish(start with { Titles = [.. start.Titles.Skip(1)] });
            await UntilAsync(
                () => Alert() is { ViewIfLoaded.Window: not null } ? null : "no alert shows",
                $"The {time} alert {where}");
            if (Alert() is { } alert)
            {
                await alert.DismissViewControllerAsync(true);
            }

            page.DismissRefusalCommand.Execute(null);
            steam.Publish(start);
            await Task.Delay(500);
            await UntilAsync(() => Alert() is null ? null : "one more shows", $"No alert after the {time} {where}");
        }

        steam.Answer = InstallAnswer.Accepted;
    }

    // Something else fills the screen, as a game does, and the library goes on meanwhile.
    private async Task LeaveAndReturnAsync()
    {
        var (start, running) = (steam.State, steam.State.Downloads[0].AppId);
        using var other = new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.FullScreen };
        controller.PresentViewController(other, true, null);
        await UntilAsync(() => controller.View!.Window is null ? null : "the frame still shows", "The cover");
        steam.Publish(WithoutTheRunningDownload(start));
        controller.DismissViewController(true, null);
        await UntilAsync(
            () => IsOnThePhone(running) ? ShelfDiffers() : "the title is not on the phone", "The shelf after the return");
        steam.Publish(start);
        await UntilAsync(
            () => IsOnThePhone(running) ? "the title is still on the phone" : ShelfDiffers(), "The shelf at the end");
    }

    private static SteamLibraryState WithoutTheRunningDownload(SteamLibraryState state)
    {
        var done = state.Downloads[0].AppId;
        return state with
        {
            Titles =
            [
                .. state.Titles.Skip(1).Select(title => title.AppId != done
                    ? title
                    : title with { Install = InstallState.Installed, IsInstalled = true }),
            ],
            Downloads = [.. state.Downloads.Skip(1)],
        };
    }

    private void TapRow(int group, int row)
    {
        var list = ScrollTo(group, row);
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(row, group));
    }

    // The first button of a kind, or that of one title, which is brought onto the screen first.
    private void TapButton(ShelfAction action, string? name = null)
    {
        var groups = frame.SelectedTab == FrameTabKind.Search ? Results() : frame.Shelf.Groups;
        var (group, row) = groups
            .SelectMany((group, index) => group.Rows.Select((row, place) => (Group: index, Place: place, Row: row)))
            .Where(found => found.Row.Action == action && (name is null || found.Row.Name == name))
            .Select(found => (found.Group, found.Place))
            .First();
        var cell = ScrollTo(group, row).CellForItem(NSIndexPath.FromRowSection(row, group))
            ?? throw new InvalidOperationException($"The row with {action} has no cell.");
        var button = ButtonIn(cell) ?? throw new InvalidOperationException($"The row with {action} has no button.");
        button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }

    // As a tap does it: UIKit selects the tab, and then says so.
    private void TapTab(FrameTabKind kind)
    {
        var previous = controller.SelectedTab;
        var tab = controller.Tabs[IndexOf(kind)];
        controller.SelectedTab = tab;
        controller.Delegate!.DidSelectTab(controller, tab, previous);
    }

    private int IndexOf(FrameTabKind kind) =>
        frame.Tabs.Select((tab, index) => (tab.Kind, Index: index)).First(found => found.Kind == kind).Index;

    private static void Type(UISearchBar bar, string text)
    {
        bar.Text = text;
        bar.Delegate!.TextChanged(bar, text);
    }

    private ShelfList ScrollTo(int group, int row)
    {
        var list = List();
        list.ScrollToItem(
            NSIndexPath.FromRowSection(row, group), UICollectionViewScrollPosition.CenteredVertically, false);
        list.LayoutIfNeeded();
        return list;
    }

    private UINavigationController Navigation() =>
        controller.SelectedTab?.ViewController as UINavigationController
        ?? throw new InvalidOperationException("The tab has no pages.");

    // The page on the screen, or null while it comes.
    private UIViewController? Page() =>
        Navigation().TopViewController is { } page && page.ViewIfLoaded?.Window is not null ? page : null;

    // An alert that was asked for, whether it is on the screen yet or not.
    private UIAlertController? Alert() => Presenting.Topmost(controller) as UIAlertController;

    private ShelfList List() =>
        NativePageShow.ListIn(Page()?.View ?? throw new InvalidOperationException("No page shows."))
        ?? throw new InvalidOperationException("The page has no list.");

    private IReadOnlyList<ShelfGroup> Results() =>
        frame.Search.Results.Count > 0 ? [new ShelfGroup(string.Empty, frame.Search.Results)] : [];

    // A change of the library reaches the view models only with the main queue's next turn, so whoever waits for
    // its rows first asks for what it changed. Until then the page agrees with the old state.
    private ShelfRowViewModel? RowOf(uint appId) =>
        frame.Shelf.Groups.SelectMany(group => group.Rows).FirstOrDefault(row => row.Id.SteamAppId == appId);

    private bool IsOnThePhone(uint appId) => frame.Shelf.Groups[0].Rows.Any(row => row.Id.SteamAppId == appId);

    private string? TabDiffers(FrameTabKind kind, bool strip) =>
        frame.SelectedTab != kind ? $"the frame is at {frame.SelectedTab}"
        : !controller.Tabs[IndexOf(kind)].Equals(controller.SelectedTab) ? "the tab bar shows another tab"
        : Page() is null ? "its page is not there"
        : StripDiffers(strip);

    private string? PagesDiffer(int count)
    {
        var (held, shown) = (frame.SelectedPages.Pages.Count, Navigation().ViewControllers?.Length);
        return held != count || shown != count ? $"the frame has {held} pages and UIKit {shown}, not {count}"
            : Page() is null ? "the page is not there"
            : null;
    }

    private string? GroupsDiffer(int count) =>
        frame.Shelf.Groups.Count == count ? null : $"there are {frame.Shelf.Groups.Count} groups";

    private string? ShelfDiffers() =>
        Page() is not ShelfController ? "another page shows"
        : ListDiffers(frame.Shelf.Groups, frame.Shelf.View == ShelfView.Covers);

    // The large title stands below the buttons of the bar. UIKit puts it beside them when a line comes under it after
    // the first layout: it began 41 points below the top of the bar then, and 61 with a line that was there before.
    private string? HeadDiffers()
    {
        var bar = Navigation().NavigationBar;
        var title = LabelsIn(Navigation().View!)
            .Where(label => label.Text == frame.Shelf.Header)
            .MaxBy(label => (double)label.Font.PointSize);
        if (title is null || Page()!.NavigationItem.LargeSubtitle != frame.Shelf.Subtitle)
        {
            return "the title and its line do not show";
        }

        var top = title.ConvertRectToView(title.Bounds, bar).Top;
        return top >= HeightOfTheButtons ? null : $"the title begins at {top}, beside the buttons of the bar";
    }

    private string? ResultsDiffer(bool any) =>
        Page() is not ShelfSearchController page ? "another page shows"
        : frame.Search.Results.Count > 0 != any ? $"there are {frame.Search.Results.Count} results"
        : page.ContentUnavailableConfiguration is null != any ? "the sentence for no result is not as it should be"
        : ListDiffers(Results(), covers: false);

    private string? ListDiffers(IReadOnlyList<ShelfGroup> groups, bool covers)
    {
        var list = List();
        if (list.NumberOfSections() != groups.Count)
        {
            return $"{list.NumberOfSections()} groups show and not {groups.Count}";
        }

        for (var group = 0; group < groups.Count; group++)
        {
            var (shown, wanted) = (list.NumberOfItemsInSection(group), groups[group].Rows.Count);
            if (shown != wanted)
            {
                return $"group {group} has {shown} rows and not {wanted}";
            }
        }

        foreach (var path in list.IndexPathsForVisibleItems)
        {
            var row = groups[(int)path.Section].Rows[(int)path.Row];
            if (list.CellForItem(path) is not IShelfCell shown || !ReferenceEquals(shown.Binding.Row, row))
            {
                return $"the cell of {row.Name} shows another row";
            }

            if (shown is ShelfCoverCell != covers)
            {
                return $"the cell of {row.Name} belongs to the other view";
            }

            if (shown is ShelfListCell cell && ButtonIn(cell) is { } button
                && (button.Bounds.Width < Smallest || button.Bounds.Height < Smallest))
            {
                return $"the button of {row.Name} is {button.Bounds.Width} by {button.Bounds.Height}";
            }
        }

        return null;
    }

    // A tall row without an action keeps its button, hidden.
    private static UIButton? ButtonIn(UIView view) =>
        view is UIButton { Hidden: false } button
            ? button
            : view.Subviews.Select(ButtonIn).FirstOrDefault(found => found is not null);

    // Waits until nothing differs any more, as the pages draw and move after their view models changed. What still
    // differs then is said, and the walk goes on, so that one run says more than its first trouble. A step that is
    // right ends at once, so the seconds only have to be enough for a Mac that has far more to do than it can.
    private async Task UntilAsync(Func<string?> differs, string what, int seconds = 15)
    {
        string? difference = null;
        for (var attempt = 0; attempt < seconds * 20; attempt++)
        {
            try
            {
                difference = differs();
            }
            catch (InvalidOperationException exception)
            {
                difference = exception.Message;
            }

            if (difference is null)
            {
                say($"seen: {what}");
                return;
            }

            await Task.Delay(50);
        }

        say($"differs: {what}: {difference}");
        if (++_differences == MostDifferences)
        {
            throw Differs();
        }
    }

    private InvalidOperationException Differs() => new($"{_differences} steps show something else than they should.");
}

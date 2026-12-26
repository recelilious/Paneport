// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Library;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk's part on the downloads (docs/design/native-pages.md section 13).
internal sealed partial class NativePageWalk
{
    // The percentage of a download leads to the downloads, where the strip does not show.
    private async Task WorkOnTheDownloadsAsync()
    {
        TapButton(ShelfAction.ShowDownload);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Downloads, strip: false) ?? DownloadsDiffer(groups: 4), "The downloads");
        await TapTheButtonsAsync();
        await MoveTheDownloadsAsync();
        await CancelADownloadAsync();
        await RefuseADownloadAsync();
        await OpenADownloadAsync();
        await LeaveNothingToDownloadAsync();
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf after the downloads");
    }

    // The sample library only writes down what it is asked for.
    private async Task TapTheButtonsAsync()
    {
        foreach (var (kind, request) in ((DownloadGroupKind, string)[])
        [
            (DownloadGroupKind.Running, "pause"),
            (DownloadGroupKind.Stopped, "resume"),
            (DownloadGroupKind.Updates, "install"),
        ])
        {
            var (row, button) = ButtonOf(kind);
            await AskedAsync(
                $"{request} {row.AppId}", () => button.SendActionForControlEvents(UIControlEvent.TouchUpInside));
        }

        // The entries that a long press and a swipe show.
        var waiting = GroupOf(DownloadGroupKind.Next).Rows[^1];
        await AskedAsync($"front {waiting.AppId}", waiting.Menu[0].Command.Run);
        await AskedAsync($"pause {waiting.AppId}", waiting.Menu[1].Command.Run);
    }

    // The bar moves, a download stops and the next one runs, one is ready, and all of it comes back.
    private async Task MoveTheDownloadsAsync()
    {
        var start = steam.State;
        var (running, waiting) = (start.Downloads[0], start.Downloads.Skip(1).ToList());
        for (var percent = 63; percent < 90; percent++)
        {
            var written = running.TotalBytes!.Value * percent / 100;
            steam.Publish(start with { Downloads = [running with { WrittenBytes = written }, .. waiting] });
        }

        await UntilAsync(() => BarDiffers(0.89) ?? DownloadsDiffer(groups: 4), "The downloads after the progress");
        steam.Publish(start with
        {
            Downloads =
            [
                running with { Status = InstallStatus.Paused, BytesPerSecond = 0 },
                waiting[0] with { Status = InstallStatus.Downloading },
                .. waiting.Skip(1),
            ],
        });
        await UntilAsync(
            () => GroupOf(DownloadGroupKind.Running).Rows[0].AppId == waiting[0].AppId
                ? DownloadsDiffer(groups: 4)
                : "the next one does not run",
            "The downloads after a pause");
        steam.Publish(WithoutTheRunningDownload(start));
        await UntilAsync(() => DownloadsDiffer(groups: 3), "The downloads after one is ready");
        steam.Publish(start);
        await UntilAsync(() => DownloadsDiffer(groups: 4), "The downloads as they were");
    }

    private async Task CancelADownloadAsync()
    {
        var start = steam.State;
        foreach (var yes in (bool[])[false, true])
        {
            steam.Requests.Clear();
            var row = GroupOf(DownloadGroupKind.Running).Rows[0];
            row.Menu[^1].Command.Run();
            await AnswerAsync(Downloads(), yes);
            await UntilAsync(
                () => steam.Requests.Contains($"cancel {row.AppId}") == yes ? null : "the library was asked otherwise",
                $"What the answer {(yes ? "yes" : "no")} asks for");
        }

        steam.Publish(start with { Downloads = [.. start.Downloads.Skip(1)] });
        await UntilAsync(() => DownloadsDiffer(groups: 3), "The downloads after one was cancelled");
        steam.Publish(start);
        await UntilAsync(() => DownloadsDiffer(groups: 4), "The downloads with it again");
    }

    private async Task RefuseADownloadAsync()
    {
        steam.Answer = InstallAnswer.Refused("Made up.");
        ButtonOf(DownloadGroupKind.Stopped).Button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        await UntilAsync(
            () => Alert() is { ViewIfLoaded.Window: not null } alert && alert.Message == "Made up."
                ? null
                : "no alert shows",
            "The alert over the downloads");
        if (Alert() is { } shown)
        {
            await shown.DismissViewControllerAsync(true);
        }

        Downloads().DismissRefusalCommand.Execute(null);
        steam.Answer = InstallAnswer.Accepted;
        await UntilAsync(() => Alert() is null ? null : "it still shows", "The downloads without the alert");
    }

    // A tap opens the title's page in this tab, and the percentage on it leads back to the list.
    private async Task OpenADownloadAsync()
    {
        var list = ScrollTheListTo(0, 0);
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(0, 0));
        await UntilAsync(TitleDiffers, "The page of a download");
        var page = TitlePage();
        ButtonsIn(Page()!.View!).First(button => button.AccessibilityLabel == page.ActionLabel)
            .SendActionForControlEvents(UIControlEvent.TouchUpInside);
        await UntilAsync(() => PagesDiffer(1) ?? DownloadsDiffer(groups: 4), "The downloads after the page");
    }

    private void Measure()
    {
        var window = controller.View!.Window!;
        var behind = (UIContentUnavailableView)ListOf(Page()!.View!)!.BackgroundView!;
        say($"seen: memory: behind the list: {TreeOf(behind)}");
        foreach (var scrolls in (bool[])[false, true])
        {
            behind.ScrollEnabled = scrolls;
            behind.LayoutIfNeeded();
            var places = AllIn<UIImageView>(behind).Cast<UIView>().Concat(LabelsIn(behind))
                .Select(part => part.ConvertRectToView(part.Bounds, window))
                .Select(place => $"{place.X},{place.Y} {place.Width}x{place.Height}");
            say($"seen: memory: behind the list, scrolls {scrolls}: {string.Join("; ", places)}");
        }

        foreach (var scrolls in (bool[])[false, true])
        {
            using var page = new UIContentUnavailableView(MissingContent.Of(
                "Made up.",
                string.Concat(Enumerable.Repeat("Made up. ", 24)),
                "tray",
                [new("One", frame.Shelf.AddFromFileCommand), new("Two", frame.Shelf.AddFromFileCommand)]));
            page.ScrollEnabled = scrolls;
            page.Frame = window.Bounds;
            window.AddSubview(page);
            page.LayoutIfNeeded();
            say($"seen: memory: scrolls {scrolls}: {TreeOf(page)}");
            say($"seen: memory: scrolls {scrolls}, own size: {OutOfReach(page) ?? "all in reach"}");
            page.TraitOverrides.PreferredContentSizeCategory =
                UIContentSizeCategory.AccessibilityExtraExtraExtraLarge.GetConstant()!;
            page.UpdateTraitsIfNeeded();
            page.LayoutIfNeeded();
            say($"seen: memory: scrolls {scrolls}, large: {OutOfReach(page) ?? "all in reach"}");
            page.RemoveFromSuperview();
        }
    }

    private static string TreeOf(UIView view) =>
        $"{view.Class.Name} {view.Frame.Width}x{view.Frame.Height} at {view.Frame.X},{view.Frame.Y}"
        + (view is UIScrollView scroll
            ? $" scrolls {scroll.ScrollEnabled} bounces {scroll.AlwaysBounceVertical} content {scroll.ContentSize.Height}"
            : string.Empty)
        + (view.Subviews.Length == 0 ? string.Empty : $" [{string.Join("; ", view.Subviews.Select(TreeOf))}]");

    // The page for missing content takes the place of the rows, and its button leads to the search.
    private async Task LeaveNothingToDownloadAsync()
    {
        var start = steam.State;
        steam.Publish(start with
        {
            Titles = [.. start.Titles.Where(title => title.Install.Status == InstallStatus.Installed)],
            Downloads = [],
        });
        await UntilAsync(
            () => Downloads().Empty is not { } empty ? "the view model has no such page"
                : ListOf(Page()!.View!)!.BackgroundView is not { } missing ? "the page is not empty"
                : !LabelsIn(missing).Select(label => label.Text).Contains(empty.Title) ? "it says something else"
                : null,
            "The downloads without a row");
        Measure();
        var list = ListOf(Page()!.View!)!;
        list.RefreshControl!.BeginRefreshing();
        list.RefreshControl.SendActionForControlEvents(UIControlEvent.ValueChanged);
        await UntilAsync(() => list.RefreshControl.Refreshing ? "it still turns" : null, "The end of a pull");
        Downloads().Empty!.Buttons[0].Command.Run();
        await UntilAsync(() => TabDiffers(FrameTabKind.Search, strip: false), "The search from the downloads");
        frame.Search.Scope = ShelfScope.All;
        TapTab(FrameTabKind.Downloads);
        steam.Publish(start);
        await UntilAsync(() => DownloadsDiffer(groups: 4), "The downloads with rows again");
    }

    private async Task AskedAsync(string request, Action act)
    {
        steam.Requests.Clear();
        act();
        await UntilAsync(
            () => steam.Requests.SequenceEqual([request])
                ? null
                : $"the library was asked for \"{string.Join(", ", steam.Requests)}\"",
            $"The request \"{request}\"");
    }

    private DownloadsPageViewModel Downloads() =>
        frame.SelectedPages.Pages[0] as DownloadsPageViewModel
        ?? throw new InvalidOperationException("Another tab shows.");

    private DownloadGroup GroupOf(DownloadGroupKind kind) =>
        Downloads().Groups.FirstOrDefault(group => group.Kind == kind)
        ?? throw new InvalidOperationException($"There is no group {kind}.");

    private (DownloadItemViewModel Row, UIButton Button) ButtonOf(DownloadGroupKind kind)
    {
        var group = GroupOf(kind);
        var section = Downloads().Groups.ToList().IndexOf(group);
        var cell = ScrollTheListTo(section, 0).CellForItem(NSIndexPath.FromRowSection(0, section));
        return (group.Rows[0], ButtonsIn(cell!).First());
    }

    private string? BarDiffers(double part)
    {
        var bar = BarIn(ScrollTheListTo(0, 0).CellForItem(NSIndexPath.FromRowSection(0, 0))!);
        return bar is null ? "there is no bar"
            : Math.Abs(bar.Progress - part) < 0.005 ? null
            : $"the bar is at {bar.Progress}";
    }

    private static UIProgressView? BarIn(UIView view) =>
        view as UIProgressView ?? view.Subviews.Select(BarIn).FirstOrDefault(found => found is not null);

    private string? DownloadsDiffer(int groups)
    {
        if (Page() is not DownloadsController { View: { } view })
        {
            return "another page shows";
        }

        var wanted = Downloads().Groups;
        return wanted.Count != groups
            ? $"there are {wanted.Count} groups"
            : PlacesDiffer(view, [.. wanted.Select(group => group.Rows.Select(row => row.Name).ToList())])
                ?? TextsDiffer(view, wanted.SelectMany(TextsOf))
                ?? ButtonsDiffer(view);
    }

    private static IEnumerable<string> TextsOf(DownloadGroup group) =>
    [
        group.Title,
        group.Footer,
        .. group.Rows.SelectMany(row =>
            (string[])[row.Name, row.Line, row.ActionText, row.AmountText, row.PercentText]),
    ];
}

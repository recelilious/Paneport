// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreFoundation;
using CoreGraphics;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Never merged: how high a cell is when it changes at the moment in which its cover fades in.
internal sealed partial class NativePageWalk
{
    private const int MostSeconds = 320;

    private async Task MeasureHeadsAsync()
    {
        await UntilAsync(ShelfDiffers, "The shelf");
        var clock = Stopwatch.StartNew();
        foreach (var way in (int[])[0, 1])
        {
            CoverSlot.Way = way;
            await ChangeAtRestAsync(way);
            await ChangeARowAsync(way);
        }

        foreach (var (way, offsets) in ((int, int[])[])
            [(0, [-30, -20, -10, -5, 0, 5, 10, 20, 30, 45, 60, 80]), (1, [-20, -10, 0, 10, 20, 40])])
        {
            CoverSlot.Way = way;
            var usual = await ChangeWhileTheCoverComesAsync(way, 900);
            foreach (var offset in offsets.Where(_ => clock.Elapsed.TotalSeconds < MostSeconds))
            {
                usual = await ChangeWhileTheCoverComesAsync(way, usual + offset);
            }
        }

        throw new InvalidOperationException($"That was the measurement, in {clock.Elapsed.TotalSeconds:0} s.");
    }

    // The page is at rest. The line comes, and the cover fades, in both orders and with so much time between.
    private async Task ChangeAtRestAsync(int way)
    {
        await OpenTheWaitingGameAsync();
        await RestAsync(2);
        await Task.Delay(600);
        var plain = PlainCover.Draw(TitlePage().CoverInitial, TitlePage().Colors, CoverSize.Head);
        foreach (var fadeFirst in (bool[])[false, true])
        {
            foreach (var gap in (int[])[0, 1, 4, 8, 16, 32, 64, 128, 250])
            {
                Session.Say(SampleSteamService.OutOfReach);
                await Task.Delay(100);
                var cover = CoverIn(Head()!)!;
                if (fadeFirst)
                {
                    CoverSlot.Fade(cover, () => cover.Image = plain);
                    await PassAsync(gap);
                    TitlePage().ActCommand.Run();
                }
                else
                {
                    TitlePage().ActCommand.Run();
                    await PassAsync(gap);
                    CoverSlot.Fade(cover, () => cover.Image = plain);
                }

                await Task.Delay(1000);
                var grown = Heights();
                var repairs = IsWrong() ? await RepairAsync() : string.Empty;
                Session.Say(SampleSteamService.LoggedOn);
                await Task.Delay(500);
                var order = fadeFirst ? "fade, line" : "line, fade";
                say($"rest way={way} {order} {gap} ms: {grown}{repairs} | back: {Heights()}");
            }
        }

        await GoBackToTheShelfAsync();
    }

    // The bar of a download comes into its row, which the fade of the cover draws again.
    private async Task ChangeARowAsync(int way)
    {
        TapTab(FrameTabKind.Downloads);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Downloads, strip: false) ?? DownloadsDiffer(groups: 4), "The downloads");
        ScrollTheListTo(0, 0);
        await Task.Delay(400);
        var list = steam.State;
        var finishing = list with { Downloads = [list.Downloads[0] with { IsFinishing = true }, .. list.Downloads.Skip(1)] };
        foreach (var fadeFirst in (bool[])[false, true])
        {
            foreach (var gap in (int[])[0, 4, 16, 64])
            {
                steam.Publish(finishing);
                await Task.Delay(600);
                var cell = CellsIn(Page()!.View!).OrderBy(found => (double)found.Frame.Y).First();
                if (fadeFirst)
                {
                    CoverSlot.Fade(cell.ContentView, cell.Redraw);
                    await PassAsync(gap);
                    steam.Publish(list);
                }
                else
                {
                    steam.Publish(list);
                    await PassAsync(gap);
                    CoverSlot.Fade(cell.ContentView, cell.Redraw);
                }

                await Task.Delay(900);
                var content = cell.ContentView;
                double high = content.Bounds.Height;
                double needed = NeededBy(content);
                say($"row way={way} {(fadeFirst ? "fade, bar" : "bar, fade")} {gap} ms: "
                    + $"{(Math.Abs(high - needed) > 1 ? "WRONG " : string.Empty)}{high:0} high, needs {needed:0}");
            }
        }

        steam.Publish(list);
        TapTab(FrameTabKind.Library);
        await UntilAsync(() => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf again");
    }

    // As it comes by itself: the cover is read while the page comes in. Gives how long after the push it was there.
    private async Task<double> ChangeWhileTheCoverComesAsync(int way, double wait)
    {
        OwnCover.Forget();
        CoverSlot.FadedAt = 0;
        Session.Say(SampleSteamService.OutOfReach);
        await OpenTheWaitingGameAsync();
        var opened = Stopwatch.GetTimestamp();
        await Task.Delay((int)Math.Max(wait, 1));
        while (TitlePage().IsLoading)
        {
            await Task.Delay(1);
        }

        var (changed, moment) = (Stopwatch.GetTimestamp(), Moment());
        TitlePage().ActCommand.Run();
        await Task.Delay(1200);
        var grown = Heights();
        var repairs = IsWrong() ? await RepairAsync() : string.Empty;
        var faded = CoverSlot.FadedAt;
        var cover = faded == 0
            ? "no cover came"
            : $"the cover came {Stopwatch.GetElapsedTime(changed, faded).TotalMilliseconds:0} ms after the line";
        say($"open way={way} {Stopwatch.GetElapsedTime(opened, changed).TotalMilliseconds:0} ms, {moment}, {cover}: "
            + $"{grown}{repairs}");
        Session.Say(SampleSteamService.LoggedOn);
        await Task.Delay(400);
        await GoBackToTheShelfAsync();
        return faded == 0 ? wait : Stopwatch.GetElapsedTime(opened, faded).TotalMilliseconds;
    }

    // Zero: what waits on the main queue runs first, and nothing is laid out between.
    private static async Task PassAsync(int milliseconds)
    {
        if (milliseconds > 0)
        {
            await Task.Delay(milliseconds);
            return;
        }

        var turn = new TaskCompletionSource();
        DispatchQueue.MainQueue.DispatchAsync(turn.SetResult);
        await turn.Task;
    }

    private async Task OpenTheWaitingGameAsync()
    {
        var rows = frame.Shelf.Groups.SelectMany(group => group.Rows);
        rows.First(row => row.Name == SampleTitles.NotDownloaded).OpenCommand.Run();
        while (frame.SelectedPages.Top is not TitlePageViewModel)
        {
            await Task.Delay(1);
        }
    }

    private async Task GoBackToTheShelfAsync()
    {
        Navigation().PopViewController(true);
        await RestAsync(1);
    }

    private async Task RestAsync(int pages)
    {
        await UntilAsync(
            () => PagesDiffer(pages) ?? (Navigation().GetTransitionCoordinator() is null ? null : "a page moves"),
            $"{pages} pages at rest");
        await Task.Delay(200);
    }

    private TitleHeadCell? Head() => HeadIn(Navigation().TopViewController?.ViewIfLoaded);

    private static TitleHeadCell? HeadIn(UIView? view) =>
        view as TitleHeadCell ?? view?.Subviews.Select(HeadIn).FirstOrDefault(found => found is not null);

    private static CoverView? CoverIn(UIView view) =>
        view as CoverView ?? view.Subviews.Select(CoverIn).FirstOrDefault(found => found is not null);

    private static IEnumerable<DownloadCell> CellsIn(UIView view) =>
        view.Hidden ? [] : view is DownloadCell cell ? [cell] : view.Subviews.SelectMany(CellsIn);

    private string Moment()
    {
        var view = Navigation().TopViewController?.ViewIfLoaded;
        return (Navigation().GetTransitionCoordinator() is null ? "still" : "moving")
            + (HeadIn(view) is { } head ? $", head {(double)head.Bounds.Height:0}" : ", no head");
    }

    private bool IsWrong() => Head() is { } head && Math.Abs(head.Bounds.Height - NeededBy(head.ContentView)) > 1;

    private static nfloat NeededBy(UIView content) =>
        content.SystemLayoutSizeFittingSize(new CGSize(content.Bounds.Width, 0), 1000, 50).Height;

    private string Heights()
    {
        if (Head() is not { } head)
        {
            return "no head";
        }

        var line = LabelsIn(head).FirstOrDefault(label => label.Text == TitlePage().Line)?.Bounds.Height ?? 0;
        var button = ButtonsIn(head).FirstOrDefault()?.Bounds.Height ?? 0;
        var shown = $"{(double)head.Bounds.Height:0} high, button {(double)button:0}, line {(double)line:0}";
        return (IsWrong() ? "WRONG " : string.Empty) + $"{shown}, needs {(double)NeededBy(head.ContentView):0}";
    }

    private async Task<string> RepairAsync()
    {
        Head()!.InvalidateIntrinsicContentSize();
        await Task.Delay(300);
        var byTheCell = Heights();
        ListOf(Page()!.View!)!.CollectionViewLayout.InvalidateLayout();
        await Task.Delay(300);
        return $" | the cell asked: {byTheCell} | the layout asked: {Heights()}";
    }
}

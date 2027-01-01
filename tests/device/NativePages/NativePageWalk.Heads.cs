// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreGraphics;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Never merged: how high the head of a title's page is after a change in the moments in which the page comes.
internal sealed partial class NativePageWalk
{
    private const int MostSeconds = 320;

    private async Task MeasureHeadsAsync()
    {
        await UntilAsync(ShelfDiffers, "The shelf");
        var clock = Stopwatch.StartNew();
        var list = steam.State;
        foreach (var (way, pushes, pops) in ((int, int[], int[])[])
            [
                (0, [0, 50, 100, 150, 200, 250, 300, 400, 500, 600, 800, 1200], [-1, 0, 100, 200, 300, 400, 500, 700]),
                (2, [0, 50, 100, 200, 300, 400, 500, 700], [-1, 0, 150, 300, 500]),
                (1, [0, 50, 100, 200, 300, 400, 500, 700], [-1, 0, 150, 300, 500]),
                (3, [0, 100, 200, 300, 500], [-1, 0, 200, 400]),
            ])
        {
            TitleHeadCell.Way = way;
            foreach (var wait in pushes.Where(_ => clock.Elapsed.TotalSeconds < MostSeconds))
            {
                await GrowAfterAPushAsync(way, wait);
            }

            foreach (var wait in pops.Where(_ => clock.Elapsed.TotalSeconds < MostSeconds))
            {
                await GrowAfterAPopAsync(way, wait, list);
            }
        }

        throw new InvalidOperationException($"That was the measurement, in {clock.Elapsed.TotalSeconds:0} s.");
    }

    private async Task GrowAfterAPushAsync(int way, int wait)
    {
        Session.Say(SampleSteamService.OutOfReach);
        await OpenTheWaitingGameAsync();
        var clock = Stopwatch.StartNew();
        await Task.Delay(wait);
        while (TitlePage().IsLoading)
        {
            await Task.Delay(5);
        }

        var moment = $"{clock.ElapsedMilliseconds} ms, {Moment()}";
        TitlePage().ActCommand.Run();
        await Task.Delay(1300);
        var grown = Heights();
        var repairs = way == 0 && IsWrong() ? await RepairAsync() : string.Empty;
        Session.Say(SampleSteamService.LoggedOn);
        await Task.Delay(700);
        say($"push way={way} at {moment}: {grown}{repairs} | back: {Heights()}");
        await GoBackToTheShelfAsync();
    }

    private async Task GrowAfterAPopAsync(int way, int wait, SteamLibraryState list)
    {
        Session.Say(SampleSteamService.SignedOut);
        await OpenTheWaitingGameAsync();
        await RestAsync(2);
        var page = TitlePage();
        page.ActCommand.Run();
        await RestAsync(3);
        if (wait < 0)
        {
            steam.Publish(Grown(list));
            await Task.Delay(400);
        }

        ((SignInViewModel)frame.SelectedPages.Top).UseQrCodeCommand.Run();
        Attempt().End(SignInOutcome.LoggedOn);
        while (!ReferenceEquals(frame.SelectedPages.Top, page))
        {
            await Task.Delay(1);
        }

        var clock = Stopwatch.StartNew();
        await Task.Delay(Math.Max(wait, 0));
        var moment = wait < 0 ? "covered" : $"{clock.ElapsedMilliseconds} ms, {Moment()}";
        if (wait >= 0)
        {
            steam.Publish(Grown(list));
        }

        await Task.Delay(1300);
        var grown = Heights();
        var repairs = way == 0 && IsWrong() ? await RepairAsync() : string.Empty;
        steam.Publish(list);
        await Task.Delay(700);
        say($"pop way={way} at {moment}: {grown}{repairs} | back: {Heights()}");
        await GoBackToTheShelfAsync();
    }

    private static SteamLibraryState Grown(SteamLibraryState list)
    {
        var waiting = list.Titles.First(title => title.Name == SampleTitles.NotDownloaded);
        return list with
        {
            Titles =
            [
                .. list.Titles.Select(title => title == waiting ? title with { Install = InstallState.Queued(0.2) } : title),
            ],
            Downloads =
            [
                .. list.Downloads,
                new SteamDownload(waiting.AppId, waiting.Name, InstallStatus.Queued) { WrittenBytes = 1, TotalBytes = 5 },
            ],
        };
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

    private string Moment()
    {
        var view = Navigation().TopViewController?.ViewIfLoaded;
        return (Navigation().GetTransitionCoordinator() is null ? "still" : "moving")
            + (view?.Window is null ? ", no window" : ", window")
            + (HeadIn(view) is { } head ? $", head {(double)head.Bounds.Height:0}" : ", no head");
    }

    private bool IsWrong() => Head() is { } head && Math.Abs(head.Bounds.Height - NeededBy(head)) > 1;

    private static nfloat NeededBy(TitleHeadCell head) =>
        head.ContentView.SystemLayoutSizeFittingSize(new CGSize(head.Bounds.Width, 0), 1000, 50).Height;

    private string Heights()
    {
        if (Head() is not { } head)
        {
            return "no head";
        }

        var line = LabelsIn(head).FirstOrDefault(label => label.Text == TitlePage().Line)?.Bounds.Height ?? 0;
        var button = ButtonsIn(head).FirstOrDefault()?.Bounds.Height ?? 0;
        var shown = $"{(double)head.Bounds.Height:0} high, button {(double)button:0}, line {(double)line:0}";
        return (IsWrong() ? "WRONG " : string.Empty) + $"{shown}, needs {(double)NeededBy(head):0}";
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

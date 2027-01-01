// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreGraphics;
using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Never merged: how the button of a download comes back after its row stood among the next ones.
internal sealed partial class NativePageWalk
{
    private const int Seconds = 310;

    private static readonly string[] s_ways =
    [
        "as it is", "without a measure", "drawn only with a text", "asked for its size again",
        "with a width of its own", "drawn before it shows",
    ];

    private readonly int[] _rounds = new int[s_ways.Length];
    private readonly int[] _wrong = new int[s_ways.Length];

    // As the walk goes, with all that it compares on the way.
    public async Task MeasureWithTheWalkAsync()
    {
        var all = steam.State;
        TapTab(FrameTabKind.Downloads);
        await Task.Delay(1500);
        var start = Stopwatch.GetTimestamp();
        for (var round = 0; Stopwatch.GetElapsedTime(start).TotalSeconds < Seconds; round++)
        {
            for (var way = 0; way < s_ways.Length; way++)
            {
                DownloadCell.Way = way;
                await GoAsync(all, way, comes: round % 2 == 0, pause: null);
            }
        }

        Sum("with the walk");
        await LeaveItWrongAsync(all, null);
    }

    // With nothing but a pause between the two changes, and one look at the end.
    public async Task MeasureWithPausesAsync()
    {
        var all = steam.State;
        TapTab(FrameTabKind.Downloads);
        await Task.Delay(1500);
        var start = Stopwatch.GetTimestamp();
        int[] pauses = [20, 60, 120, 250, 400, 700, 1500];
        for (var round = 0; Stopwatch.GetElapsedTime(start).TotalSeconds < Seconds; round++)
        {
            for (var way = 0; way < s_ways.Length; way++)
            {
                DownloadCell.Way = way;
                await GoAsync(all, way, comes: false, pauses[round % pauses.Length]);
            }
        }

        Sum("with pauses");
        await LeaveItWrongAsync(all, 120);
    }

    private void Sum(string what)
    {
        for (var way = 0; way < s_ways.Length; way++)
        {
            say($"SUM {what}, {s_ways[way]}: {_wrong[way]} of {_rounds[way]} are wrong");
        }
    }

    // For the picture.
    private async Task LeaveItWrongAsync(SteamLibraryState all, int? pause)
    {
        DownloadCell.Way = 0;
        for (var round = 0; round < 14; round++)
        {
            await ChangeAsync(all, comes: false, pause);
            if (Narrow().Any())
            {
                say($"It is left wrong after {round + 1}.");
                return;
            }
        }

        say("It is left right.");
    }

    private async Task GoAsync(SteamLibraryState all, int way, bool comes, int? pause)
    {
        await ChangeAsync(all, comes, pause);
        _rounds[way]++;
        var narrow = Narrow().ToList();
        if (narrow.Count == 0)
        {
            return;
        }

        if (++_wrong[way] <= 2)
        {
            say($"{s_ways[way]}, {(comes ? "as the page comes" : "at rest")}, pause {pause}: {narrow.Count} narrow");
            say($"  trace: {HeadTrace.Text}");
            Describe(narrow[0]);
        }

        // Other words bring it back.
        DownloadCell.Way = 0;
        Lack(DownloadWait.NewTry, all);
        await Task.Delay(700);
        Lack(DownloadWait.None, all);
        await Task.Delay(700);
        if (Narrow().Any())
        {
            say("  It stays narrow after other words.");
        }
    }

    private async Task ChangeAsync(SteamLibraryState all, bool comes, int? pause)
    {
        if (comes)
        {
            TapTab(FrameTabKind.Library);
            await Task.Delay(400);
        }

        HeadTrace.Watched = all.Downloads[0].Name;
        HeadTrace.Start();
        if (comes)
        {
            TapTab(FrameTabKind.Downloads);
        }

        Lack(DownloadWait.Wifi, all);
        if (pause is { } milliseconds)
        {
            await Task.Delay(milliseconds);
            HeadTrace.Note("Wi-Fi is back");
            Lack(DownloadWait.None, all);
            await Task.Delay(900);
            return;
        }

        await ForAWhileAsync(() => DownloadsDiffer(groups: 3));
        HeadTrace.Note("Wi-Fi is back");
        Lack(DownloadWait.None, all);
        await ForAWhileAsync(() => WaitsDiffer(DownloadWait.None));
    }

    private static async Task ForAWhileAsync(Func<string?> differs)
    {
        for (var attempt = 0; attempt < 30 && differs() is not null; attempt++)
        {
            await Task.Delay(50);
        }
    }

    private IEnumerable<UIButton> Narrow() => ButtonsIn(Page()!.View!).Where(button => button.UserInteractionEnabled
        && (button.Bounds.Width < Smallest || button.Bounds.Width + 1 < button.IntrinsicContentSize.Width));

    private void Describe(UIButton button)
    {
        var list = ListOf(Page()!.View!)!;
        UIView? above = button;
        while (above is not null and not DownloadCell)
        {
            above = above.Superview;
        }

        say($"  the button is {Wide(button)} by {(double)button.Bounds.Height:0}, says \"{button.TitleLabel?.Text}\", "
            + $"wants {(double)button.IntrinsicContentSize.Width:0}, "
            + $"fits {(double)button.SizeThatFits(new CGSize(0, 0)).Width:0}");
        if (above is not DownloadCell cell)
        {
            say("  It stands in no row of a download.");
            return;
        }

        var shows = list.VisibleCells.Contains(cell);
        say($"  its row is #{cell.Number} {cell.Name}, {(shows ? "shows" : "DOES NOT SHOW")}, "
            + $"at {list.IndexPathForCell(cell)?.ToString() ?? "no place"}, alpha {(double)cell.Alpha:0.0}, "
            + $"from {(double)cell.Frame.Y:0} to {(double)cell.Frame.Bottom:0}");
        foreach (var constraint in button.GetConstraintsAffectingLayout(UILayoutConstraintAxis.Horizontal).Take(16))
        {
            say($"  {constraint.Description.ReplaceLineEndings(" ")}");
        }

        cell.LayoutIfNeeded();
        var first = Wide(button);
        button.SetNeedsLayout();
        cell.ContentView.SetNeedsLayout();
        cell.LayoutIfNeeded();
        var second = Wide(button);
        button.SetNeedsUpdateConfiguration();
        cell.LayoutIfNeeded();
        var third = Wide(button);
        button.InvalidateIntrinsicContentSize();
        cell.LayoutIfNeeded();
        say($"  after a layout {first}, after one that was asked for {second}, drawn again {third}, "
            + $"asked for its size again {Wide(button)}");
    }

    private static string Wide(UIButton button) => $"{(double)button.Bounds.Width:0}";
}

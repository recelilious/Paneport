// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Library;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Never merged: whether the button of a download ever shows narrower than its words need.
internal sealed partial class NativePageWalk
{
    private static readonly string[] s_ways =
    [
        "as it is", "without a measure", "drawn only with a text", "asked for its size again",
        "with a width of its own", "drawn before it shows",
    ];

    private readonly Dictionary<string, double> _wide = [];

    public async Task MeasureAsync()
    {
        var all = steam.State;
        HeadTrace.Watched = all.Downloads[0].Name;
        TapTab(FrameTabKind.Downloads);
        await Task.Delay(1500);
        for (var way = 0; way < s_ways.Length; way++)
        {
            DownloadCell.Way = way;
            await ScrollAtOnceAsync(all, way);
        }

        foreach (var way in (int[])[0, 2, 4])
        {
            DownloadCell.Way = way;
            await WatchFramesAsync(all, way);
        }

        for (var way = 0; way < s_ways.Length; way++)
        {
            DownloadCell.Way = way;
            await GoAsTheWalkAsync(all, way);
        }

        DownloadCell.Way = 0;
        Lack(DownloadWait.Wifi, all);
        await ForAWhileAsync(() => DownloadsDiffer(groups: 3));
        Lack(DownloadWait.None, all);
        var fine = await ForAWhileAsync(() => WaitsDiffer(DownloadWait.None));
        await Task.Delay(300);
        say($"For the picture: the walk's check {(fine ? "passes" : "never passes")}, and at rest {Row()}.");
    }

    // The list goes to its end and back in one turn of the main loop, as for the walk's check, and the button of the
    // first row is looked at in that turn, in the next one and at rest.
    private async Task ScrollAtOnceAsync(SteamLibraryState all, int way)
    {
        Lack(DownloadWait.Wifi, all);
        await Task.Delay(700);
        Lack(DownloadWait.None, all);
        await Task.Delay(900);
        say($"{s_ways[way]}: after Wi-Fi came back {Row()}");
        var (atOnce, next, atRest) = (0, 0, 0);
        const int Rounds = 10;
        for (var round = 0; round < Rounds; round++)
        {
            HeadTrace.Start();
            _ = TextsOf(Page()!.View!);
            var first = Row();
            atOnce += IsNarrow() ? 1 : 0;
            await Task.Delay(1);
            var second = Row();
            next += IsNarrow() ? 1 : 0;
            await Task.Delay(120);
            atRest += IsNarrow() ? 1 : 0;
            if (round < 4 && way is 0 or 2)
            {
                say($"  {round}: at once {first}, then {second}, at rest {Row()}");
            }

            if (round == 1 && way == 0)
            {
                say($"  trace: {HeadTrace.Text}");
            }
        }

        say($"SUM {s_ways[way]}: narrow in {atOnce} of {Rounds} at once, {next} a turn later, {atRest} at rest");
    }

    // What the screen had in each frame while the list scrolls as under a finger, and while Wi-Fi goes and comes back.
    private async Task WatchFramesAsync(SteamLibraryState all, int way)
    {
        foreach (var scrolls in (bool[])[true, false])
        {
            var (frames, narrow) = (0, 0);
            var seen = new List<string>();
            using var link = CADisplayLink.Create(() =>
            {
                frames++;
                if (ShownNarrow() is { } found)
                {
                    narrow++;
                    if (seen.Count < 6)
                    {
                        seen.Add($"{frames}: {found}");
                    }
                }
            });
            link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
            for (var round = 0; round < 4; round++)
            {
                if (scrolls)
                {
                    ScrollSlowly(toTheEnd: true);
                    await Task.Delay(700);
                    ScrollSlowly(toTheEnd: false);
                    await Task.Delay(700);
                }
                else
                {
                    Lack(DownloadWait.Wifi, all);
                    await Task.Delay(900);
                    Lack(DownloadWait.None, all);
                    await Task.Delay(900);
                }
            }

            link.Invalidate();
            say($"SUM {s_ways[way]}, {(scrolls ? "scrolled" : "Wi-Fi gone and back")}: narrow in {narrow} of {frames} "
                + $"frames; {string.Join("; ", seen)}");
        }
    }

    private async Task GoAsTheWalkAsync(SteamLibraryState all, int way)
    {
        var (never, atRest) = (0, 0);
        const int Rounds = 8;
        for (var round = 0; round < Rounds; round++)
        {
            if (round % 2 == 0)
            {
                TapTab(FrameTabKind.Library);
                await Task.Delay(300);
                TapTab(FrameTabKind.Downloads);
            }

            Lack(DownloadWait.Wifi, all);
            await ForAWhileAsync(() => DownloadsDiffer(groups: 3));
            Lack(DownloadWait.None, all);
            never += await ForAWhileAsync(() => WaitsDiffer(DownloadWait.None)) ? 0 : 1;
            await Task.Delay(150);
            atRest += IsNarrow() ? 1 : 0;
        }

        say($"SUM {s_ways[way]}, as the walk: its check never passes in {never} of {Rounds}, narrow at rest {atRest}");
    }

    private void ScrollSlowly(bool toTheEnd)
    {
        var list = ListOf(Page()!.View!)!;
        var section = toTheEnd ? list.NumberOfSections() - 1 : 0;
        list.ScrollToItem(
            NSIndexPath.FromRowSection(0, section), UICollectionViewScrollPosition.CenteredVertically, true);
    }

    private static async Task<bool> ForAWhileAsync(Func<string?> differs)
    {
        for (var attempt = 0; attempt < 24; attempt++)
        {
            if (!IsOther(differs))
            {
                return true;
            }

            await Task.Delay(50);
        }

        return false;
    }

    private static bool IsOther(Func<string?> differs)
    {
        try
        {
            return differs() is not null;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    // The first row of the list, which is the download that runs.
    private DownloadCell? First() =>
        ListOf(Page()!.View!)!.CellForItem(NSIndexPath.FromRowSection(0, 0)) as DownloadCell;

    private string Row() => First() is not { } cell ? "no row"
        : ButtonsIn(cell).FirstOrDefault() is not { } button ? $"#{cell.Number} without a button"
        : $"#{cell.Number} {(double)button.Bounds.Width:0} of {Needed(button):0}";

    private bool IsNarrow() => First() is { } cell
        && ButtonsIn(cell).FirstOrDefault() is { } button
        && (double)button.Bounds.Width + 1 < Needed(button);

    private string? ShownNarrow()
    {
        var list = ListOf(Page()!.View!)!;
        foreach (var cell in list.VisibleCells.OfType<DownloadCell>())
        {
            if (ButtonsIn(cell).FirstOrDefault() is { Layer.PresentationLayer: { } layer } button
                && (double)layer.Bounds.Width + 1 < Needed(button))
            {
                return $"#{cell.Number} {cell.Name} {(double)layer.Bounds.Width:0} of {Needed(button):0}";
            }
        }

        return null;
    }

    // What a button of its own needs for the same words.
    private double Needed(UIButton button)
    {
        var text = button.Configuration?.AttributedTitle?.Value ?? string.Empty;
        if (!_wide.TryGetValue(text, out var wide))
        {
            using var other = UIButton.GetButton(TitleRow.Button(text), null);
            wide = Math.Max(Smallest, (double)other.SizeThatFits(new CGSize(0, 0)).Width);
            _wide[text] = wide;
        }

        return wide;
    }
}

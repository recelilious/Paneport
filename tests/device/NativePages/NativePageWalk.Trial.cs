// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// On the test branch alone: how high the bar is with a line under the title that is there from the start, comes
// later, or goes.
internal sealed partial class NativePageWalk
{
    private async Task MeasureTheBarAsync()
    {
        var item = Page()!.NavigationItem;
        var line = item.LargeSubtitle ?? string.Empty;
        await SayTheBarAsync("the start", line);
        await SetTheLineAsync(null, "no line", line);
        await SetTheLineAsync(line, "a late line", line);
        Navigation().NavigationBar.SizeToFit();
        await SayTheBarAsync("a late line, then SizeToFit", line);

        await SetTheLineAsync(null, "no line again", line);
        await SetTheLineAsync(line, "a late line again", line);
        Navigation().View!.SetNeedsLayout();
        Navigation().View!.LayoutIfNeeded();
        await SayTheBarAsync("a late line, then a layout", line);

        await SetTheLineAsync(null, "no line, third time", line);
        await SetTheLineAsync(line, "a late line, third time", line);
        var list = List();
        list.ContentOffset = new CGPoint(list.ContentOffset.X, list.ContentOffset.Y - 60);
        await SayTheBarAsync("a late line, then the list pulled down", line);

        await SetTheLineAsync(null, "no line, fourth time", line);
        await SetTheLineAsync(" ", "a blank line that comes late", line);
        await SetTheLineAsync(line, "a line after the blank one", line);
    }

    private async Task SetTheLineAsync(string? text, string what, string line)
    {
        var item = Page()!.NavigationItem;
        item.Subtitle = text;
        item.LargeSubtitle = text;
        await SayTheBarAsync(what, line);
    }

    private async Task SayTheBarAsync(string what, string line)
    {
        await Task.Delay(1000);
        var bar = Navigation().NavigationBar;
        var list = List();
        var needed = bar.SizeThatFits(new CGSize(bar.Bounds.Width, 1000)).Height;
        var texts = LabelsIn(Navigation().View!)
            .Where(label => label.Text == frame.Shelf.Header || (line.Length > 0 && label.Text == line))
            .Select(label => (label.Text, Place: label.ConvertRectToView(label.Bounds, null), label.Alpha))
            .Select(label => $"{label.Text} {label.Place.Top:0.#}-{label.Place.Bottom:0.#} alpha {label.Alpha:0.##}");
        var bounds = bar.ConvertRectToView(bar.Bounds, null);
        say($"trial: {what}: bar {bounds.Top:0.#}-{bounds.Bottom:0.#}, sized {needed:0.#}, "
            + $"offset {list.ContentOffset.Y:0.#}, inset {list.AdjustedContentInset.Top:0.#}; {string.Join("; ", texts)}");
    }
}

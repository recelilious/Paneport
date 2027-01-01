// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Whether the head of a title's page is as high as its parts need. Nothing here moves the list, because that measures
// its cells again.
internal static class TitleHead
{
    // The height that the cell gives its button at least.
    private const int LowestButton = 54;

    // What is cut off or pressed flat in the head that shows in this view, or null. Also null where none shows.
    public static string? CutIn(UIView view)
    {
        var cut = HeadIn(view) is { } head ? PartsOf(head).FirstOrDefault(IsCut) : null;
        return cut is null ? null
            : cut is UILabel label ? $"\"{label.Text}\" is cut off"
            : $"the button is {cut.Bounds.Height} high";
    }

    private static TitleHeadCell? HeadIn(UIView view) =>
        view.Hidden ? null
            : view as TitleHeadCell ?? view.Subviews.Select(HeadIn).FirstOrDefault(found => found is not null);

    private static IEnumerable<UIView> PartsOf(UIView view) =>
        view.Hidden ? [] : view is UIButton or UILabel ? [view] : view.Subviews.SelectMany(PartsOf);

    private static bool IsCut(UIView part)
    {
        var needed = part is UILabel label
            ? label.SizeThatFits(new CGSize(label.Bounds.Width, nfloat.MaxValue)).Height
            : LowestButton;
        return part.Bounds.Height + 1 < needed;
    }
}

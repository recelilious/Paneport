// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Whether the cells whose parts come and go are as high as what they show, and their buttons as wide as their words.
// A cell that is too low cuts off a text or presses a button flat, one that is too high leaves a gap, and a button that
// is too narrow shows a piece of its words at most. Nothing here moves the list, because that measures its cells again.
internal static class CellSizes
{
    // The first cell in this view that has another size than it needs, or null.
    public static string? WrongIn(UIView view) =>
        CellsIn(view).Select(cell => HeightDiffers(cell) ?? ButtonIsNarrow(cell))
            .FirstOrDefault(difference => difference is not null);

    private static IEnumerable<UICollectionViewListCell> CellsIn(UIView view) =>
        view.Hidden ? []
            : view is TitleHeadCell or DownloadCell or FolderNoteView ? [(UICollectionViewListCell)view]
            : view.Subviews.SelectMany(CellsIn);

    private static string? HeightDiffers(UICollectionViewListCell cell)
    {
        var content = cell.ContentView;
        var needed = content.SystemLayoutSizeFittingSize(
            new CGSize(content.Bounds.Width, 0),
            (float)UILayoutPriority.Required,
            (float)UILayoutPriority.FittingSizeLevel).Height;
        return Math.Abs((double)(cell.Bounds.Height - needed)) <= 1
            ? null
            : $"a {cell.GetType().Name} is {cell.Bounds.Height} high and needs {needed}";
    }

    // The words may be longer than the cell is wide.
    private static string? ButtonIsNarrow(UICollectionViewListCell cell)
    {
        double room = cell.ContentView.LayoutMarginsGuide.LayoutFrame.Width;
        foreach (var button in NativePageWalk.ButtonsIn(cell.ContentView))
        {
            double needed = button.SizeThatFits(CGSize.Empty).Width;
            if (button.Bounds.Width + 1 < Math.Min(needed, room))
            {
                return $"a button of a {cell.GetType().Name} is {button.Bounds.Width} wide and needs {needed}";
            }
        }

        return null;
    }
}

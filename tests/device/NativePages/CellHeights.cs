// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Whether the cells whose parts come and go are as high as what they show. A cell that is too low cuts off a text or
// presses a button flat, and one that is too high leaves a gap. Nothing here moves the list, because that measures its
// cells again.
internal static class CellHeights
{
    // The first cell in this view that has another height than it needs, or null.
    public static string? WrongIn(UIView view) =>
        CellsIn(view).Select(Differs).FirstOrDefault(difference => difference is not null);

    private static IEnumerable<UICollectionViewListCell> CellsIn(UIView view) =>
        view.Hidden ? []
            : view is TitleHeadCell or DownloadCell or FolderNoteView ? [(UICollectionViewListCell)view]
            : view.Subviews.SelectMany(CellsIn);

    private static string? Differs(UICollectionViewListCell cell)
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
}

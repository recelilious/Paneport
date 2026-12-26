// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using UIKit;

namespace Paneport.IOS.Pages;

// The taps and the menus of a list of rows in groups.
internal sealed class RowsListCells(RowsListContents contents) : FollowingCells
{
    public override UIContextMenuConfiguration? GetContextMenuConfiguration(
        UICollectionView collectionView, NSIndexPath[] indexPaths, CGPoint point) =>
        indexPaths is [var indexPath] && contents.MenuAt(indexPath) is { Count: > 0 } menu
            ? UIContextMenuConfiguration.Create(null, null, _ => UIMenu.Create([.. menu.Select(MenuActions.For)]))
            : null;

    protected override bool CanTap(NSIndexPath indexPath) => contents.CommandAt(indexPath)?.CanExecute(null) == true;

    protected override void Tap(NSIndexPath indexPath) => contents.CommandAt(indexPath)?.Run();
}

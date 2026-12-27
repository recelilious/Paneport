// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using UIKit;

namespace Paneport.IOS.Pages;

// The taps, the ticks and the menus of a folder's list.
internal sealed class FolderCells(FolderContents contents) : FollowingCells
{
    public override UIContextMenuConfiguration? GetContextMenuConfiguration(
        UICollectionView collectionView, NSIndexPath[] indexPaths, CGPoint point)
    {
        if (collectionView.Editing || indexPaths is not [var indexPath]
            || contents.At(indexPath)?.Menu is not { Count: > 0 } menu)
        {
            return null;
        }

        return UIContextMenuConfiguration.Create(null, null, _ => MenuActions.Sections(menu));
    }

    // While the list is edited, a row stays selected for as long as it is ticked.
    public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        if (collectionView.Editing)
        {
            Tap(indexPath);
        }
        else
        {
            base.ItemSelected(collectionView, indexPath);
        }
    }

    public override void ItemDeselected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        if (collectionView.Editing)
        {
            Tap(indexPath);
        }
    }

    protected override bool CanTap(NSIndexPath indexPath) => contents.At(indexPath) is not null;

    protected override void Tap(NSIndexPath indexPath) => contents.At(indexPath)?.OpenCommand.Run();
}

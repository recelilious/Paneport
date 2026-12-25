// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The delegate of the title's page: taps, and which cells are displayed, so that only those follow.
internal sealed class TitlePageCells(
    TitlePageViewModel model, UICollectionViewDiffableDataSource<NSString, NSString> source)
    : UICollectionViewDelegate
{
    private readonly HashSet<FollowingCell> _displayed = [];
    private bool _listening;

    // Only the row that takes the own values away is tapped as a whole.
    public override bool ShouldHighlightItem(UICollectionView collectionView, NSIndexPath indexPath) =>
        source.GetItemIdentifier(indexPath)?.ToString() == TitlePageContents.ResetItem;

    public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        collectionView.DeselectItem(indexPath, true);
        if (source.GetItemIdentifier(indexPath)?.ToString() == TitlePageContents.ResetItem)
        {
            model.Settings?.ResetCommand.Run();
        }
    }

    public override void WillDisplayCell(
        UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
    {
        if (cell is FollowingCell following)
        {
            _displayed.Add(following);
            if (_listening)
            {
                following.Listen();
            }
        }
    }

    public override void CellDisplayingEnded(
        UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
    {
        if (cell is FollowingCell following)
        {
            _displayed.Remove(following);
            following.Rest();
        }
    }

    public void ListenAll()
    {
        _listening = true;
        foreach (var cell in _displayed)
        {
            cell.Listen();
        }
    }

    public void RestAll()
    {
        _listening = false;
        foreach (var cell in _displayed)
        {
            cell.Rest();
        }
    }

    public void Redraw()
    {
        foreach (var cell in _displayed)
        {
            cell.Redraw();
        }
    }
}

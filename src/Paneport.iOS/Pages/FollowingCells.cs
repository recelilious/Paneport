// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using UIKit;

namespace Paneport.IOS.Pages;

// The delegate of a list whose cells follow what they show: which of them are displayed, so that only those follow,
// and the taps on the rows.
internal abstract class FollowingCells : UICollectionViewDelegate
{
    private readonly HashSet<FollowingCell> _displayed = [];
    private bool _listening;

    public override bool ShouldHighlightItem(UICollectionView collectionView, NSIndexPath indexPath) =>
        CanTap(indexPath);

    public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        // A row never stays selected.
        collectionView.DeselectItem(indexPath, true);
        if (CanTap(indexPath))
        {
            Tap(indexPath);
        }
    }

    public override void WillDisplayCell(
        UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
    {
        if (cell is FollowingCell following)
        {
            _displayed.Add(following);
            if (cell is TitleHeadCell)
            {
                HeadTrace.Note("displayed");
                var once = HeadTrace.BeforeItShows;
                HeadTrace.BeforeItShows = null;
                HeadTrace.Run(once);
            }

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

    protected abstract bool CanTap(NSIndexPath indexPath);

    protected abstract void Tap(NSIndexPath indexPath);
}

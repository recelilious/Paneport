// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The collection view of the shelf and of the search: rows in groups, as a list or as covers.
internal sealed class ShelfList : UICollectionView
{
    private readonly ShelfListContents _contents;
    private readonly UICollectionViewDiffableDataSource<NSString, NSString> _source;
    private readonly ShelfRowCells _cells;

    // Where the list stands while it has to stay at its top.
    private nfloat? _top;

    public ShelfList(bool headers, bool menus)
        : this(new ShelfListContents(headers), menus)
    {
    }

    private ShelfList(ShelfListContents contents, bool menus)
        : base(CGRect.Empty, new UICollectionViewCompositionalLayout(contents.CreateSection))
    {
        _contents = contents;
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        BackgroundColor = UIColor.SystemGroupedBackground;
        RegisterClassForCell(typeof(ShelfListCell), ShelfListContents.ListCell);
        RegisterClassForCell(typeof(ShelfCoverCell), ShelfListContents.CoverCell);
        RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Header, ShelfListContents.Header);
        RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Footer, ShelfListContents.Footer);
        _source = new UICollectionViewDiffableDataSource<NSString, NSString>(this, contents.CreateCell)
        {
            SupplementaryViewProvider = contents.CreateSupplement,
        };
        _cells = new ShelfRowCells(contents, _source, menus);
        Delegate = _cells;
    }

    private bool IsAtTop => ContentOffset.Y <= -AdjustedContentInset.Top + 1;

    // The bar above takes another height soon. UIKit leaves the rows where they are then, so a list at its top has to
    // follow.
    public void StayAtTop() => _top = IsAtTop ? -AdjustedContentInset.Top : null;

    public override void AdjustedContentInsetDidChange()
    {
        base.AdjustedContentInsetDidChange();
        if (_top is not { } before)
        {
            return;
        }

        // Whatever else moved the list ends this: a finger, VoiceOver, or a jump to a row.
        if (Tracking || Decelerating || ContentOffset.Y > before + 1)
        {
            _top = null;
            return;
        }

        var top = -AdjustedContentInset.Top;
        _top = top;
        if (ContentOffset.Y > top + 1)
        {
            ContentOffset = new CGPoint(ContentOffset.X, top);
        }
    }

    public void Appear() => _cells.ListenAll();

    public void Disappear() => _cells.RestAll();

    public void SetGroups(IReadOnlyList<ShelfGroup> groups, bool animated)
    {
        var snapshot = new NSDiffableDataSourceSnapshot<NSString, NSString>();
        _contents.Groups = groups;
        _contents.Rows.Clear();
        foreach (var group in groups)
        {
            var section = new NSString(group.Title);
            snapshot.AppendSections([section]);
            var identifiers = new NSString[group.Rows.Count];
            for (var index = 0; index < identifiers.Length; index++)
            {
                var row = group.Rows[index];
                var identifier = row.Id.ToString();
                _contents.Rows[identifier] = row;
                identifiers[index] = new NSString(identifier);
            }

            snapshot.AppendItems(identifiers, section);
        }

        _source.ApplySnapshot(snapshot, animated);
        _cells.Renew();

        // Which section is the last one, and so has the footer, may have changed.
        if (_contents.Trouble.Length > 0)
        {
            CollectionViewLayout.InvalidateLayout();
        }
    }

    // The cells of the two views differ, so all are made anew, and what was at the top stays there.
    public void SetCovers(bool covers)
    {
        if (covers == _contents.Covers)
        {
            return;
        }

        var top = TopItem();
        _cells.Forget();
        _contents.Covers = covers;
        CollectionViewLayout.InvalidateLayout();
        _source.ApplySnapshotUsingReloadData(_source.Snapshot);
        if (top is not null && _source.GetIndexPath(top) is { } path)
        {
            LayoutIfNeeded();
            ScrollToItem(path, UICollectionViewScrollPosition.Top, false);
        }
    }

    public void SetTrouble(string trouble)
    {
        if (trouble == _contents.Trouble)
        {
            return;
        }

        var had = _contents.Trouble.Length > 0;
        _contents.Trouble = trouble;
        foreach (var view in GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Footer))
        {
            _contents.DrawTrouble((UICollectionViewListCell)view);
        }

        if (had != trouble.Length > 0)
        {
            CollectionViewLayout.InvalidateLayout();
        }
    }

    // The fonts of the buttons and the sizes around them are set when a cell is drawn.
    public void TextSizeChanged()
    {
        _cells.Redraw();
        CollectionViewLayout.InvalidateLayout();
    }

    // The first item that shows, or null while the list is at its top, where it stays by itself.
    private NSString? TopItem()
    {
        if (IsAtTop)
        {
            return null;
        }

        var first = IndexPathsForVisibleItems.OrderBy(path => path.Section).ThenBy(path => path.Row).FirstOrDefault();
        return first is null ? null : _source.GetItemIdentifier(first);
    }
}

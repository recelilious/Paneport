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
        RegisterClassForCell(typeof(ShelfTallCell), ShelfListContents.TallCell);
        RegisterClassForCell(typeof(ShelfCoverCell), ShelfListContents.CoverCell);
        RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Header, ShelfListContents.Header);
        RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Footer, ShelfListContents.Footer);
        RegisterClassForSupplementaryView(
            typeof(LastRunView), new NSString(LastRunView.Kind), LastRunView.Kind);
        _source = new UICollectionViewDiffableDataSource<NSString, NSString>(this, contents.CreateCell)
        {
            SupplementaryViewProvider = contents.CreateSupplement,
        };
        _cells = new ShelfRowCells(contents, _source, menus);
        Delegate = _cells;
    }

    // iOS's own margin for this phone, which the cards of a grouped list have by themselves. The covers and the line
    // about the last run take it too.
    public void SetMargin(nfloat margin)
    {
        if (DirectionalLayoutMargins.Leading != margin || _contents.Margin != margin)
        {
            _contents.Margin = margin;
            DirectionalLayoutMargins = new NSDirectionalEdgeInsets(0, margin, 0, margin);
            CollectionViewLayout.InvalidateLayout();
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

        MakeCellsAnew(() => _contents.Covers = covers);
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

    public void SetLastRun(LastRunViewModel? run)
    {
        if (ReferenceEquals(run, _contents.LastRun))
        {
            return;
        }

        var stays = Window is not null && IsAtTheTop;
        _contents.LastRun = run;
        ((UICollectionViewCompositionalLayout)CollectionViewLayout).Configuration = _contents.CreateConfiguration();

        // UIKit keeps the rows in their place when something comes above them. A list that was at its top is then a
        // little below it, and its title stands beside the buttons of the bar.
        if (stays)
        {
            LayoutIfNeeded();
            ContentOffset = new CGPoint(ContentOffset.X, -AdjustedContentInset.Top);
        }
    }

    // The fonts of the buttons and the sizes around them are set when a cell is drawn.
    public void TextSizeChanged()
    {
        // The largest texts have rows of another class.
        var largest = Styles.HasLargestTexts;
        if (largest != _contents.LargestTexts)
        {
            MakeCellsAnew(() => _contents.LargestTexts = largest);
        }
        else
        {
            _cells.Redraw();
        }

        LastRunLine()?.Draw();
        CollectionViewLayout.InvalidateLayout();
    }

    // The line about the last run while it is on the screen.
    public LastRunView? LastRunLine()
    {
        using var kind = new NSString(LastRunView.Kind);
        return GetVisibleSupplementaryViews(kind).OfType<LastRunView>().FirstOrDefault();
    }

    private void MakeCellsAnew(Action change)
    {
        var top = TopItem();
        _cells.Forget();
        change();
        CollectionViewLayout.InvalidateLayout();
        _source.ApplySnapshotUsingReloadData(_source.Snapshot);
        if (top is not null && _source.GetIndexPath(top) is { } path)
        {
            LayoutIfNeeded();
            ScrollToItem(path, UICollectionViewScrollPosition.Top, false);
        }
    }

    private bool IsAtTheTop => ContentOffset.Y <= -AdjustedContentInset.Top + 1;

    // The first item that shows, or null while the list is at its top, where it stays by itself.
    private NSString? TopItem()
    {
        if (IsAtTheTop)
        {
            return null;
        }

        var first = IndexPathsForVisibleItems.OrderBy(path => path.Section).ThenBy(path => path.Row).FirstOrDefault();
        return first is null ? null : _source.GetItemIdentifier(first);
    }
}

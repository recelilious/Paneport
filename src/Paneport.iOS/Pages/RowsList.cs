// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using UIKit;

namespace Paneport.IOS.Pages;

// The collection view of a page whose rows stand in groups, each row in a cell that follows it.
internal sealed class RowsList : UICollectionView
{
    private readonly RowsListContents _contents;
    private readonly UICollectionViewDiffableDataSource<NSString, NSString> _source;
    private readonly RowsListCells _cells;

    public RowsList()
        : this(new RowsListContents())
    {
    }

    private RowsList(RowsListContents contents)
        : base(CGRect.Empty, new UICollectionViewCompositionalLayout(contents.CreateSection))
    {
        _contents = contents;
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        BackgroundColor = UIColor.SystemGroupedBackground;

        // The bar of a download and the second line of a row come and go, and the row grows and shrinks with them.
        SelfSizingInvalidation = UICollectionViewSelfSizingInvalidation.EnabledIncludingConstraints;
        RowsListContents.Register(this);
        _source = new UICollectionViewDiffableDataSource<NSString, NSString>(this, contents.CreateCell)
        {
            SupplementaryViewProvider = contents.CreateSupplement,
        };
        _cells = new RowsListCells(contents);
        Delegate = _cells;
    }

    public void Appear() => _cells.ListenAll();

    public void Disappear() => _cells.RestAll();

    // It can go to its end when the new rows are there.
    public void SetGroups(IReadOnlyList<ListGroup> groups, bool animated, bool toTheEnd = false)
    {
        _source.ApplySnapshot(_contents.Take(groups), animated, toTheEnd ? ScrollToTheEnd : null);
        _contents.ForgetGoneRows();
        _contents.DrawTexts(this);

        // Which groups have a header or a footer, and how high those are, may have changed.
        CollectionViewLayout.InvalidateLayout();
    }

    // The fonts of the buttons and the sizes around them are set when a cell is drawn.
    public void TextSizeChanged()
    {
        _cells.Redraw();
        CollectionViewLayout.InvalidateLayout();
    }

    private void ScrollToTheEnd()
    {
        var section = NumberOfSections() - 1;
        if (section >= 0 && NumberOfItemsInSection(section) is > 0 and var rows)
        {
            ScrollToItem(NSIndexPath.FromItemSection(rows - 1, section), UICollectionViewScrollPosition.Bottom, true);
        }
    }
}

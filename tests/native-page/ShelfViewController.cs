// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.NativePage;

internal sealed class ShelfViewController : UIViewController
{
    private readonly bool _scrolled;
    private readonly ShelfSource _source;
    private UICollectionView? _list;

    public ShelfViewController(bool scrolled)
    {
        _scrolled = scrolled;
        _source = new ShelfSource(scrolled);

        NavigationItem.Title = Texts.Get("tab.shelf");
        NavigationItem.LargeTitle = Texts.Get("tab.shelf");
        NavigationItem.Subtitle = Texts.Get("shelf.ready");
        NavigationItem.LargeSubtitle = Texts.Get("shelf.ready");

        var add = UIMenu.Create(new UIMenuElement[]
        {
            Styles.MenuItem(Texts.Get("add.steam")),
            Styles.MenuItem(Texts.Get("add.file")),
        });
        var list = Styles.MenuItem(Texts.Get("view.list"));
        list.State = UIMenuElementState.On;
        var view = UIMenu.Create(new UIMenuElement[] { list, Styles.MenuItem(Texts.Get("view.covers")) });

        // The first button is the rightmost one.
        NavigationItem.RightBarButtonItems = new[]
        {
            new UIBarButtonItem(UIImage.GetSystemImage("ellipsis"), view),
            new UIBarButtonItem(UIImage.GetSystemImage("plus"), add),
        };
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var configuration = new UICollectionLayoutListConfiguration(UICollectionLayoutListAppearance.InsetGrouped)
        {
            HeaderMode = UICollectionLayoutListHeaderMode.Supplementary,
        };
        var list = new UICollectionView(View!.Bounds, UICollectionViewCompositionalLayout.GetLayout(configuration))
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            BackgroundColor = UIColor.SystemGroupedBackground,
        };
        ShelfSource.Register(list);
        list.DataSource = _source;
        View!.AddSubview(list);
        _list = list;
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        if (_scrolled && _list is { } list)
        {
            list.LayoutIfNeeded();
            var offset = list.ContentOffset;
            list.SetContentOffset(new CGPoint(offset.X, offset.Y + 220), false);
        }

        PageSignal.Appeared(_scrolled ? "scrolled" : "shelf", this);
    }
}

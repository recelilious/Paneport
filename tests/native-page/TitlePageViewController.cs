// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.NativePage;

internal sealed class TitlePageViewController : UIViewController
{
    private readonly TitleSource _source;

    public TitlePageViewController(SampleProgram program)
    {
        _source = new TitleSource(program);
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;

        var change = Styles.MenuItem(Texts.Get("title.change"), "pencil");
        var delete = Styles.MenuItem(Texts.Get("title.delete"), "trash");
        delete.Attributes = UIMenuElementAttributes.Destructive;
        var menu = UIMenu.Create(new UIMenuElement[] { change, delete });
        NavigationItem.RightBarButtonItems = new[]
        {
            new UIBarButtonItem(UIImage.GetSystemImage("ellipsis"), menu),
        };
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();

        // The top part has neither a header nor a footer, so each section has its own configuration.
        var layout = new UICollectionViewCompositionalLayout((section, environment) =>
        {
            var configuration = new UICollectionLayoutListConfiguration(
                UICollectionLayoutListAppearance.InsetGrouped)
            {
                HeaderMode = section == 0
                    ? UICollectionLayoutListHeaderMode.None
                    : UICollectionLayoutListHeaderMode.Supplementary,
                FooterMode = section == 1
                    ? UICollectionLayoutListFooterMode.Supplementary
                    : UICollectionLayoutListFooterMode.None,
                ShowsSeparators = section != 0,
            };
            var part = NSCollectionLayoutSection.GetSection(configuration, environment);
            if (section == 0)
            {
                // The list leaves room for a header above its first section, which this one does not have.
                var insets = part.ContentInsets;
                part.ContentInsets = new NSDirectionalEdgeInsets(8, insets.Leading, insets.Bottom, insets.Trailing);
            }

            return part;
        });
        var list = new UICollectionView(View!.Bounds, layout)
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            BackgroundColor = UIColor.SystemGroupedBackground,
        };
        TitleSource.Register(list);
        list.DataSource = _source;
        View!.AddSubview(list);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        TabBarController?.SetBottomAccessory(null, false);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        PageSignal.Appeared("title", this);
    }
}

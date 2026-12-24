// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using UIKit;

namespace Paneport.NativePage;

internal sealed class ShelfSource : UICollectionViewDataSource
{
    private const string RowId = "row";
    private const string HeaderId = "header";

    private readonly SampleProgram[][] _sections;

    public ShelfSource(bool scrolled)
    {
        var waiting = new[] { SampleProgram.Garden, SampleProgram.Moon, SampleProgram.Salt };
        _sections = new[]
        {
            new[] { SampleProgram.Fog, SampleProgram.Copper, SampleProgram.Dough, SampleProgram.Well },
            // Three times over in the scrolled picture, so that there is enough to scroll.
            scrolled ? waiting.Concat(waiting).Concat(waiting).ToArray() : waiting,
        };
    }

    public static void Register(UICollectionView list)
    {
        list.RegisterClassForCell(typeof(UICollectionViewListCell), RowId);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Header, HeaderId);
    }

    public override nint NumberOfSections(UICollectionView collectionView) => _sections.Length;

    public override nint GetItemsCount(UICollectionView collectionView, nint section) => _sections[(int)section].Length;

    public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
    {
        var cell = (UICollectionViewListCell)collectionView.DequeueReusableCell(RowId, indexPath);
        var program = _sections[(int)indexPath.Section][(int)indexPath.Row];

        var content = UIListContentConfiguration.SubtitleCellConfiguration;
        content.Text = program.Name;
        content.TextProperties.Font = Styles.Font(UIFontTextStyle.Headline);
        content.TextProperties.AdjustsFontForContentSizeCategory = true;
        content.SecondaryText = program.Note;
        content.SecondaryTextProperties.Font = Styles.Font(UIFontTextStyle.Subheadline);
        content.SecondaryTextProperties.Color = UIColor.SecondaryLabel;
        content.SecondaryTextProperties.AdjustsFontForContentSizeCategory = true;
        content.Image = PlainCover.Draw(program, 46, 56);
        content.ImageProperties.CornerRadius = 8;
        content.ImageProperties.ReservedLayoutSize = new CGSize(46, 56);
        content.ImageProperties.MaximumSize = new CGSize(46, 56);
        var margins = content.DirectionalLayoutMargins;
        content.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(10, margins.Leading, 10, margins.Trailing);
        cell.ContentConfiguration = content;

        cell.Accessories = new UICellAccessory[] { Accessory(program.Action) };
        return cell;
    }

    public override UICollectionReusableView GetViewForSupplementaryElement(
        UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath)
    {
        var header = (UICollectionViewListCell)collectionView.DequeueReusableSupplementaryView(
            elementKind, HeaderId, indexPath);
        var content = UIListContentConfiguration.HeaderConfiguration;
        content.Text = Texts.Get((int)indexPath.Section == 0 ? "shelf.here" : "shelf.waiting");
        header.ContentConfiguration = content;
        return header;
    }

    private static UICellAccessoryCustomView Accessory(ProgramAction action)
    {
        if (action == ProgramAction.Downloading)
        {
            var percent = new UILabel
            {
                Text = "62%",
                Font = Styles.Font(UIFontTextStyle.Subheadline),
                TextColor = UIColor.SecondaryLabel,
                TextAlignment = UITextAlignment.Right,
                AdjustsFontForContentSizeCategory = true,
            };
            return Styles.Trailing(percent, 0);
        }

        var key = action switch
        {
            ProgramAction.Start => "action.start",
            ProgramAction.Update => "action.update",
            _ => "action.get",
        };
        var configuration = UIButtonConfiguration.GrayButtonConfiguration;
        configuration.AttributedTitle = Styles.ButtonTitle(Texts.Get(key), Styles.Bold(UIFontTextStyle.Subheadline));
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        // The capsule is drawn smaller than the 44 pt that can be touched.
        var background = configuration.Background;
        background.BackgroundInsets = new NSDirectionalEdgeInsets(5, 0, 5, 0);
        configuration.Background = background;
        return Styles.Trailing(UIButton.GetButton(configuration, null), 44);
    }
}

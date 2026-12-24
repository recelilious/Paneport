// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using UIKit;

namespace Paneport.NativePage;

// The title's page: the top part, the program's settings and its files.
internal sealed class TitleSource : UICollectionViewDataSource
{
    private const string TopId = "top";
    private const string RowId = "row";
    private const string HeaderId = "header";
    private const string FooterId = "footer";

    private readonly SampleProgram _program;

    public TitleSource(SampleProgram program)
    {
        _program = program;
    }

    public static void Register(UICollectionView list)
    {
        list.RegisterClassForCell(typeof(UICollectionViewListCell), TopId);
        list.RegisterClassForCell(typeof(UICollectionViewListCell), RowId);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Header, HeaderId);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Footer, FooterId);
    }

    public override nint NumberOfSections(UICollectionView collectionView) => 3;

    public override nint GetItemsCount(UICollectionView collectionView, nint section) => section == 1 ? 5 : 1;

    public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
    {
        var section = (int)indexPath.Section;
        var cell = (UICollectionViewListCell)collectionView.DequeueReusableCell(
            section == 0 ? TopId : RowId, indexPath);
        if (section == 0)
        {
            cell.BackgroundConfiguration = UIBackgroundConfiguration.ClearConfiguration;
            if (cell.ContentView.Subviews.Length == 0)
            {
                TitleTop.Fill(cell.ContentView, _program);
            }

            return cell;
        }

        if (section == 2)
        {
            SetRow(cell, "title.folder", new UICellAccessory[] { new UICellAccessoryDisclosureIndicator() });
            return cell;
        }

        switch ((int)indexPath.Row)
        {
            case 0:
                SetRow(cell, "setting.resolution", new UICellAccessory[]
                {
                    PopUp(new[] { "100%", Percent(75), Percent(50) }, 0),
                });
                break;
            case 1:
                SetRow(cell, "setting.framerate", new UICellAccessory[]
                {
                    OwnMark(),
                    PopUp(new[] { Texts.Get("framerate.none"), "60", "40", "30" }, 1),
                });
                break;
            case 2:
                SetRow(cell, "setting.display", new UICellAccessory[]
                {
                    PopUp(new[] { Texts.Get("display.full"), Texts.Get("display.side") }, 0),
                });
                break;
            case 3:
                SetRow(cell, "setting.controls", new UICellAccessory[]
                {
                    PopUp(
                        new[]
                        {
                            Texts.Get("controls.auto"),
                            Texts.Get("controls.screen"),
                            Texts.Get("controls.pad"),
                            Texts.Get("controls.touch"),
                        },
                        0),
                });
                break;
            default:
                SetRow(cell, "setting.advanced", new UICellAccessory[] { new UICellAccessoryDisclosureIndicator() });
                break;
        }

        return cell;
    }

    public override UICollectionReusableView GetViewForSupplementaryElement(
        UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath)
    {
        var footer = elementKind.Equals(UICollectionElementKindSectionKey.Footer);
        var view = (UICollectionViewListCell)collectionView.DequeueReusableSupplementaryView(
            elementKind, footer ? FooterId : HeaderId, indexPath);
        var content = footer
            ? UIListContentConfiguration.FooterConfiguration
            : UIListContentConfiguration.HeaderConfiguration;
        var key = footer ? "title.footer" : (int)indexPath.Section == 1 ? "title.settings" : "title.files";
        content.Text = Texts.Get(key);
        view.ContentConfiguration = content;
        return view;
    }

    private static string Percent(int value) => $"{value}%";

    private static void SetRow(UICollectionViewListCell cell, string key, UICellAccessory[] accessories)
    {
        var content = UIListContentConfiguration.ValueCellConfiguration;
        content.Text = Texts.Get(key);
        cell.ContentConfiguration = content;
        cell.Accessories = accessories;
    }

    private static UICellAccessoryCustomView PopUp(string[] titles, int selected)
    {
        var actions = titles.Select(title => Styles.MenuItem(title)).ToArray();
        actions[selected].State = UIMenuElementState.On;
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.Title = titles[selected];
        configuration.BaseForegroundColor = UIColor.SecondaryLabel;
        // No inset at the end, so that the arrows stand under the other rows' marks.
        configuration.ContentInsets = new NSDirectionalEdgeInsets(8, 8, 8, 0);
        var button = UIButton.GetButton(configuration, null);
        button.Menu = UIMenu.Create(actions);
        button.ShowsMenuAsPrimaryAction = true;
        button.ChangesSelectionAsPrimaryAction = true;
        return Styles.Trailing(button, 44);
    }

    private static UICellAccessoryCustomView OwnMark()
    {
        var mark = new UILabel
        {
            Text = Texts.Get("setting.own"),
            Font = Styles.Font(UIFontTextStyle.Caption1),
            TextColor = UIColor.SecondaryLabel,
            TextAlignment = UITextAlignment.Center,
            BackgroundColor = UIColor.TertiarySystemFill,
            ClipsToBounds = true,
        };
        mark.SizeToFit();
        var height = mark.Frame.Height + 6;
        var width = mark.Frame.Width + 16;
        mark.Frame = new CoreGraphics.CGRect(0, (44 - height) / 2, width, height);
        mark.Layer.CornerRadius = height / 2;

        // As tall as the button beside it, so that both have the same middle.
        var place = new UIView(new CoreGraphics.CGRect(0, 0, width, 44));
        place.AddSubview(mark);
        return new UICellAccessoryCustomView(place, UICellAccessoryPlacement.Trailing) { MaintainsFixedSize = true };
    }
}

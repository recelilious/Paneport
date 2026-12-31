// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Foundation;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What a list of rows in groups holds, and how UIKit gets its sections, cells and headers. UIKit keeps the functions
// that it is given here, so they reach this object and never the page, which they would otherwise keep alive.
internal sealed class RowsListContents
{
    private const string Header = "header";
    private const string Footer = "footer";

    private readonly Dictionary<INotifyPropertyChanged, string> _names = [];
    private readonly Dictionary<string, INotifyPropertyChanged> _rows = [];
    private IReadOnlyList<ListGroup> _groups = [];
    private int _named;

    public static void Register(UICollectionView list)
    {
        list.RegisterClassForCell(typeof(ChoiceCell), nameof(ChoiceRowViewModel));
        list.RegisterClassForCell(typeof(DownloadCell), nameof(DownloadItemViewModel));
        list.RegisterClassForCell(typeof(HeatCurveCell), nameof(HeatCurveRowViewModel));
        list.RegisterClassForCell(typeof(InputCheckTextCell), nameof(InputCheckTextRow));
        list.RegisterClassForCell(typeof(PadCell), nameof(InputCheckPadViewModel));
        list.RegisterClassForCell(typeof(PlainRowCell), nameof(PlainRowViewModel));
        list.RegisterClassForCell(typeof(PresetCardCell), nameof(PresetCardViewModel));
        list.RegisterClassForCell(typeof(PresetCell), nameof(PresetRowViewModel));
        list.RegisterClassForCell(typeof(SettingCell), nameof(SettingRowViewModel));
        list.RegisterClassForCell(typeof(StepperCell), nameof(StepperRowViewModel));
        list.RegisterClassForCell(typeof(SwitchCell), nameof(SwitchRowViewModel));
        list.RegisterClassForCell(typeof(TouchCell), nameof(InputCheckTouchRow));
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Header, Header);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Footer, Footer);
    }

    // Takes the groups, and gives each row a name that it keeps for as long as it is in one of them, so that a row
    // that goes to another group moves there.
    public NSDiffableDataSourceSnapshot<NSString, NSString> Take(IReadOnlyList<ListGroup> groups)
    {
        _groups = groups;
        var snapshot = new NSDiffableDataSourceSnapshot<NSString, NSString>();
        foreach (var group in groups)
        {
            var section = new NSString(group.Key);
            snapshot.AppendSections([section]);
            snapshot.AppendItems([.. group.Rows.Select(row => new NSString(NameOf(row)))], section);
        }

        return snapshot;
    }

    // For once UIKit has the snapshot: until then it can ask for the cell of a row that is gone, also while it takes
    // the snapshot, when a layout is still pending.
    public void ForgetGoneRows()
    {
        var gone = _names.Keys.ToHashSet();
        foreach (var group in _groups)
        {
            gone.ExceptWith(group.Rows);
        }

        foreach (var row in gone)
        {
            _names.Remove(row, out var name);
            _rows.Remove(name!);
        }
    }

    public INotifyPropertyChanged? RowAt(NSIndexPath path) =>
        path.Section < _groups.Count && path.Row < _groups[(int)path.Section].Rows.Count
            ? _groups[(int)path.Section].Rows[(int)path.Row]
            : null;

    public ICommand? CommandAt(NSIndexPath path) => RowAt(path) switch
    {
        PlainRowViewModel row => row.Command,
        DownloadItemViewModel download => download.OpenCommand,
        PresetCardViewModel card => card.Open,
        PresetRowViewModel preset => preset.Choose,
        _ => null,
    };

    public UIMenu? MenuAt(NSIndexPath path) => RowAt(path) switch
    {
        DownloadItemViewModel { Menu: { Count: > 0 } menu } => MenuActions.Sections([menu]),
        PresetRowViewModel preset => MenuActions.Sections(preset.Menu),
        _ => null,
    };

    public UICollectionViewCell CreateCell(UICollectionView collection, NSIndexPath indexPath, NSObject identifier)
    {
        var row = _rows[identifier.ToString()!];
        var cell = (UICollectionViewCell)collection.DequeueReusableCell(row.GetType().Name, indexPath);
        switch (row)
        {
            case ChoiceRowViewModel choice:
                ((ChoiceCell)cell).Show(choice);
                break;
            case DownloadItemViewModel download:
                ((DownloadCell)cell).Show(download);
                break;
            case HeatCurveRowViewModel curve:
                ((HeatCurveCell)cell).Show(curve);
                break;
            case InputCheckPadViewModel pad:
                ((PadCell)cell).Show(pad);
                break;
            case InputCheckTextRow text:
                ((InputCheckTextCell)cell).Show(text);
                break;
            case InputCheckTouchRow touch:
                ((TouchCell)cell).Show(touch);
                break;
            case PlainRowViewModel plain:
                ((PlainRowCell)cell).Show(plain);
                break;
            case PresetCardViewModel card:
                ((PresetCardCell)cell).Show(card);
                break;
            case PresetRowViewModel preset:
                ((PresetCell)cell).Show(preset);
                break;
            case SettingRowViewModel setting:
                ((SettingCell)cell).Show(setting);
                break;
            case StepperRowViewModel stepper:
                ((StepperCell)cell).Show(stepper);
                break;
            case SwitchRowViewModel onOff:
                ((SwitchCell)cell).Show(onOff);
                break;
        }

        return cell;
    }

    public UICollectionReusableView CreateSupplement(UICollectionView collection, string kind, NSIndexPath indexPath)
    {
        using var key = new NSString(kind);
        var isHeader = kind == UICollectionElementKindSectionKey.Header.ToString();
        var view = (UICollectionViewListCell)collection.DequeueReusableSupplementaryView(
            key, isHeader ? Header : Footer, indexPath);
        Draw(view, (int)indexPath.Section, isHeader);
        return view;
    }

    // The headers and footers that are on the screen say what the groups say now.
    public void DrawTexts(UICollectionView list)
    {
        for (var section = 0; section < _groups.Count; section++)
        {
            using var path = NSIndexPath.FromItemSection(0, section);
            foreach (var isHeader in (bool[])[true, false])
            {
                var kind = isHeader
                    ? UICollectionElementKindSectionKey.Header
                    : UICollectionElementKindSectionKey.Footer;
                if (list.GetSupplementaryView(kind, path) is UICollectionViewListCell view)
                {
                    Draw(view, section, isHeader);
                }
            }
        }
    }

    public NSCollectionLayoutSection CreateSection(nint index, INSCollectionLayoutEnvironment environment)
    {
        var group = index < _groups.Count ? _groups[(int)index] : null;
        var hasHeader = group is { Header.Length: > 0 };
        var list = new UICollectionLayoutListConfiguration(UICollectionLayoutListAppearance.InsetGrouped)
        {
            HeaderMode = hasHeader
                ? UICollectionLayoutListHeaderMode.Supplementary
                : UICollectionLayoutListHeaderMode.None,
            FooterMode = group is { Footer.Length: > 0 }
                ? UICollectionLayoutListFooterMode.Supplementary
                : UICollectionLayoutListFooterMode.None,
            BackgroundColor = UIColor.SystemGroupedBackground,
            TrailingSwipeActionsConfigurationProvider = SwipesAt,
        };
        var section = NSCollectionLayoutSection.GetSection(list, environment);
        if (index == 0 && !hasHeader)
        {
            // A first section without a header would stand too far below the bar.
            var insets = section.ContentInsets;
            section.ContentInsets = new NSDirectionalEdgeInsets(
                16, insets.Leading, insets.Bottom, insets.Trailing);
        }

        return section;
    }

    // The entries of a download's menu once more, with the last one at the edge. None runs from a long swipe alone.
    private UISwipeActionsConfiguration? SwipesAt(NSIndexPath indexPath)
    {
        if (RowAt(indexPath) is not DownloadItemViewModel { Menu: { Count: > 0 } menu })
        {
            return null;
        }

        var swipes = UISwipeActionsConfiguration.FromActions([.. menu.Reverse().Select(SwipeFor)]);
        swipes.PerformsFirstActionWithFullSwipe = false;
        return swipes;
    }

    // Not iOS's destructive style, which takes the row away at once: cancelling asks first.
    private static UIContextualAction SwipeFor(ShelfMenuItem item)
    {
        var action = UIContextualAction.FromContextualActionStyle(
            UIContextualActionStyle.Normal,
            item.Text,
            (_, _, done) =>
            {
                item.Command.Run();
                done(true);
            });
        if (item.IsDestructive)
        {
            action.BackgroundColor = UIColor.SystemRed;
        }

        return action;
    }

    private void Draw(UICollectionViewListCell view, int section, bool isHeader)
    {
        if (section >= _groups.Count)
        {
            return;
        }

        var content = isHeader
            ? UIListContentConfiguration.HeaderConfiguration
            : UIListContentConfiguration.FooterConfiguration;
        content.Text = isHeader ? _groups[section].Header : _groups[section].Footer;
        view.ContentConfiguration = content;
    }

    private string NameOf(INotifyPropertyChanged row)
    {
        if (!_names.TryGetValue(row, out var name))
        {
            name = (++_named).ToString(CultureInfo.InvariantCulture);
            _names[row] = name;
            _rows[name] = row;
        }

        return name;
    }
}

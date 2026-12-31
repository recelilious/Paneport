// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the title's page holds, and how UIKit gets its sections, cells and headers. UIKit keeps the functions
// that it is given here, so they reach this object and never the page, which they would otherwise keep alive.
// It is an NSObject so that it may own UIKit objects.
internal sealed class TitlePageContents : NSObject
{
    public const string HeadSection = "head";
    public const string SettingsSection = "settings";
    public const string PresetsSection = "presets";
    public const string AdvancedSection = "advanced";
    public const string ResetSection = "reset";
    public const string ProgramSection = "program";
    public const string FactsSection = "facts";
    public const string HeadItem = "head";
    public const string ResetItem = "reset";
    public const string ProgramItem = "choose";
    public const string DeclareItem = "declare";
    public const string SettingItem = "setting";
    public const string PresetsItem = "presets";
    public const string AdvancedItem = "advanced";
    public const string FactItem = "fact ";

    private const string HeadCell = "head";
    private const string SettingsCell = "setting";
    private const string PresetsCell = "presets";
    private const string ResetCell = "reset";
    private const string DeclareCell = "declare";
    private const string FactCell = "fact";
    private const string Header = "header";
    private const string Footer = "footer";

    private readonly TitlePageViewModel _model;
    private readonly UISwitch _switch = new();
    private readonly UICellAccessoryCustomView _switchAccessory;

    public TitlePageContents(TitlePageViewModel model)
    {
        _model = model;

        // UIKit keeps the handler as long as the switch, so it reaches the view model and never this object, which
        // holds the switch.
        _switch.ValueChanged += (sender, _) => OnSwitched((UISwitch)sender!, model);
        _switch.SizeToFit();
        _switchAccessory = new UICellAccessoryCustomView(_switch, UICellAccessoryPlacement.Trailing)
        {
            MaintainsFixedSize = true,
        };
    }

    // The sections of the snapshot, in their order.
    public IReadOnlyList<string> Sections { get; set; } = [];

    public static void Register(UICollectionView list)
    {
        list.RegisterClassForCell(typeof(TitleHeadCell), HeadCell);
        list.RegisterClassForCell(typeof(SettingCell), SettingsCell);
        list.RegisterClassForCell(typeof(PresetCardCell), PresetsCell);
        list.RegisterClassForCell(typeof(UICollectionViewListCell), ResetCell);
        list.RegisterClassForCell(typeof(UICollectionViewListCell), DeclareCell);
        list.RegisterClassForCell(typeof(PlainRowCell), FactCell);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Header, Header);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Footer, Footer);
    }

    public UICollectionViewCell CreateCell(UICollectionView collection, NSIndexPath indexPath, NSObject identifier)
    {
        var item = identifier.ToString() ?? string.Empty;
        var reuse = item switch
        {
            HeadItem => HeadCell,
            ResetItem => ResetCell,
            DeclareItem => DeclareCell,
            PresetsItem => PresetsCell,
            AdvancedItem => FactCell,
            _ => item.StartsWith(FactItem, StringComparison.Ordinal) ? FactCell : SettingsCell,
        };
        var cell = (UICollectionViewCell)collection.DequeueReusableCell(reuse, indexPath);
        if (cell is TitleHeadCell head)
        {
            head.Show(_model);
        }
        else if (cell is SettingCell setting)
        {
            // The rows of the settings are fixed, so their place says which one is meant.
            setting.Show(item == ProgramItem ? _model.Program : _model.Settings!.Rows[(int)indexPath.Row]);
        }
        else if (cell is PresetCardCell card)
        {
            card.Show(_model.Settings!.Presets!);
        }
        else if (cell is PlainRowCell plain)
        {
            // UIKit can ask for a fact that has just gone, before it has the list without it.
            var row = item == AdvancedItem
                ? _model.Settings?.Advanced
                : _model.Facts.FirstOrDefault(fact => item == FactItem + fact.Name);
            if (row is not null)
            {
                plain.Show(row);
            }
        }
        else if (cell is UICollectionViewListCell list)
        {
            var content = UIListContentConfiguration.CellConfiguration;
            content.Text = item == ResetItem ? _model.Settings?.ResetText : _model.DeclarationText;
            content.TextProperties.Color = UIColor.Label;
            list.ContentConfiguration = content;
            if (item == ResetItem)
            {
                list.AccessibilityTraits = UIAccessibilityTrait.Button;
            }
            else
            {
                list.Accessories = [_switchAccessory];
                DrawSwitch();
            }
        }

        return cell;
    }

    // After every draw the switch shows what is saved, so a refused declaration moves it back.
    public void DrawSwitch() => DrawSwitch(_switch, _model);

    public bool HasFooter(string section) => section switch
    {
        SettingsSection => _model.Settings?.Note.Length > 0,
        ProgramSection => _model.OffersDeclaration,
        _ => false,
    };

    public UICollectionReusableView CreateSupplement(UICollectionView collection, string kind, NSIndexPath indexPath)
    {
        using var key = new NSString(kind);
        var isHeader = kind == UICollectionElementKindSectionKey.Header.ToString();
        var view = (UICollectionViewListCell)collection.DequeueReusableSupplementaryView(
            key, isHeader ? Header : Footer, indexPath);
        var section = (int)indexPath.Section;
        if (section < Sections.Count)
        {
            Draw(view, Sections[section], isHeader);
        }

        return view;
    }

    public void Draw(UICollectionViewListCell view, string section, bool isHeader)
    {
        var content = isHeader
            ? UIListContentConfiguration.HeaderConfiguration
            : UIListContentConfiguration.FooterConfiguration;
        content.Text = (section, isHeader) switch
        {
            (SettingsSection, true) => _model.Settings?.Header,
            (SettingsSection, false) => _model.Settings?.Note,
            (PresetsSection, true) => _model.Settings?.Presets?.Name,
            (ProgramSection, true) => _model.ProgramHeader,
            (FactsSection, true) => _model.FactsHeader,
            (ProgramSection, false) => _model.DeclarationNote,
            _ => null,
        };
        view.ContentConfiguration = content;
    }

    public NSCollectionLayoutSection CreateSection(nint index, INSCollectionLayoutEnvironment environment)
    {
        var section = index < Sections.Count ? Sections[(int)index] : HeadSection;
        var list = new UICollectionLayoutListConfiguration(UICollectionLayoutListAppearance.InsetGrouped)
        {
            HeaderMode = section is SettingsSection or PresetsSection or ProgramSection or FactsSection
                ? UICollectionLayoutListHeaderMode.Supplementary
                : UICollectionLayoutListHeaderMode.None,
            FooterMode = HasFooter(section)
                ? UICollectionLayoutListFooterMode.Supplementary
                : UICollectionLayoutListFooterMode.None,
            BackgroundColor = UIColor.SystemGroupedBackground,
        };
        var part = NSCollectionLayoutSection.GetSection(list, environment);
        return section == HeadSection ? HeadBetweenTheEdgesOf(part) : part;
    }

    // The head has the edges of the groups below it but is no group itself: a group cuts the corners of its first row,
    // and so the cover's, and leaves room for a header above it.
    private static NSCollectionLayoutSection HeadBetweenTheEdgesOf(NSCollectionLayoutSection group)
    {
        var size = NSCollectionLayoutSize.Create(
            NSCollectionLayoutDimension.CreateFractionalWidth(1), NSCollectionLayoutDimension.CreateEstimated(260));
        var head = NSCollectionLayoutSection.Create(
            NSCollectionLayoutGroup.CreateHorizontal(size, NSCollectionLayoutItem.Create(size)));
        var insets = group.ContentInsets;
        head.ContentInsets = new NSDirectionalEdgeInsets(8, insets.Leading, insets.Bottom, insets.Trailing);
        head.ContentInsetsReference = group.ContentInsetsReference;
        return head;
    }

    private static void DrawSwitch(UISwitch control, TitlePageViewModel model)
    {
        control.SetState(model.IsDeclared, control.Window is not null);
        control.Enabled = model.CanDeclare;
        control.AccessibilityLabel = model.DeclarationText;
    }

    private static void OnSwitched(UISwitch control, TitlePageViewModel model)
    {
        var command = model.DeclareCommand;
        var on = control.On;
        if (command.CanExecute(on))
        {
            command.Execute(on);
        }

        // The page draws again when a running command ends. One that is over at once may change nothing.
        if (!command.IsRunning)
        {
            DispatchQueue.MainQueue.DispatchAsync(() => DrawSwitch(control, model));
        }
    }
}

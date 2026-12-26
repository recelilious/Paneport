// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using ObjCRuntime;
using Paneport.Core.Files;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A file or a folder: its symbol, its name, a grey line and, while nothing is ticked, the button of its menu. While
// the list is edited, iOS puts its own tick before it.
internal sealed class FileEntryCell : FollowingCell
{
    private FileEntryViewModel? _entry;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;
    private UIButton? _more;
    private UICellAccessoryCustomView? _moreAccessory;

    // UIKit makes the cells of a registered class.
    public FileEntryCell(NativeHandle handle)
        : base(handle)
    {
    }

    public FileEntryViewModel? Entry => _entry;

    public void Show(FileEntryViewModel entry)
    {
        _entry = entry;
        _menu = null;
        Follow(entry);
    }

    protected override void Render()
    {
        if (_entry is not { } entry)
        {
            return;
        }

        var content = UIListContentConfiguration.SubtitleCellConfiguration;
        content.Image = UIImage.GetSystemImage(SymbolOf(entry.Kind));
        content.ImageProperties.TintColor =
            entry.Kind == FileItemKind.Folder ? UIColor.SystemBlue : UIColor.SecondaryLabel;
        content.ImageProperties.ReservedLayoutSize = new CGSize(32, 0);
        content.Text = entry.Name;
        content.TextProperties.LineBreakMode = Styles.WrapOf(entry.Name);
        content.SecondaryText = entry.Line;
        content.SecondaryTextProperties.Color = UIColor.SecondaryLabel;
        ContentConfiguration = content;

        List<UICellAccessory> accessories =
        [
            // The circle of a chosen entry has the color of the app's texts, and its tick the other one. The tint also
            // draws the empty circle, which has to show on the row.
            new UICellAccessoryMultiselect
            {
                DisplayedState = UICellAccessoryDisplayedState.WhenEditing,
                TintColor = entry.IsTicked ? UIColor.SystemBackground : UIColor.TertiaryLabel,
                BackgroundColor = UIColor.Label,
            },
        ];
        if (entry.Menu.Count > 0)
        {
            accessories.Add(MoreOf(entry));
        }

        Accessories = [.. accessories];

        // The row and its button are two things for VoiceOver.
        IsAccessibilityElement = false;
        ContentView.IsAccessibilityElement = true;
        ContentView.AccessibilityLabel = entry.Name;
        ContentView.AccessibilityValue = entry.Line;
        ContentView.AccessibilityTraits = entry.IsTicked
            ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
            : UIAccessibilityTrait.Button;
    }

    private static string SymbolOf(FileItemKind kind) => kind switch
    {
        FileItemKind.Folder => "folder.fill",
        FileItemKind.Program => "macwindow",
        FileItemKind.Archive => "doc.zipper",
        FileItemKind.Picture => "photo",
        FileItemKind.Text => "doc.text",
        _ => "doc",
    };

    private UICellAccessoryCustomView MoreOf(FileEntryViewModel entry)
    {
        if (_more is null)
        {
            var configuration = UIButtonConfiguration.PlainButtonConfiguration;
            configuration.Image = UIImage.GetSystemImage("ellipsis");
            configuration.BaseForegroundColor = UIColor.SecondaryLabel;
            _more = UIButton.GetButton(configuration, null);
            _more.ShowsMenuAsPrimaryAction = true;
            _more.Frame = new CGRect(0, 0, 44, 44);
            _moreAccessory = new UICellAccessoryCustomView(_more, UICellAccessoryPlacement.Trailing)
            {
                DisplayedState = UICellAccessoryDisplayedState.WhenNotEditing,
                MaintainsFixedSize = true,
            };
        }

        if (!ReferenceEquals(entry.Menu, _menu))
        {
            _menu = entry.Menu;
            _more.Menu = MenuActions.Sections(_menu);
        }

        _more.AccessibilityLabel = entry.Name;
        return _moreAccessory!;
    }
}

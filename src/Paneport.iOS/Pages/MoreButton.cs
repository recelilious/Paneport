// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The button at the end of a row that opens the row's menu. It is away while the list is edited.
internal sealed class MoreButton
{
    private readonly UIButton _button;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;

    public MoreButton()
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.Image = UIImage.GetSystemImage("ellipsis");
        configuration.BaseForegroundColor = UIColor.SecondaryLabel;
        _button = UIButton.GetButton(configuration, null);
        _button.ShowsMenuAsPrimaryAction = true;
        _button.Frame = new CGRect(0, 0, 44, 44);
        Accessory = new UICellAccessoryCustomView(_button, UICellAccessoryPlacement.Trailing)
        {
            DisplayedState = UICellAccessoryDisplayedState.WhenNotEditing,
            MaintainsFixedSize = true,
        };
    }

    public UICellAccessoryCustomView Accessory { get; }

    // name is the row's. VoiceOver says for the button that it holds more for that row.
    public void Show(IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu, string name)
    {
        if (!ReferenceEquals(menu, _menu))
        {
            _menu = menu;
            _button.Menu = MenuActions.Sections(menu);
        }

        _button.AccessibilityLabel = ControlPresetTexts.MoreOf(name);
    }

    // A cell that shows another row must not keep the menu of the last one.
    public void Forget() => _menu = null;
}

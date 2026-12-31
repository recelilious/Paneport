// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// What the panel is about: the preset, or the chosen control with its picture and with what copies and deletes it. The
// button of the menu has its picture alone.
internal sealed class ControlTitleView : UIStackView
{
    private const int SideOfThePicture = 40;
    private const int SideOfTheSign = 24;

    private readonly ControlsEditorViewModel _model;
    private readonly UIImageView _picture = new() { ContentMode = UIViewContentMode.Center };
    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Headline, UIColor.White);
    private readonly UILabel _detail = GameMenuRow.SmallText();
    private readonly UIButton _menuButton;
    private readonly UIButton _duplicate;
    private readonly UIButton _remove;
    private (ControlFace Face, ControlLook Look)? _shown;
    private bool _isMenuButton;

    public ControlTitleView(ControlsEditorViewModel model)
    {
        _model = model;
        Alignment = UIStackViewAlignment.Center;
        Spacing = 10;
        _picture.WidthAnchor.ConstraintEqualTo(SideOfThePicture).Active = true;
        _picture.HeightAnchor.ConstraintEqualTo(SideOfThePicture).Active = true;

        // On the first page the panel may cover the button of the menu itself, so it is chosen from here too.
        var chooses = GameMenuRow.PaleButton();
        chooses.Image = ControlPictures.MenuButton(SideOfTheSign, SideOfTheSign, SideOfTheSign - 2, isLit: false)
            .ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
        chooses.ImagePadding = 6;
        _menuButton = ControlsPanel.Words(model.MenuButton, chooses);
        _duplicate = ControlsPanel.Sign(model.Duplicate, "plus.square.on.square");
        _remove = ControlsPanel.Sign(model.Remove, "trash");
        var texts = new UIStackView([_name, _detail]) { Axis = UILayoutConstraintAxis.Vertical };
        foreach (var label in (UILabel[])[_name, _detail])
        {
            label.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
            label.SetContentCompressionResistancePriority(1, UILayoutConstraintAxis.Horizontal);
        }

        foreach (var view in (UIView[])[_picture, texts, _menuButton, _duplicate, _remove])
        {
            AddArrangedSubview(view);
        }

        SetCustomSpacing(0, _duplicate);
        HeightAnchor.ConstraintGreaterThanOrEqualTo(48).Active = true;
    }

    public void Draw()
    {
        var editor = _model.Controls;
        var control = editor.Chosen < 0 ? null : editor.Preset.Controls[editor.Chosen];
        _duplicate.Hidden = _remove.Hidden = control is null;
        _menuButton.Hidden = _model.Page != ControlsPage.All;
        _picture.Hidden = control is null && !editor.IsMenuButtonChosen;
        _name.Text = _model.Title;
        _detail.Text = _model.Detail;
        _detail.Hidden = _model.Detail.Length == 0;
        _duplicate.Enabled = _model.Duplicate.Command.CanExecute(null);

        // A finger that drags it changes nothing here.
        if (editor.IsMenuButtonChosen)
        {
            if (!_isMenuButton)
            {
                (_isMenuButton, _shown) = (true, null);
                _picture.Image = ControlPictures.MenuButton(
                    SideOfThePicture, SideOfThePicture, SideOfThePicture - 4, isLit: false);
            }
        }
        else if (control is not null
            && (control.Face, ControlLook.Of(control, editor.Preset)) is var wanted
            && wanted != _shown)
        {
            (_isMenuButton, _shown) = (false, wanted);
            _picture.Image = ControlPictures.Small(control, editor.Preset, SideOfThePicture, SideOfThePicture);
        }
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// What the panel is about: the preset, or the chosen control with its picture and with what copies and deletes it.
internal sealed class ControlTitleView : UIStackView
{
    private const int SideOfThePicture = 40;

    private readonly ControlsEditorViewModel _model;
    private readonly UIImageView _picture = new() { ContentMode = UIViewContentMode.Center };
    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Headline, UIColor.White);
    private readonly UILabel _detail = GameMenuRow.SmallText();
    private readonly UIButton _duplicate;
    private readonly UIButton _remove;
    private (ControlFace Face, ControlLook Look)? _shown;

    public ControlTitleView(ControlsEditorViewModel model)
    {
        _model = model;
        Alignment = UIStackViewAlignment.Center;
        Spacing = 10;
        _picture.WidthAnchor.ConstraintEqualTo(SideOfThePicture).Active = true;
        _picture.HeightAnchor.ConstraintEqualTo(SideOfThePicture).Active = true;
        _duplicate = ControlsPanel.Sign(model.Duplicate, "plus.square.on.square");
        _remove = ControlsPanel.Sign(model.Remove, "trash");
        var texts = new UIStackView([_name, _detail]) { Axis = UILayoutConstraintAxis.Vertical };
        _name.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        _detail.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        foreach (var view in (UIView[])[_picture, texts, _duplicate, _remove])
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
        _picture.Hidden = _duplicate.Hidden = _remove.Hidden = control is null;
        _name.Text = _model.Title;
        _detail.Text = _model.Detail;
        _detail.Hidden = _model.Detail.Length == 0;
        _duplicate.Enabled = _model.Duplicate.Command.CanExecute(null);

        // A finger that drags it changes nothing here.
        if (control is not null
            && (control.Face, ControlLook.Of(control, editor.Preset)) is var wanted
            && wanted != _shown)
        {
            _shown = wanted;
            _picture.Image = ControlPictures.Small(control, editor.Preset, SideOfThePicture, SideOfThePicture);
        }
    }
}

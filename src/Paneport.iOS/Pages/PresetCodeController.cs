// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The sheet of Export code: a preset's picture, the text that another phone takes in, and the button that copies it.
internal sealed class PresetCodeController : UIViewController
{
    private readonly PresetCodeViewModel _model;
    private readonly ModelFollower _follower;
    private readonly UIButton _copy;

    public PresetCodeController(PresetCodeViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _copy = UIButton.GetButton(
            WideButton.Filled(model.Copy.Text),
            UIAction.Create(string.Empty, null, null, _ => model.Copy.Command.Run()));
        NavigationItem.Title = model.Title;
        NavigationItem.LeftBarButtonItem = PresetParts.CloseButton(model.Close);
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        var code = PresetParts.CodeField();
        code.Editable = false;
        code.ScrollEnabled = false;
        code.Text = _model.Text;
        var about = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
        about.Text = _model.About;
        var content = PresetParts.Column(
            [PresetParts.PictureOf(_model.Preset), PresetParts.Card(code), about, _copy]);
        content.SetCustomSpacing(8, content.ArrangedSubviews[1]);
        PresetParts.Fill(View, content);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _follower.Start(_model);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
    }

    // The button says that the code is copied.
    private void Draw() => _copy.Configuration = WideButton.Filled(_model.Copy.Text);
}

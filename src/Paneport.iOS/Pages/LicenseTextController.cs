// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The text of a license, in iOS's view for long texts, where it can be selected (native-pages.md section 14).
internal sealed class LicenseTextController : UIViewController
{
    private readonly LicenseTextViewModel _model;
    private readonly ModelFollower _follower;
    private readonly UITextView _text = new()
    {
        AdjustsFontForContentSizeCategory = true,
        AlwaysBounceVertical = true,
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
        Editable = false,
        Font = Styles.Font(UIFontTextStyle.Footnote),
        TextContainerInset = new UIEdgeInsets(16, 12, 16, 12),
    };

    public LicenseTextController(LicenseTextViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemBackground;
        _text.Frame = View.Bounds;
        View.AddSubview(_text);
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

    private void Draw()
    {
        var component = _model.Component;
        var text = string.Join(
            "\n\n",
            ((string?[])[component.License, component.Credit, _model.LoadError ?? _model.Message, .. _model.Paragraphs])
                .Where(paragraph => !string.IsNullOrEmpty(paragraph)));

        // Writing the same text again would take the player's selection away.
        if (_text.Text != text)
        {
            _text.Text = text;
        }
    }
}

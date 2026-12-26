// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The sign-in to Steam (native-pages.md section 16): the form, a code or a QR code in a view that scrolls, or a wait
// while Steam or the player's Steam app is asked.
internal sealed class SignInController : UIViewController
{
    private readonly SignInViewModel _model;
    private readonly ModelFollower _follower;
    private readonly SignInForm _form;
    private readonly SignInCode _code;
    private readonly SignInQrCode _qr;
    private readonly SignInWait _wait;
    private readonly UIScrollView _scroll = new()
    {
        AlwaysBounceVertical = true,
        KeyboardDismissMode = UIScrollViewKeyboardDismissMode.Interactive,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private SignInLook? _look;
    private string? _problem;

    public SignInController(SignInViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _form = new SignInForm(model);
        _code = new SignInCode(model);
        _qr = new SignInQrCode(model);
        _wait = new SignInWait(model);
        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        View.AddSubview(_scroll);
        View.AddSubview(_wait);
        var parts = new UIStackView([_form, _code, _qr])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _scroll.AddSubview(parts);
        var content = _scroll.ContentLayoutGuide;
        var width = View.ReadableContentGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _scroll.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            _scroll.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            _scroll.TopAnchor.ConstraintEqualTo(View.TopAnchor),
            _scroll.BottomAnchor.ConstraintEqualTo(View.KeyboardLayoutGuide.TopAnchor),
            content.WidthAnchor.ConstraintEqualTo(_scroll.FrameLayoutGuide.WidthAnchor),
            parts.LeadingAnchor.ConstraintEqualTo(width.LeadingAnchor),
            parts.TrailingAnchor.ConstraintEqualTo(width.TrailingAnchor),
            parts.TopAnchor.ConstraintEqualTo(content.TopAnchor, 24),
            parts.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -24),
            _wait.LeadingAnchor.ConstraintEqualTo(width.LeadingAnchor),
            _wait.TrailingAnchor.ConstraintEqualTo(width.TrailingAnchor),
            _wait.TopAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TopAnchor),
            _wait.BottomAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.BottomAnchor, -16),
        ]);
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
        _form.Forget();
        _code.Forget();
    }

    private void Draw()
    {
        var look = !_model.AllowsSignIn ? SignInLook.Off
            : _model.IsForm ? SignInLook.Form
            : _model.IsWaitingForApproval ? SignInLook.Approval
            : _model.IsWaitingForCode ? SignInLook.Code
            : _model.IsShowingQrCode ? SignInLook.Qr
            : SignInLook.Working;
        _form.Follow();
        _code.Follow();
        _qr.Follow();
        _wait.Follow(look);
        _scroll.Hidden = !_wait.Hidden;
        _form.Hidden = look != SignInLook.Form;
        _code.Hidden = look != SignInLook.Code;
        _qr.Hidden = look != SignInLook.Qr;
        var isFirst = _look is null;
        var isNew = look != _look;
        _look = look;
        if (isNew && look == SignInLook.Code)
        {
            _code.Begin();
        }
        else if (isNew && !isFirst)
        {
            // The keyboard belongs to a part that is gone.
            View!.EndEditing(true);
        }

        TellVoiceOver(look, isNew && !isFirst);
    }

    // VoiceOver goes to what went wrong, or else away from a part that is gone. The field for a code takes it itself.
    private void TellVoiceOver(SignInLook look, bool isNew)
    {
        var problem = look == SignInLook.Form ? _form.Problem : look == SignInLook.Code ? _code.Problem : null;
        var text = problem?.Text ?? string.Empty;
        if (text.Length > 0 && text != _problem)
        {
            UIAccessibility.PostNotification(
                isNew ? UIAccessibilityPostNotification.ScreenChanged : UIAccessibilityPostNotification.LayoutChanged,
                problem!);
        }
        else if (isNew && look != SignInLook.Code)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, null!);
        }

        _problem = text;
    }
}

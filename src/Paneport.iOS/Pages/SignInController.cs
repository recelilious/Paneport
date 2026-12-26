// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The sign-in to Steam (native-pages.md section 16): the form, a code or a QR code in a view that scrolls, and iOS's
// own page for a wait while Steam or the player's Steam app is asked.
internal sealed class SignInController : UIViewController
{
    private readonly SignInViewModel _model;
    private readonly ModelFollower _follower;
    private readonly SignInForm _form;
    private readonly SignInCode _code;
    private readonly SignInQrCode _qr;
    private readonly UIScrollView _scroll = new()
    {
        AlwaysBounceVertical = true,
        KeyboardDismissMode = UIScrollViewKeyboardDismissMode.Interactive,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private Look? _look;
    private string? _problem;

    public SignInController(SignInViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _form = new SignInForm(model);
        _code = new SignInCode(model);
        _qr = new SignInQrCode(model);
        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
    }

    private enum Look
    {
        Off,
        Form,
        Working,
        Approval,
        Code,
        Qr,
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemBackground;
        View.AddSubview(_scroll);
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
        var look = !_model.AllowsSignIn ? Look.Off
            : _model.IsForm ? Look.Form
            : _model.IsWaitingForApproval ? Look.Approval
            : _model.IsWaitingForCode ? Look.Code
            : _model.IsShowingQrCode ? Look.Qr
            : Look.Working;
        _form.Follow();
        _code.Follow();
        _qr.Follow();
        ContentUnavailableConfiguration = PageOf(look);
        _scroll.Hidden = ContentUnavailableConfiguration is not null;
        _form.Hidden = look != Look.Form;
        _code.Hidden = look != Look.Code;
        _qr.Hidden = look != Look.Qr;
        var isFirst = _look is null;
        var isNew = look != _look;
        _look = look;
        if (isNew && look == Look.Code)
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
    private void TellVoiceOver(Look look, bool isNew)
    {
        var problem = look == Look.Form ? _form.Problem : look == Look.Code ? _code.Problem : null;
        var text = problem?.Text ?? string.Empty;
        if (text.Length > 0 && text != _problem)
        {
            UIAccessibility.PostNotification(
                isNew ? UIAccessibilityPostNotification.ScreenChanged : UIAccessibilityPostNotification.LayoutChanged,
                problem!);
        }
        else if (isNew && look != Look.Code)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, null!);
        }

        _problem = text;
    }

    // What needs no field: iOS's page for missing content, or for a wait.
    private UIContentUnavailableConfiguration? PageOf(Look look)
    {
        var cancel = new ShelfMenuItem(CommonTexts.Cancel, _model.CancelCommand);
        switch (look)
        {
            case Look.Off:
                return MissingContent.Of(_model.Header, _model.SignInOffText, "person.crop.circle");
            case Look.Approval:
                return MissingContent.Of(
                    SignInTexts.ApproveInApp,
                    _model.ApprovalText,
                    "checkmark.shield",
                    [new(SignInTexts.EnterCodeInstead, _model.UseCodeInsteadCommand), cancel],
                    isMainFilled: false);
            case Look.Working:
                var page = UIContentUnavailableConfiguration.CreateLoadingConfiguration();
                page.Text = _model.WorkingText;
                page.Button = WideButton.Plain(cancel.Text);
                page.ButtonProperties.PrimaryAction = MenuActions.For(cancel);
                return page;
            default:
                return null;
        }
    }
}

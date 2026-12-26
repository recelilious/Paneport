// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// What the sign-in shows.
internal enum SignInLook
{
    Off,
    Form,
    Working,
    Approval,
    Code,
    Qr,
}

// What needs no field: a wait for Steam or for the player's Steam app, or why no sign-in may start. iOS's page for
// missing content says it, and what the player can do stands at the end of the screen. The buttons are not that page's
// own, because iOS sets two plain ones there only 36 points apart, which is less than a finger needs.
internal sealed class SignInWait : UIStackView
{
    private readonly SignInViewModel _model;
    private readonly UIContentUnavailableView _page =
        MissingContent.ViewOf(UIContentUnavailableConfiguration.CreateEmptyConfiguration());

    private readonly UIButton _useCode;
    private readonly UIButton _cancel;
    private (SignInLook Look, string Text)? _shown;

    public SignInWait(SignInViewModel model)
    {
        _model = model;
        _useCode = WideButton.For(new(SignInTexts.EnterCodeInstead, model.UseCodeInsteadCommand), isMain: false);
        _cancel = WideButton.For(new(CommonTexts.Cancel, model.CancelCommand), isMain: false);
        Axis = UILayoutConstraintAxis.Vertical;
        Spacing = 8;
        TranslatesAutoresizingMaskIntoConstraints = false;

        // The page takes what the buttons leave free, and scrolls where its texts need more.
        _page.SetContentHuggingPriority(1, UILayoutConstraintAxis.Vertical);
        _page.SetContentCompressionResistancePriority(1, UILayoutConstraintAxis.Vertical);
        AddArrangedSubview(_page);
        AddArrangedSubview(_useCode);
        AddArrangedSubview(_cancel);
    }

    public void Follow(SignInLook look)
    {
        var text = look switch
        {
            SignInLook.Off => _model.SignInOffText,
            SignInLook.Working => _model.WorkingText,
            SignInLook.Approval => _model.ApprovalText,
            _ => null,
        };
        Hidden = text is null;
        if (text is null || _shown == (look, text))
        {
            return;
        }

        _shown = (look, text);
        _useCode.Hidden = look != SignInLook.Approval;
        _cancel.Hidden = look == SignInLook.Off;
        _page.Configuration = PageOf(look, text);
    }

    private UIContentUnavailableConfiguration PageOf(SignInLook look, string text)
    {
        switch (look)
        {
            case SignInLook.Off:
                return MissingContent.Of(_model.Header, text, "person.crop.circle");
            case SignInLook.Approval:
                return MissingContent.Of(SignInTexts.ApproveInApp, text, "checkmark.shield");
            default:
                var page = UIContentUnavailableConfiguration.CreateLoadingConfiguration();
                page.Text = text;
                return page;
        }
    }
}

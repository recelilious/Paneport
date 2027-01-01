// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the parts of the sign-in have in common.
internal static class SignInParts
{
    public static void Arrange(UIStackView part, params UIView[] views)
    {
        part.Axis = UILayoutConstraintAxis.Vertical;
        part.Spacing = 16;
        foreach (var view in views)
        {
            part.AddArrangedSubview(view);
        }
    }

    // Names, passwords and codes are no words, so iOS must not correct them or begin them with a capital.
    public static CardField Field(string label, NSString content, UIReturnKeyType key, Action<string> write)
    {
        var field = new CardField
        {
            AccessibilityLabel = label,
            AdjustsFontForContentSizeCategory = true,
            AutocapitalizationType = UITextAutocapitalizationType.None,
            AutocorrectionType = UITextAutocorrectionType.No,
            Font = Styles.Font(UIFontTextStyle.Body),
            KeyboardType = UIKeyboardType.ASCIICapable,
            Placeholder = label,
            ReturnKeyType = key,
            SpellCheckingType = UITextSpellCheckingType.No,
            TextContentType = content,
        };
        field.EditingChanged += (sender, _) => write(((UITextField)sender!).Text ?? string.Empty);
        return field;
    }

    // Writing the same text again would move the cursor.
    public static void Follow(this UITextField field, string text)
    {
        if (field.Text != text)
        {
            field.Text = text;
        }
    }

    // An empty line takes no room.
    public static void Follow(this UILabel label, string text)
    {
        label.Text = text;
        label.Hidden = text.Length == 0;
    }
}

// What comes after the sign-in, the name, the password and the two ways to sign in.
internal sealed class SignInForm : UIStackView
{
    private readonly SignInViewModel _model;
    private readonly CardField _name;
    private readonly CardField _password;
    private readonly UILabel _note = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private readonly UILabel _error = Styles.Text(UIFontTextStyle.Body, UIColor.Label);

    public SignInForm(SignInViewModel model)
    {
        _model = model;
        _name = SignInParts.Field(
            SignInTexts.AccountName,
            UITextContentType.Username,
            UIReturnKeyType.Next,
            text => model.AccountName = text);
        var password = _password = SignInParts.Field(
            SignInTexts.Password, UITextContentType.Password, UIReturnKeyType.Go, text => model.Password = text);
        password.SecureTextEntry = true;
        _name.ShouldReturn = _ => !password.BecomeFirstResponder();
        password.ShouldReturn = field =>
        {
            field.ResignFirstResponder();
            model.SignInCommand.Run();
            return false;
        };
        _note.Text = model.PasswordText;
        var after = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
        after.Follow(model.Note);
        SignInParts.Arrange(
            this,
            after,
            new FieldCard(_name, password),
            _note,
            _error,
            WideButton.For(new(SignInTexts.SignIn, model.SignInCommand), isMain: true),
            WideButton.For(new(SignInTexts.UseQrCode, model.UseQrCodeCommand), isMain: false));
    }

    // What went wrong, where something did.
    public UILabel Problem => _error;

    // The view model empties the password when it was sent or may not be kept.
    public void Follow()
    {
        _name.Follow(_model.AccountName);
        _password.Follow(_model.Password);
        _error.Follow(_model.ErrorText);
    }

    // UIKit keeps a page that was left for a while, and the password must not stay in it.
    public void Forget() => _password.Text = string.Empty;
}

// The code of Steam Guard, from an e-mail or from the Steam app.
internal sealed class SignInCode : UIStackView
{
    private readonly SignInViewModel _model;
    private readonly CardField _code;
    private readonly UILabel _text = Styles.Text(UIFontTextStyle.Body, UIColor.SecondaryLabel);
    private readonly UILabel _problem = Styles.Text(UIFontTextStyle.Body, UIColor.Label);

    public SignInCode(SignInViewModel model)
    {
        _model = model;
        var heading = Styles.Text(UIFontTextStyle.Title2, UIColor.Label);
        heading.Font = Styles.Bold(UIFontTextStyle.Title2);
        heading.Text = SignInTexts.EnterCode;
        heading.AccessibilityTraits = UIAccessibilityTrait.Header;

        // iOS offers a code that has just arrived over its keyboard. Steam's codes have capitals.
        _code = SignInParts.Field(
            SignInTexts.Code, UITextContentType.OneTimeCode, UIReturnKeyType.Go, text => model.Code = text);
        _code.AutocapitalizationType = UITextAutocapitalizationType.AllCharacters;
        _code.ShouldReturn = _ =>
        {
            model.SubmitCodeCommand.Run();
            return false;
        };
        SignInParts.Arrange(
            this,
            heading,
            _text,
            new FieldCard(_code),
            _problem,
            WideButton.For(new(SignInTexts.SendCode, model.SubmitCodeCommand), isMain: true),
            WideButton.For(new(CommonTexts.Cancel, model.CancelCommand), isMain: false));
    }

    // What went wrong, where something did.
    public UILabel Problem => _problem;

    public void Begin() => _code.BecomeFirstResponder();

    public void Forget() => _code.Text = string.Empty;

    public void Follow()
    {
        _text.Follow(_model.CodeText);
        _code.Follow(_model.Code);
        _problem.Follow(_model.CodeProblemText);
    }
}

// The code that the Steam app of another device scans.
internal sealed class SignInQrCode : UIStackView
{
    private readonly SignInViewModel _model;
    private readonly QrCode _code = new(SignInTexts.ScanWithAnotherDevice);

    public SignInQrCode(SignInViewModel model)
    {
        _model = model;
        var note = Styles.Text(UIFontTextStyle.Body, UIColor.SecondaryLabel, UITextAlignment.Center);
        note.Text = model.QrNote;
        var middle = new UIStackView([_code])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Alignment = UIStackViewAlignment.Center,
        };
        SignInParts.Arrange(
            this,
            middle,
            note,
            WideButton.For(new(CommonTexts.Cancel, model.CancelCommand), isMain: false));
    }

    public void Follow() => _code.Show(_model.QrChallenge);
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Input;
using UIKit;

namespace Paneport.IOS;

// The first responder for the phone's keyboard over a game (docs/design/input.md section 7.1). It
// draws nothing, has no size, and hands every text on at once without keeping, logging or changing it,
// because it may be a password. UIKit reads the traits below: nothing may correct, complete or replace
// what the player types, and the secure entry keeps third-party keyboards, dictation and the learning
// of words away from it. Main thread. Not yet verified on device.
internal sealed class KeyInputView : UIView, IUIKeyInput
{
    private readonly GameKeyboard _keyboard;

    public KeyInputView(GameKeyboard keyboard)
        : base(CGRect.Empty) => _keyboard = keyboard;

    // Only while the keyboard is open, so that iOS never opens it by itself, such as after an alert.
    public override bool CanBecomeFirstResponder => _keyboard.IsOpen;

    // What the game's text box holds is not known, so Backspace always counts.
    public bool HasText => true;

    // UIKit asks the instance for these, and .NET for iOS declares none of them as an interface member.
    // So each holds its value: a getter that only returns a constant would have to be static (CA1822).
    [Export("autocapitalizationType")]
    public UITextAutocapitalizationType AutocapitalizationType { get; } = UITextAutocapitalizationType.None;

    [Export("autocorrectionType")]
    public UITextAutocorrectionType AutocorrectionType { get; } = UITextAutocorrectionType.No;

    [Export("inlinePredictionType")]
    public UITextInlinePredictionType InlinePredictionType { get; } = UITextInlinePredictionType.No;

    [Export("spellCheckingType")]
    public UITextSpellCheckingType SpellCheckingType { get; } = UITextSpellCheckingType.No;

    [Export("smartQuotesType")]
    public UITextSmartQuotesType SmartQuotesType { get; } = UITextSmartQuotesType.No;

    [Export("smartDashesType")]
    public UITextSmartDashesType SmartDashesType { get; } = UITextSmartDashesType.No;

    [Export("smartInsertDeleteType")]
    public UITextSmartInsertDeleteType SmartInsertDeleteType { get; } = UITextSmartInsertDeleteType.No;

    [Export("keyboardType")]
    public UIKeyboardType KeyboardType { get; } = UIKeyboardType.ASCIICapable;

    [Export("isSecureTextEntry")]
    public bool SecureTextEntry { get; } = true;

    // Dark like everything over a game, whatever the look of the phone.
    [Export("keyboardAppearance")]
    public UIKeyboardAppearance KeyboardAppearance { get; } = UIKeyboardAppearance.Dark;

    public void InsertText(string text) => _keyboard.Insert(text);

    public void DeleteBackward() => _keyboard.DeleteBackward();

    // Also the way in which the keyboard's own key, or another view that takes the keyboard, closes it.
    public override bool ResignFirstResponder()
    {
        var resigned = base.ResignFirstResponder();
        if (resigned)
        {
            _keyboard.Close();
        }

        return resigned;
    }
}

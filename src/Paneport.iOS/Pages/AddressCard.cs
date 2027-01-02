// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Texts;
using UIKit;

namespace Paneport.IOS.Pages;

// The address and the code that the player types on the computer, large enough to be read from there or aloud.
internal sealed class AddressCard : UIView
{
    private const string Scheme = "http://";
    private const int Side = 16;
    private const int Edge = 18;

    private readonly UILabel _address = Value();
    private readonly UILabel _code = Value();

    public AddressCard()
    {
        this.MakeCard();
        _address.AccessibilityLabel = ReceiveTexts.Address;
        _code.AccessibilityLabel = ReceiveTexts.Code;
        var line = new UIView { BackgroundColor = UIColor.Separator };
        line.HeightAnchor.ConstraintEqualTo(1 / nfloat.Max(TraitCollection.DisplayScale, 1)).Active = true;
        var all = new UIStackView(
            [Caption(ReceiveTexts.Address), _address, line, Caption(ReceiveTexts.Code), _code])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 4,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        all.SetCustomSpacing(Edge, _address);
        all.SetCustomSpacing(Edge, line);
        AddSubview(all);
        NSLayoutConstraint.ActivateConstraints(
        [
            all.TopAnchor.ConstraintEqualTo(TopAnchor, Edge),
            all.BottomAnchor.ConstraintEqualTo(BottomAnchor, -Edge),
            all.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, Side),
            all.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -Side),
        ]);
    }

    // An address is one line, as large as fits. With the largest texts it takes as many lines as it needs.
    public void Show(string address, string code, bool inLines)
    {
        _address.Lines = inLines ? 0 : 1;
        _address.AdjustsFontSizeToFitWidth = !inLines;

        // A line that may wrap does not shrink, whatever the number of lines.
        _address.AttributedText = inLines
            ? AddressText(InParts(address), UILineBreakMode.WordWrap)
            : AddressText(address, UILineBreakMode.TailTruncation);
        _address.AccessibilityValue = address;
        _code.AttributedText = new NSAttributedString(
            code.Length == 6 ? $"{code[..3]} {code[3..]}" : code,
            new UIStringAttributes { Font = Digits(UIFontTextStyle.LargeTitle, 46), KerningAdjustment = 2 });

        // Digit by digit, and not as one number.
        _code.AccessibilityValue = string.Join(' ', code.AsEnumerable());
    }

    // Its lines end after a dot or a colon: half a number is easily typed as a whole one.
    private static string InParts(string address)
    {
        const string End = "\u200B";
        var (begin, rest) = address.StartsWith(Scheme, StringComparison.Ordinal)
            ? (Scheme + End, address[Scheme.Length..])
            : (string.Empty, address);
        return begin + rest.Replace(".", "." + End, StringComparison.Ordinal)
            .Replace(":", ":" + End, StringComparison.Ordinal);
    }

    // What every address begins with is there to be typed, and steps back behind what the player looks for.
    private static NSMutableAttributedString AddressText(string address, UILineBreakMode breaks)
    {
        var text = new NSMutableAttributedString(address, new UIStringAttributes
        {
            Font = Digits(UIFontTextStyle.Title1, 28),
            ForegroundColor = UIColor.Label,
            ParagraphStyle = new NSMutableParagraphStyle
            {
                Alignment = UITextAlignment.Center,
                LineBreakMode = breaks,
            },
        });
        if (address.StartsWith(Scheme, StringComparison.Ordinal))
        {
            text.AddAttribute(
                UIStringAttributeKey.ForegroundColor, UIColor.SecondaryLabel, new NSRange(0, Scheme.Length));
        }

        return text;
    }

    private static UIFont Digits(UIFontTextStyle style, nfloat size) =>
        UIFontMetrics.GetMetrics(style.GetConstant()!)
            .GetScaledFont(UIFont.MonospacedDigitSystemFontOfSize(size, UIFontWeight.Semibold)!);

    private static UILabel Caption(string text)
    {
        var label = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel, UITextAlignment.Center);
        label.Text = text;
        label.IsAccessibilityElement = false;
        return label;
    }

    private static UILabel Value()
    {
        var label = Styles.Label(Styles.Font(UIFontTextStyle.Title1), UIColor.Label);
        label.TextAlignment = UITextAlignment.Center;
        label.AdjustsFontSizeToFitWidth = true;
        label.MinimumScaleFactor = 0.4f;
        return label;
    }
}

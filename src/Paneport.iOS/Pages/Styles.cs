// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using UIKit;

namespace Paneport.IOS.Pages;

// The few things that more than one page builds the same way.
internal static class Styles
{
    // What stands on a ground in the color of the texts. On a sheet of glass iOS makes the colors of its own palette
    // vibrant, which left a faint title on such a button, or none. Black and white stay as they are.
    public static UIColor OnTheColorOfTexts { get; } = UIColor.FromDynamicProvider(static traits =>
        traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? UIColor.Black : UIColor.White);

    public static bool HasLargestTexts =>
        UIApplication.SharedApplication.GetPreferredContentSizeCategory().IsAccessibilityCategory();

    public static bool AreLargest(UITraitCollection traits) =>
        UIContentSizeCategoryExtensions.GetValue(new NSString(traits.PreferredContentSizeCategory))
            .IsAccessibilityCategory();

    public static UIFont Font(UIFontTextStyle style) => UIFont.GetPreferredFontForTextStyle(style)!;

    public static UIFont Bold(UIFontTextStyle style)
    {
        var descriptor = Font(style).FontDescriptor.CreateWithTraits(UIFontDescriptorSymbolicTraits.Bold);
        return UIFont.FromDescriptor(descriptor, 0)!;
    }

    // Semibold has no text style of its own for this size, so the system's metrics scale it.
    public static UIFont Semibold(UIFontTextStyle style, nfloat size) =>
        UIFontMetrics.GetMetrics(style.GetConstant()!)
            .GetScaledFont(UIFont.SystemFontOfSize(size, UIFontWeight.Semibold)!);

    public static UILabel Label(UIFont font, UIColor color) => new()
    {
        Font = font,
        TextColor = color,
        AdjustsFontForContentSizeCategory = true,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    // A text that takes as many lines as it needs.
    public static UILabel Text(
        UIFontTextStyle style, UIColor color, UITextAlignment alignment = UITextAlignment.Natural)
    {
        var label = Label(Font(style), color);
        label.Lines = 0;
        label.TextAlignment = alignment;
        return label;
    }

    // The look of a group of rows, for what is no list.
    public static void MakeCard(this UIView view)
    {
        view.BackgroundColor = UIColor.SecondarySystemGroupedBackground;
        view.Layer.CornerRadius = 26;
        view.ClipsToBounds = true;
    }

    // Just below required: it gives way in a stack that hides the view, and to a cell's height while that is an
    // estimate.
    public static NSLayoutConstraint Yielding(this NSLayoutConstraint constraint)
    {
        constraint.Priority = 999;
        return constraint;
    }

    // The line under a large title. A blank one keeps its place, because UIKit puts the title too high, beside the
    // buttons, when a line comes after the first layout, and leaves it there until the list is scrolled.
    public static void SetLine(this UINavigationItem item, string line)
    {
        var shown = line.Length > 0 ? line : " ";
        item.Subtitle = shown;
        item.LargeSubtitle = shown;
    }

    // The name of a file wraps at any letter. iOS puts a hyphen into a word that is longer than its line, which would
    // look like a part of the name, and a button does so whatever its text says about hyphens.
    public static UILineBreakMode WrapOf(string value) => value.Contains('.', StringComparison.Ordinal)
        ? UILineBreakMode.CharacterWrap
        : UILineBreakMode.WordWrap;

    // A value that may be the name of a file.
    public static NSAttributedString Value(string text, UITextAlignment alignment, UIColor? color = null) =>
        new(text, new UIStringAttributes
        {
            Font = Font(UIFontTextStyle.Body),
            ForegroundColor = color,
            ParagraphStyle = new NSMutableParagraphStyle { Alignment = alignment, LineBreakMode = WrapOf(text) },
        });

    public static NSAttributedString ButtonTitle(string title, UIFont font) =>
        new(title, new UIStringAttributes { Font = font });

    // Gives a button in a list its words. iOS can miss that they need another width, and never catches up: a button
    // whose word went and came back stayed as wide as it was without one (docs/design/native-pages.md section 6).
    public static void Configure(this UIButton button, UIButtonConfiguration configuration)
    {
        button.Configuration = configuration;
        button.InvalidateIntrinsicContentSize();
    }
}

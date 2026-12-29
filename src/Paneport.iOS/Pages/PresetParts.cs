// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Controls;
using UIKit;

namespace Paneport.IOS.Pages;

// What the two sheets for the codes of presets are made of.
internal static class PresetParts
{
    private const int Edge = 16;

    // The width in which the pictures are drawn. On another phone iOS scales them a little.
    private const int WidthOfThePicture = 370;

    public static UIBarButtonItem CloseButton(ICommand close) =>
        new(UIBarButtonSystemItem.Close, UIAction.Create(string.Empty, null, null, _ => close.Run()));

    public static UIImageView PictureOf(ControlPreset? preset)
    {
        var view = new UIImageView { ClipsToBounds = true, ContentMode = UIViewContentMode.ScaleAspectFill };
        view.Layer.CornerRadius = 20;
        view.HeightAnchor.ConstraintEqualTo(
            view.WidthAnchor, PresetSketch.HeightOf(WidthOfThePicture) / WidthOfThePicture).Yielding().Active = true;
        if (preset is not null)
        {
            Show(view, preset);
        }

        return view;
    }

    public static void Show(UIImageView view, ControlPreset preset) =>
        view.Image = PresetSketch.Of(preset, WidthOfThePicture);

    // A field in which each letter of a code has the same width. iOS must change nothing of what is typed.
    public static UITextView CodeField() => new()
    {
        Font = UIFontMetrics.GetMetrics(UIFontTextStyle.Footnote.GetConstant()!)
            .GetScaledFont(UIFont.GetMonospacedSystemFont(14, UIFontWeight.Regular)!),
        AdjustsFontForContentSizeCategory = true,
        TextColor = UIColor.Label,
        BackgroundColor = UIColor.Clear,
        TextContainerInset = new UIEdgeInsets(14, 12, 14, 12),
        AutocapitalizationType = UITextAutocapitalizationType.None,
        AutocorrectionType = UITextAutocorrectionType.No,
        SpellCheckingType = UITextSpellCheckingType.No,
        SmartQuotesType = UITextSmartQuotesType.No,
        SmartDashesType = UITextSmartDashesType.No,
    };

    public static UIView Card(UIView content)
    {
        var card = new UIView();
        card.MakeCard();
        content.TranslatesAutoresizingMaskIntoConstraints = false;
        card.AddSubview(content);
        NSLayoutConstraint.ActivateConstraints(
        [
            content.TopAnchor.ConstraintEqualTo(card.TopAnchor),
            content.LeadingAnchor.ConstraintEqualTo(card.LeadingAnchor),
            content.TrailingAnchor.ConstraintEqualTo(card.TrailingAnchor),
            content.BottomAnchor.ConstraintEqualTo(card.BottomAnchor),
        ]);
        return card;
    }

    public static UIStackView Column(UIView[] views) => new(views)
    {
        Axis = UILayoutConstraintAxis.Vertical,
        Spacing = 16,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    // Scrolls the column where it is higher than the sheet, which ends at the keyboard.
    public static void Fill(UIView page, UIStackView column)
    {
        var scroll = new UIScrollView
        {
            KeyboardDismissMode = UIScrollViewKeyboardDismissMode.OnDrag,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        scroll.AddSubview(column);
        page.AddSubview(scroll);
        page.KeyboardLayoutGuide.UsesBottomSafeArea = false;
        var content = scroll.ContentLayoutGuide;
        var sides = page.SafeAreaLayoutGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            scroll.TopAnchor.ConstraintEqualTo(page.TopAnchor),
            scroll.LeadingAnchor.ConstraintEqualTo(page.LeadingAnchor),
            scroll.TrailingAnchor.ConstraintEqualTo(page.TrailingAnchor),
            scroll.BottomAnchor.ConstraintEqualTo(page.KeyboardLayoutGuide.TopAnchor),
            content.WidthAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.WidthAnchor),
            column.TopAnchor.ConstraintEqualTo(content.TopAnchor, 12),
            column.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -24),
            column.LeadingAnchor.ConstraintEqualTo(sides.LeadingAnchor, Edge),
            column.TrailingAnchor.ConstraintEqualTo(sides.TrailingAnchor, -Edge),
        ]);
    }
}

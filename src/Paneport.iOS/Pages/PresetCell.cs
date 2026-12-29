// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.Controls;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A preset of a program: its picture, its name with the mark of the default, whose it is, and the button of its menu.
internal sealed class PresetCell : FollowingCell
{
    private const int WidthOfThePicture = 88;

    private readonly UIImageView _picture = new() { ClipsToBounds = true };
    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
    private readonly UILabel _detail = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private readonly PillView _mark = new() { Text = ControlPresetTexts.Default };
    private readonly MoreButton _more = new();
    private UIStackView? _all;
    private PresetRowViewModel? _row;
    private ControlPreset? _drawn;

    // UIKit makes the cells of a registered class.
    public PresetCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(PresetRowViewModel row)
    {
        _row = row;
        _more.Forget();
        Follow(row);
    }

    protected override void Render()
    {
        if (_row is not { } row)
        {
            return;
        }

        _all ??= Build();
        var largest = Styles.HasLargestTexts;
        _all.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _all.Alignment = largest ? UIStackViewAlignment.Leading : UIStackViewAlignment.Center;
        _name.Text = row.Name;
        _detail.Text = row.Detail;
        _mark.Hidden = !row.IsChosen;
        if (!ReferenceEquals(row.Preset, _drawn))
        {
            _drawn = row.Preset;
            _picture.Image = PresetSketch.Of(row.Preset, WidthOfThePicture);
        }

        _more.Show(row.Menu, row.Name);

        // The row and its button are two things for VoiceOver.
        IsAccessibilityElement = false;
        ContentView.IsAccessibilityElement = true;
        ContentView.AccessibilityLabel = row.Name;
        ContentView.AccessibilityValue = row.IsChosen ? $"{ControlPresetTexts.Default}, {row.Detail}" : row.Detail;
        ContentView.AccessibilityTraits = row.IsChosen
            ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
            : UIAccessibilityTrait.Button;
    }

    private UIStackView Build()
    {
        _picture.Layer.CornerRadius = 8;
        var name = new UIStackView([_name, _mark]) { Alignment = UIStackViewAlignment.Center, Spacing = 8 };
        var texts = new UIStackView([name, _detail])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Alignment = UIStackViewAlignment.Leading,
            Spacing = 2,
        };
        var all = new UIStackView([_picture, texts])
        {
            Spacing = 12,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(all);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _picture.WidthAnchor.ConstraintEqualTo(WidthOfThePicture),
            _picture.HeightAnchor.ConstraintEqualTo(PresetSketch.HeightOf(WidthOfThePicture)),
            all.HeightAnchor.ConstraintGreaterThanOrEqualTo(52),
            all.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            all.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 10),
            all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -10).Yielding(),
            SeparatorLayoutGuide.LeadingAnchor.ConstraintEqualTo(_name.LeadingAnchor),
        ]);
        Accessories = [_more.Accessory];
        return all;
    }
}

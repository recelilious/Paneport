// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.Controls;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The control preset in use of a title, or of the defaults: its picture with the words on the controls, and below it
// its name and its kind. A tap opens the page of the presets.
internal sealed class PresetCardCell : FollowingCell
{
    private const int Edge = 12;

    // On a phone that lies on its side the picture would fill the screen.
    private const int Widest = 400;

    private readonly UIImageView _picture = PresetParts.PictureOf(null);
    private readonly UILabel _name = Styles.Label(Styles.Semibold(UIFontTextStyle.Body, 17), UIColor.Label);
    private readonly UILabel _kind = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private bool _isBuilt;
    private PresetCardViewModel? _row;
    private ControlPreset? _drawn;

    // UIKit makes the cells of a registered class.
    public PresetCardCell(NativeHandle handle)
        : base(handle)
    {
    }

    // What the walk looks at.
    public UIImage? Picture => _picture.Image;

    public void Show(PresetCardViewModel row)
    {
        _row = row;
        Follow(row);
    }

    protected override void Render()
    {
        if (_row is not { } row)
        {
            return;
        }

        if (!_isBuilt)
        {
            _isBuilt = true;
            Build();
        }

        _name.Text = row.Value;
        _kind.Text = row.Kind;
        if (!ReferenceEquals(row.Preset, _drawn))
        {
            _drawn = row.Preset;
            _picture.Image = null;
            if (row.Preset is { } preset)
            {
                PresetParts.Show(_picture, preset);
            }
        }

        IsAccessibilityElement = true;
        AccessibilityLabel = row.Name;
        AccessibilityValue = row.Preset is null ? null : $"{row.Value}, {row.Kind}";
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    // iOS's own sign for a row that opens a page would stand beside the picture and take its width, so the same sign
    // stands beside the name. The place of the picture is there before the preset is read.
    private void Build()
    {
        _picture.Layer.CornerRadius = 14;
        _picture.BackgroundColor = UIColor.TertiarySystemFill;
        _picture.TranslatesAutoresizingMaskIntoConstraints = false;
        _name.Lines = 0;
        var sign = new UIImageView(UIImage.GetSystemImage("chevron.forward"))
        {
            PreferredSymbolConfiguration = UIImageSymbolConfiguration.Create(
                UIFontTextStyle.Subheadline, UIImageSymbolScale.Small),
            TintColor = UIColor.TertiaryLabel,
        };
        sign.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        sign.SetContentCompressionResistancePriority(
            (float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        var texts = new UIStackView(
            [new UIStackView([_name, _kind]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 2 }, sign])
        {
            Alignment = UIStackViewAlignment.Center,
            Spacing = 12,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(_picture);
        ContentView.AddSubview(texts);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _picture.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, Edge),
            _picture.LeadingAnchor.ConstraintEqualTo(ContentView.LeadingAnchor, Edge),
            _picture.TrailingAnchor.ConstraintEqualTo(ContentView.TrailingAnchor, -Edge).Yielding(),
            _picture.WidthAnchor.ConstraintLessThanOrEqualTo(Widest),
            texts.TopAnchor.ConstraintEqualTo(_picture.BottomAnchor, 10),
            texts.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            texts.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            texts.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -Edge).Yielding(),
        ]);
    }
}

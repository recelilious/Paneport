// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// How large and how strong all on-screen controls are, on a sheet of glass that leaves them in sight: they change as
// the finger moves (native-pages.md section 26).
internal sealed class ControlsPanel : OverGameSheet
{
    private const int Edge = 16;

    private readonly GameControlsViewModel _model;
    private readonly ModelFollower _follower;
    private readonly UIButton _reset;
    private readonly SliderLine _size;
    private readonly SliderLine _opacity;

    public ControlsPanel(GameControlsViewModel model)
        : base(growsFrom: 0)
    {
        _model = model;
        _follower = new ModelFollower(Draw);

        // Larger texts would cover what they are about.
        MaximumContentSizeCategory = UIContentSizeCategory.ExtraExtraExtraLarge;
        var title = Styles.Text(UIFontTextStyle.Headline, UIColor.White);
        title.Text = OverlayTexts.AdjustControls;
        title.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        _reset = ButtonFor(model.Reset, GameMenuRow.PaleButton());
        _size = new SliderLine(model.Size);
        _opacity = new SliderLine(model.Opacity);
        var head = new UIStackView([title, _reset, ButtonFor(model.Done, DoneButton())])
        {
            Alignment = UIStackViewAlignment.Center,
            Spacing = 8,
        };
        var all = new UIStackView([head, _size, _opacity])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        all.SetCustomSpacing(4, head);
        Content.AddSubview(all);
        NSLayoutConstraint.ActivateConstraints(
        [
            all.TopAnchor.ConstraintEqualTo(Content.TopAnchor, 12),
            all.LeadingAnchor.ConstraintEqualTo(Content.LeadingAnchor, Edge + 4),
            all.TrailingAnchor.ConstraintEqualTo(Content.TrailingAnchor, -Edge),
            all.BottomAnchor.ConstraintEqualTo(Content.BottomAnchor, -8),

            // Both sliders begin at the same place.
            _size.Name.WidthAnchor.ConstraintEqualTo(_opacity.Name.WidthAnchor),
        ]);
        _follower.Start(model);
    }

    // What the walk works, because it cannot drag.
    public UISlider Size => _size.Slider;

    public UISlider Opacity => _opacity.Slider;

    public void Leave() => _follower.Stop();

    // Both rows change with the preset, which the model tells of.
    private void Draw()
    {
        _reset.Enabled = _model.Reset.Command.CanExecute(null);
        _size.Draw();
        _opacity.Draw();
    }

    private static UIButton ButtonFor(ShelfMenuItem item, UIButtonConfiguration configuration)
    {
        configuration.Title = item.Text;
        var button = UIButton.GetButton(configuration, MenuActions.For(item));
        button.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        return button;
    }

    // Black on white, as the way back to the game in the menu.
    private static UIButtonConfiguration DoneButton()
    {
        var configuration = GameMenuRow.PaleButton();
        configuration.BaseBackgroundColor = UIColor.White;
        configuration.BaseForegroundColor = UIColor.Black;
        return configuration;
    }
}

// A number that a finger drags: its name, iOS's slider and the number with its unit.
internal sealed class SliderLine : UIStackView
{
    private readonly StepperRowViewModel _row;

    public SliderLine(StepperRowViewModel row)
    {
        _row = row;
        Alignment = UIStackViewAlignment.Center;
        Spacing = 14;
        Name.Text = row.Name;
        Number.TextAlignment = UITextAlignment.Right;
        foreach (var label in (UILabel[])[Name, Number])
        {
            label.Lines = 1;
            label.SetContentHuggingPriority(999, UILayoutConstraintAxis.Horizontal);
            label.SetContentCompressionResistancePriority(999, UILayoutConstraintAxis.Horizontal);
            label.IsAccessibilityElement = false;
        }

        // Room for the widest number, so that the slider keeps its length while it moves.
        Number.Text = "100%";
        Number.WidthAnchor.ConstraintGreaterThanOrEqualTo(Number.IntrinsicContentSize.Width).Active = true;

        Slider.MinValue = row.Minimum;
        Slider.MaxValue = row.Maximum;
        Slider.MinimumTrackTintColor = UIColor.White;
        Slider.AccessibilityLabel = row.Name;
        Slider.ValueChanged += (sender, _) => row.Change((int)Math.Round(((UISlider)sender!).Value));
        AddArrangedSubview(Name);
        AddArrangedSubview(Slider);
        AddArrangedSubview(Number);
        HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
    }

    public UILabel Name { get; } = Styles.Text(UIFontTextStyle.Body, UIColor.White);

    public UISlider Slider { get; } = new();

    public UILabel Number { get; } =
        Styles.Text(UIFontTextStyle.Body, UIColor.White.ColorWithAlpha(0.7f));

    public void Draw()
    {
        Slider.Enabled = _row.CanChange;
        Slider.AccessibilityValue = _row.Value;
        Number.Text = _row.Value;

        // The finger has a place between two numbers, from which the slider must not jump.
        if (!Slider.Tracking)
        {
            Slider.SetValue(_row.Number, false);
        }
    }
}

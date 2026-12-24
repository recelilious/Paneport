// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.NativePage;

internal static class MenuPanel
{
    public static UIVisualEffectView Create()
    {
        var glass = UIGlassEffect.Create(UIGlassEffectStyle.Regular);
        glass.Interactive = false;
        var panel = new UIVisualEffectView(glass)
        {
            CornerConfiguration = UICornerConfiguration.CreateUniformCorners(UICornerRadius.CreateFixed(28)),
            TranslatesAutoresizingMaskIntoConstraints = false,
        };

        var back = Styles.ProminentButton(Texts.Get("menu.back"), "play.fill");
        var end = EndButton();
        var buttons = new UIStackView(new UIView[] { back, end })
        {
            Distribution = UIStackViewDistribution.FillEqually,
            Spacing = 8,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };

        var numbers = new UISwitch { On = false };
        var controls = new UISwitch { On = true };
        var rows = new UIStackView(new UIView[]
        {
            buttons,
            Row("setting.display", Segments("display.full", "display.side")),
            Row("menu.controls", controls),
            Row("menu.touch", Segments("touch.direct", "touch.trackpad", "touch.off")),
            Row("menu.numbers", numbers),
        })
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 8,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };

        var content = panel.ContentView;
        content.AddSubview(rows);
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            buttons.HeightAnchor.ConstraintGreaterThanOrEqualTo(50),
            rows.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor, 16),
            rows.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor, -16),
            rows.TopAnchor.ConstraintEqualTo(content.TopAnchor, 16),
            rows.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -16),
        });
        return panel;
    }

    private static UIButton EndButton()
    {
        var configuration = UIButtonConfiguration.GlassButtonConfiguration;
        configuration.Title = Texts.Get("menu.end");
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        configuration.BaseForegroundColor = UIColor.SystemRed;
        return UIButton.GetButton(configuration, null);
    }

    private static UISegmentedControl Segments(params string[] keys)
    {
        var actions = keys.Select(key => Styles.MenuItem(Texts.Get(key))).ToArray();
        var control = new UISegmentedControl(CGRect.Empty, actions)
        {
            SelectedSegment = 0,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        control.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        return control;
    }

    // The label gives way to the control: it shrinks and never lies under it.
    private static UIStackView Row(string key, UIView control)
    {
        var label = Styles.Label(Texts.Get(key), Styles.Font(UIFontTextStyle.Body), UIColor.Label);
        label.AdjustsFontSizeToFitWidth = true;
        label.MinimumScaleFactor = 0.8f;
        label.SetContentHuggingPriority(200, UILayoutConstraintAxis.Horizontal);
        label.SetContentCompressionResistancePriority(250, UILayoutConstraintAxis.Horizontal);
        control.SetContentHuggingPriority(750, UILayoutConstraintAxis.Horizontal);
        control.SetContentCompressionResistancePriority(1000, UILayoutConstraintAxis.Horizontal);

        var row = new UIStackView(new UIView[] { label, control })
        {
            Alignment = UIStackViewAlignment.Center,
            Spacing = 8,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        row.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        return row;
    }
}

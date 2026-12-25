// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row whose value is chosen from a menu: the name, then the mark and the value.
internal sealed class SettingCell : FollowingCell
{
    private readonly UILabel _name = Styles.Label(Styles.Font(UIFontTextStyle.Body), UIColor.Label);
    private readonly PillView _mark = new();
    private readonly UILabel _fixed = Styles.Label(Styles.Font(UIFontTextStyle.Body), UIColor.SecondaryLabel);
    private UIButton? _value;
    private UIStackView? _all;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;
    private SettingRowViewModel? _row;

    // UIKit makes the cells of a registered class.
    public SettingCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(SettingRowViewModel row)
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

        if (_value is null || _all is null)
        {
            Build();
        }

        var largest = Styles.HasLargestTexts;
        _all!.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _all.Alignment = largest ? UIStackViewAlignment.Leading : UIStackViewAlignment.Center;

        _name.Text = row.Name;
        _mark.Text = row.MarkText;
        _mark.Hidden = row.MarkText.Length == 0;

        var button = _value!;
        button.Hidden = !row.CanChange;
        _fixed.Hidden = row.CanChange;
        _fixed.Text = row.Value;
        var configuration = button.Configuration!;
        configuration.Title = row.Value;
        button.Configuration = configuration;
        if (!ReferenceEquals(row.Menu, _menu))
        {
            _menu = row.Menu;
            button.Menu = MenuActions.Sections(_menu);
        }

        // VoiceOver hears one thing for the row: the button, or the row itself where there is none.
        button.AccessibilityLabel = row.Name;
        button.AccessibilityValue = row.SpokenValue;
        ContentView.IsAccessibilityElement = !row.CanChange;
        ContentView.AccessibilityLabel = row.Name;
        ContentView.AccessibilityValue = row.SpokenValue;
        ContentView.AccessibilityTraits = UIAccessibilityTrait.Button | UIAccessibilityTrait.NotEnabled;
    }

    private void Build()
    {
        IsAccessibilityElement = false;
        _name.Lines = 0;
        _name.IsAccessibilityElement = false;
        _fixed.IsAccessibilityElement = false;

        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.BaseForegroundColor = UIColor.SecondaryLabel;
        configuration.Indicator = UIButtonConfigurationIndicator.Popup;

        // No inset at the end, so that the arrows stand level with the ends of the other rows.
        configuration.ContentInsets = new NSDirectionalEdgeInsets(8, 8, 8, 0);
        _value = UIButton.GetButton(configuration, null);
        _value.ShowsMenuAsPrimaryAction = true;
        _value.TranslatesAutoresizingMaskIntoConstraints = false;

        // A long value, such as a file's name, wraps before the row's name does.
        _name.SetContentCompressionResistancePriority(751, UILayoutConstraintAxis.Horizontal);
        _value.SetContentCompressionResistancePriority(749, UILayoutConstraintAxis.Horizontal);
        _value.SetContentHuggingPriority(751, UILayoutConstraintAxis.Horizontal);
        _fixed.SetContentHuggingPriority(751, UILayoutConstraintAxis.Horizontal);

        var end = new UIStackView([_mark, _value, _fixed])
        {
            Spacing = 8,
            Alignment = UIStackViewAlignment.Center,
        };
        _all = new UIStackView([_name, end])
        {
            Spacing = 8,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(_all);
        var margins = ContentView.LayoutMarginsGuide;

        // Just below required, as the cell's height is an estimate until this has been measured.
        var bottom = _all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -4);
        bottom.Priority = 999;
        NSLayoutConstraint.ActivateConstraints(
        [
            _value.WidthAnchor.ConstraintGreaterThanOrEqualTo(44),
            _value.HeightAnchor.ConstraintGreaterThanOrEqualTo(44),
            _all.HeightAnchor.ConstraintGreaterThanOrEqualTo(44),
            _all.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            _all.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            _all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 4),
            bottom,
            SeparatorLayoutGuide.LeadingAnchor.ConstraintEqualTo(_name.LeadingAnchor),
        ]);
    }
}

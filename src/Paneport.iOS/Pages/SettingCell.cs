// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row whose value is chosen from a menu: the name, then the mark and the value.
internal sealed class SettingCell : FollowingCell
{
    // A stack gives texts that can wrap equal shares of its width, with a constraint of its own that Apple does not
    // document (others found it with the priority 759). These are stronger, so that a value takes the width that it
    // needs and stands at the end of the row. A long value, such as a file's name, wraps before the row's name does.
    private const float NameKeepsItsWidth = 998;
    private const float ValueKeepsItsWidth = 997;

    private readonly UILabel _name = Styles.Label(Styles.Font(UIFontTextStyle.Body), UIColor.Label);
    private readonly PillView _mark = new();
    private readonly UILabel _fixed = Styles.Label(Styles.Font(UIFontTextStyle.Body), UIColor.SecondaryLabel);
    private UIButton? _value;
    private UIStackView? _all;
    private UIStackView? _end;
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

        if (_value is null || _all is null || _end is null)
        {
            Build();
        }

        var largest = Styles.HasLargestTexts;
        _all!.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _all.Alignment = largest ? UIStackViewAlignment.Leading : UIStackViewAlignment.Center;
        _end!.Axis = _all.Axis;
        _end.Alignment = _all.Alignment;

        _name.Text = row.Name;
        _mark.Text = row.MarkText;
        _mark.Hidden = row.MarkText.Length == 0;

        var button = _value!;
        button.Hidden = !row.CanChange;
        _fixed.Hidden = row.CanChange;
        var alignment = largest ? UITextAlignment.Natural : UITextAlignment.Right;
        _fixed.AttributedText = Styles.Value(row.Value, alignment, UIColor.SecondaryLabel);
        var configuration = button.Configuration!;
        configuration.AttributedTitle = Styles.Value(row.Value, alignment);
        configuration.TitleLineBreakMode = Styles.WrapOf(row.Value);

        // No inset at the end, so that the arrows stand level with the ends of the other rows, and none at the start
        // while the value stands below the name.
        configuration.ContentInsets = new NSDirectionalEdgeInsets(8, largest ? 0 : 8, 8, 0);
        configuration.TitleAlignment = largest
            ? UIButtonConfigurationTitleAlignment.Leading
            : UIButtonConfigurationTitleAlignment.Trailing;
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
        _fixed.Lines = 0;
        _name.IsAccessibilityElement = false;
        _fixed.IsAccessibilityElement = false;

        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.BaseForegroundColor = UIColor.SecondaryLabel;
        configuration.Indicator = UIButtonConfigurationIndicator.Popup;
        _value = UIButton.GetButton(configuration, null);
        _value.ShowsMenuAsPrimaryAction = true;
        _value.TranslatesAutoresizingMaskIntoConstraints = false;

        _name.SetContentCompressionResistancePriority(NameKeepsItsWidth, UILayoutConstraintAxis.Horizontal);
        foreach (var value in (UIView[])[_value, _fixed])
        {
            value.SetContentCompressionResistancePriority(ValueKeepsItsWidth, UILayoutConstraintAxis.Horizontal);
            value.SetContentHuggingPriority(ValueKeepsItsWidth, UILayoutConstraintAxis.Horizontal);
        }

        _end = new UIStackView([_mark, _value, _fixed]) { Spacing = 8 };
        _all = new UIStackView([_name, _end])
        {
            Spacing = 8,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(_all);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _value.WidthAnchor.ConstraintGreaterThanOrEqualTo(44).Yielding(),
            _value.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Yielding(),
            _all.HeightAnchor.ConstraintGreaterThanOrEqualTo(44),
            _all.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            _all.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            _all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 4),
            _all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -4).Yielding(),
            SeparatorLayoutGuide.LeadingAnchor.ConstraintEqualTo(_name.LeadingAnchor),
        ]);
    }
}

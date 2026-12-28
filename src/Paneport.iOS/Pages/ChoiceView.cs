// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.IOS.Pages;

// A few choices on iOS's segments. Their names do not grow with the largest texts, so a menu takes their place then.
internal sealed class ChoiceView : UIStackView
{
    private readonly IReadOnlyList<string> _names;
    private readonly Action<int> _choose;
    private readonly UISegmentedControl _segments;
    private readonly UIButton _menu;

    // UIKit's controls keep the handler, so it must not hold this view.
    public ChoiceView(IReadOnlyList<string> names, Action<int> choose)
    {
        _names = names;
        _choose = choose;
        _segments = new UISegmentedControl(names.ToArray()) { ApportionsSegmentWidthsByContent = true };
        _segments.ValueChanged += (sender, _) => choose((int)((UISegmentedControl)sender!).SelectedSegment);

        var configuration = UIButtonConfiguration.GrayButtonConfiguration;
        configuration.BaseForegroundColor = UIColor.Label;
        configuration.Indicator = UIButtonConfigurationIndicator.Popup;
        _menu = UIButton.GetButton(configuration, null);
        _menu.ShowsMenuAsPrimaryAction = true;

        // One above the other, because in a row the hidden one would still give the other its height.
        Axis = UILayoutConstraintAxis.Vertical;
        AddArrangedSubview(_segments);
        AddArrangedSubview(_menu);
    }

    public void Show(int chosen, bool canChange = true)
    {
        var largest = Styles.HasLargestTexts;
        _segments.Hidden = largest;
        _menu.Hidden = !largest;
        _segments.SelectedSegment = chosen;
        _segments.Enabled = canChange;
        if (largest)
        {
            var configuration = _menu.Configuration!;
            configuration.AttributedTitle = Styles.ButtonTitle(_names[chosen], Styles.Font(UIFontTextStyle.Body));
            _menu.Configuration = configuration;
            _menu.Menu = MenuOf(chosen);
            _menu.Enabled = canChange;
        }
    }

    private UIMenu MenuOf(int chosen)
    {
        var choose = _choose;
        return UIMenu.Create([.. _names.Select((name, index) =>
        {
            var action = UIAction.Create(name, null, null, _ => choose(index));
            action.State = index == chosen ? UIMenuElementState.On : UIMenuElementState.Off;
            return action;
        })]);
    }
}

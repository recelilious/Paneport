// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The presets of the frame rate by heat, with the curve of the chosen one (native-pages.md section 25).
internal sealed class HeatCurveCell : FollowingCell
{
    // On a phone that lies on its side it stands in the middle of the row: a wider chart would be flat.
    private const int Widest = 560;

    // What the handlers of the controls reach, as in TitleHeadCell.
    private readonly StrongBox<HeatCurveRowViewModel?> _row = new();
    private readonly HeatChartView _chart = new();
    private readonly UILabel _words = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
    private UISegmentedControl? _presets;
    private UIButton? _menu;

    // UIKit makes the cells of a registered class.
    public HeatCurveCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(HeatCurveRowViewModel row)
    {
        _row.Value = row;
        Follow(row);
    }

    protected override void Render()
    {
        if (_row.Value is not { } row)
        {
            return;
        }

        if (_presets is null || _menu is null)
        {
            Build();
        }

        // The names of iOS's segments and the texts of the chart do not grow with the largest texts. A menu and a
        // sentence do.
        var largest = Styles.HasLargestTexts;
        _presets!.Hidden = largest;
        _menu!.Hidden = !largest;
        _words.Hidden = !largest;

        var chosen = HeatCurveRowViewModel.Presets.ToList().FindIndex(option => option.Preset == row.Preset);
        _presets.SelectedSegment = chosen;
        _presets.Enabled = row.CanChange;
        if (largest)
        {
            var configuration = _menu.Configuration!;
            configuration.AttributedTitle = Styles.ButtonTitle(
                HeatCurveRowViewModel.Presets[chosen].Name, Styles.Font(UIFontTextStyle.Body));
            _menu.Configuration = configuration;
            _menu.Menu = MenuOf(chosen);
            _menu.Enabled = row.CanChange;
        }

        _chart.Show(row);
        _words.Text = row.Words;
    }

    private void Build()
    {
        IsAccessibilityElement = false;
        var shown = _row;
        var names = HeatCurveRowViewModel.Presets.Select(option => option.Name).ToArray();
        _presets = new UISegmentedControl(names) { ApportionsSegmentWidthsByContent = true };
        _presets.ValueChanged += (sender, _) =>
        {
            var segment = (int)((UISegmentedControl)sender!).SelectedSegment;
            shown.Value?.Choose(HeatCurveRowViewModel.Presets[segment].Preset);
        };

        var configuration = UIButtonConfiguration.GrayButtonConfiguration;
        configuration.BaseForegroundColor = UIColor.Label;
        configuration.Indicator = UIButtonConfigurationIndicator.Popup;
        _menu = UIButton.GetButton(configuration, null);
        _menu.ShowsMenuAsPrimaryAction = true;

        // VoiceOver hears it from the chart.
        _words.IsAccessibilityElement = false;

        var all = new UIStackView([_presets, _menu, _chart, _words])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 16,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(all);
        var margins = ContentView.LayoutMarginsGuide;
        var width = all.WidthAnchor.ConstraintEqualTo(margins.WidthAnchor);
        width.Priority = (float)UILayoutPriority.DefaultHigh;
        NSLayoutConstraint.ActivateConstraints(
        [
            width,
            all.WidthAnchor.ConstraintLessThanOrEqualTo(Widest),
            all.WidthAnchor.ConstraintLessThanOrEqualTo(margins.WidthAnchor),
            all.CenterXAnchor.ConstraintEqualTo(margins.CenterXAnchor),
            all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 16),
            all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -14).Yielding(),
            SeparatorLayoutGuide.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
        ]);
    }

    private UIMenu MenuOf(int chosen)
    {
        var shown = _row;
        return UIMenu.Create([.. HeatCurveRowViewModel.Presets.Select((option, index) =>
        {
            var action = UIAction.Create(option.Name, null, null, _ => shown.Value?.Choose(option.Preset));
            action.State = index == chosen ? UIMenuElementState.On : UIMenuElementState.Off;
            return action;
        })]);
    }
}

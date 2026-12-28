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
    private ChoiceView? _presets;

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

        _presets ??= Build();
        _presets.Show(
            HeatCurveRowViewModel.Presets.ToList().FindIndex(option => option.Preset == row.Preset), row.CanChange);

        // The texts of the chart do not grow with the largest texts. A sentence does.
        _words.Hidden = !Styles.HasLargestTexts;
        _words.Text = row.Words;
        _chart.Show(row);
    }

    private ChoiceView Build()
    {
        IsAccessibilityElement = false;
        var shown = _row;
        var presets = new ChoiceView(
            [.. HeatCurveRowViewModel.Presets.Select(option => option.Name)],
            index => shown.Value?.Choose(HeatCurveRowViewModel.Presets[index].Preset));

        // VoiceOver hears it from the chart.
        _words.IsAccessibilityElement = false;

        var all = new UIStackView([presets, _chart, _words])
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
        return presets;
    }
}

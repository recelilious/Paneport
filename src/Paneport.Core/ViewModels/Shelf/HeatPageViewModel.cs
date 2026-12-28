// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The page of the frame rate by heat (<c>docs/design/native-pages.md</c> section 25), which the page of the defaults
/// opens: the presets, the curve of the chosen one, and the two numbers of Custom.
/// </summary>
public sealed class HeatPageViewModel : RowsPageViewModel
{
    private readonly StoredDefaults _stored;
    private readonly HeatCurveRowViewModel _curve;
    private readonly StepperRowViewModel _coolRate;
    private readonly StepperRowViewModel _hotRate;

    // Where a finger has moved the points, until it leaves.
    private HeatPoints? _moved;

    internal HeatPageViewModel(StoredDefaults stored, ILog log)
        : base(log)
    {
        _stored = stored;
        _curve = new(Header, Choose, Move, EndMove);
        _coolRate = new(
            SettingsTexts.CoolRate, HeatPoints.Minimum, HeatPoints.Maximum, SettingsTexts.Rate,
            rate => stored.ChangePoints(points => points.WithNormal(rate)));
        _hotRate = new(
            SettingsTexts.HotRate, HeatPoints.Minimum, HeatPoints.Maximum, SettingsTexts.Rate,
            rate => stored.ChangePoints(points => points.WithHigh(rate)));
    }

    /// <inheritdoc/>
    public override string Header => TitlePageTexts.FrameRateWhenHot;

    // The latest save, which does not fail; tests await it.
    internal Task Saved => _stored.Saved;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => _stored.ReadAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _stored.Changed += OnChanged;
        Update();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _stored.Changed -= OnChanged;
        EndMove();
    }

    private void OnChanged(object? sender, EventArgs e) => Update();

    private void Choose(HeatPreset preset) => _stored.Change(defaults => defaults with
    {
        Graphics = (defaults.Graphics ?? new GraphicsSettings()) with { HeatPreset = preset },
    });

    private void Move(HeatPoints points)
    {
        _moved = points;
        Update();
    }

    private void EndMove()
    {
        if (_moved is { } points)
        {
            _moved = null;
            if (points != _stored.Points)
            {
                _stored.ChangePoints(_ => points);
            }
        }
    }

    private void Update()
    {
        var isCustom = _stored.Preset == HeatPreset.Custom;
        var custom = _moved ?? _stored.Points;
        _curve.CanChange = _stored.IsRead;
        _curve.Preset = _stored.Preset;
        _curve.Points = HeatCurve.PointsOf(_stored.Preset, custom);
        _coolRate.Number = custom.Normal;
        _coolRate.CanChange = _stored.IsRead;
        _hotRate.Number = custom.High;
        _hotRate.CanChange = _stored.IsRead;

        var footer = UiLanguage.Sentences(
            isCustom ? DefaultsTexts.MoveThePoints : string.Empty,
            DefaultsTexts.HeatComesAndGoes,
            _stored.Limit > 0 ? TitlePageTexts.RateIsFixed(_stored.Limit) : string.Empty);
        Show(
        [
            new(
                "curve",
                string.Empty,
                isCustom ? [_curve, _coolRate, _hotRate] : [_curve],
                _stored.SaveFailed ? SettingsTexts.SaveFailed : footer),
        ]);
    }
}

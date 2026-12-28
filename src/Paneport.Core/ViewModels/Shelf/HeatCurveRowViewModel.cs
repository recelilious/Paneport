// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Heat;
using Paneport.Core.Settings;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The presets of the frame rate by heat, with the curve of the chosen one.</summary>
public sealed partial class HeatCurveRowViewModel : RowViewModel
{
    private readonly Action<HeatPreset> _choose;
    private readonly Action<HeatPoints> _move;
    private readonly Action _endMove;

    internal HeatCurveRowViewModel(
        string name, Action<HeatPreset> choose, Action<HeatPoints> move, Action endMove)
        : base(name)
    {
        _choose = choose;
        _move = move;
        _endMove = endMove;
    }

    /// <summary>Gets the presets in their order.</summary>
    public static IReadOnlyList<HeatPresetOption> Presets => HeatPresetOption.Supported;

    /// <summary>Gets the preset in force.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMove))]
    public partial HeatPreset Preset { get; internal set; } = HeatPreset.Balanced;

    /// <summary>Gets the two points of its curve.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Words))]
    public partial HeatPoints Points { get; internal set; } = HeatPoints.Default;

    /// <summary>Gets whether another preset can be chosen now.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMove))]
    public partial bool CanChange { get; internal set; }

    /// <summary>Gets whether a finger can move the points, which are the player's own only in Custom.</summary>
    public bool CanMove => CanChange && Preset == HeatPreset.Custom;

    /// <summary>Gets the curve in words, for a screen reader and for texts that are too large for the chart.</summary>
    public string Words => DefaultsTexts.HeatInWords(Points.Normal, Points.High);

    /// <summary>Takes the player's choice.</summary>
    /// <param name="preset">The preset.</param>
    public void Choose(HeatPreset preset)
    {
        if (CanChange)
        {
            _choose(preset);
        }
    }

    /// <summary>Shows the points where a finger has moved them. Nothing is saved while the finger is down.</summary>
    /// <param name="points">The points.</param>
    public void Move(HeatPoints points)
    {
        if (CanMove && points.IsValid)
        {
            _move(points);
        }
    }

    /// <summary>Saves the points as they are when the finger leaves.</summary>
    public void EndMove() => _endMove();
}

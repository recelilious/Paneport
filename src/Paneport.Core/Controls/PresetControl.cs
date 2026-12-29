// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>One control of a <see cref="ControlPreset"/>.</summary>
/// <param name="Face">How it looks.</param>
/// <param name="Anchor">What its place counts from, inside the safe area.</param>
/// <param name="X">
/// Its center in points from the left or right edge towards the middle, or from the middle to the right.
/// </param>
/// <param name="Y">Its center in points from the lower or upper edge.</param>
/// <param name="Action">What it does.</param>
public sealed record PresetControl(ControlFace Face, ControlAnchor Anchor, int X, int Y, ControlAction Action)
{
    /// <summary>Gets its own size in percent, on top of the preset's size.</summary>
    public int Size { get; init; } = 100;

    /// <summary>Gets how strongly it is drawn in percent, or null where the preset's strength holds.</summary>
    public int? Strength { get; init; }

    /// <summary>Gets the word that the user gave it, or null.</summary>
    public string? Label { get; init; }

    /// <summary>Gets how long it holds down what it sends.</summary>
    public PressMode Press { get; init; }

    /// <summary>
    /// Gets what a stick that sends <see cref="ControlActionKind.DirectionKeys"/> holds down as well while it is
    /// pushed to its edge, such as the key to run.
    /// </summary>
    public ControlAction EdgeAction { get; init; }
}

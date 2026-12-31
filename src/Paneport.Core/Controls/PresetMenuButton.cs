// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// The button that opens the menu while a title runs. A preset can move it, resize it and make it fainter, and never
/// take it away. It is none of the controls: it sends nothing, and it gives way to them.
/// </summary>
public sealed record PresetMenuButton
{
    /// <summary>
    /// Gets where the user put it, or null for the usual place. Where a control lies there, it stands beside it.
    /// </summary>
    public ControlSpot? Spot { get; init; }

    /// <summary>Gets the size in percent.</summary>
    public int Size { get; init; } = 100;

    /// <summary>Gets how strongly it is drawn in percent.</summary>
    public int Strength { get; init; } = 100;
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>A place on the screen as a preset holds it.</summary>
/// <param name="Anchor">What the place counts from.</param>
/// <param name="X">
/// The middle in points from there, inwards from a corner, and to the right from the middle of an edge.
/// </param>
/// <param name="Y">The middle in points from the edge.</param>
public readonly record struct ControlSpot(ControlAnchor Anchor, int X, int Y);

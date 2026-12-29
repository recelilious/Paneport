// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// A line on which a dragged control stands in line with another one, or with the middle of the screen.
/// </summary>
/// <param name="IsUpright">Whether the line runs from the upper edge to the lower one.</param>
/// <param name="At">Where it is, from the left edge for an upright line, otherwise from the upper edge.</param>
public readonly record struct ControlGuide(bool IsUpright, double At);

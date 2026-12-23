// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>A finger that is down.</summary>
/// <param name="Id">The number of the finger.</param>
/// <param name="X">From 0 at the left edge to 65535 at the right edge.</param>
/// <param name="Y">From 0 at the top edge to 65535 at the bottom edge.</param>
public readonly record struct InputTouch(uint Id, int X, int Y);

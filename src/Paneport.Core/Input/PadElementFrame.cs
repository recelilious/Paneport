// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Where one control lies on a particular screen, in points.</summary>
/// <param name="Element">The control.</param>
/// <param name="Drawn">What it draws.</param>
/// <param name="Hit">What takes its touches, at least 44 points each way.</param>
public readonly record struct PadElementFrame(PadElement Element, PadRect Drawn, PadRect Hit)
{
    /// <summary>Gets the center of the control.</summary>
    public PadPoint Center => Drawn.Center;
}

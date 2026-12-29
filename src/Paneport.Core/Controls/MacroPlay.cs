// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>How often a macro runs for a touch.</summary>
public enum MacroPlay
{
    /// <summary>Once.</summary>
    Once,

    /// <summary>Again and again while the finger is on the control.</summary>
    WhileHeld,

    /// <summary>Again and again from one touch to the next.</summary>
    UntilNextTouch,
}

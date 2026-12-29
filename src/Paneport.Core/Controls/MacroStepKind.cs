// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>What a step of a macro does.</summary>
public enum MacroStepKind
{
    /// <summary>Presses a key or button and lets it go.</summary>
    Tap,

    /// <summary>Presses it and keeps it down.</summary>
    Down,

    /// <summary>Lets it go.</summary>
    Up,

    /// <summary>Waits.</summary>
    Wait,
}

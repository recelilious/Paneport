// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Compat;

/// <summary>The <c>play.controls</c> values of C-0008 section 2.</summary>
public enum ControlsMode
{
    /// <summary>The app chooses.</summary>
    Auto,

    /// <summary>The on-screen controls.</summary>
    OnScreen,

    /// <summary>A game controller.</summary>
    Controller,

    /// <summary>Touches on the game alone.</summary>
    TouchOnly,
}

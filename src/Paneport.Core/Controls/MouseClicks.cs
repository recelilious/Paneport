// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>How a finger on the picture clicks.</summary>
public enum MouseClicks
{
    /// <summary>A tap clicks the left button, and a finger that stays holds it.</summary>
    TapAndHold,

    /// <summary>One finger is the left button, two are the right one, three the middle one.</summary>
    Fingers,

    /// <summary>The left half is the left button, the right half the right one, both the middle one.</summary>
    Halves,

    /// <summary>Not at all: only controls click.</summary>
    ControlsOnly,
}

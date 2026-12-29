// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>The parts of a mouse that a control can send.</summary>
public enum MousePart
{
    /// <summary>The left button.</summary>
    Left,

    /// <summary>The right button.</summary>
    Right,

    /// <summary>The middle button.</summary>
    Middle,

    /// <summary>The first extra button.</summary>
    Extra1,

    /// <summary>The second extra button.</summary>
    Extra2,

    /// <summary>One notch of the wheel, up.</summary>
    NotchUp,

    /// <summary>One notch of the wheel, down.</summary>
    NotchDown,

    /// <summary>The wheel, as far as the finger turns it.</summary>
    Wheel,

    /// <summary>The motion of the mouse.</summary>
    Move,
}

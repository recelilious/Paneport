// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>The buttons of a mouse, with the values of the <c>PP_MOUSE_</c> constants of <c>input.h</c>.</summary>
public enum MouseButton : uint
{
    /// <summary>The left button.</summary>
    Left = 1,

    /// <summary>The right button.</summary>
    Right = 2,

    /// <summary>The middle button.</summary>
    Middle = 3,

    /// <summary>The first extra button.</summary>
    Extra1 = 4,

    /// <summary>The second extra button.</summary>
    Extra2 = 5,
}

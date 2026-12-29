// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>A sign that stands on a control in place of a word, or beside one.</summary>
public enum ControlSign
{
    /// <summary>No sign.</summary>
    None,

    /// <summary>That of the View button.</summary>
    View,

    /// <summary>That of the Menu button.</summary>
    Menu,

    /// <summary>A keyboard, for the phone's own.</summary>
    Keyboard,

    /// <summary>An arrow, for a macro.</summary>
    Macro,

    /// <summary>A mouse.</summary>
    Mouse,

    /// <summary>A mouse whose left button is filled.</summary>
    LeftButton,

    /// <summary>A mouse whose right button is filled.</summary>
    RightButton,

    /// <summary>A mouse whose wheel is filled.</summary>
    MiddleButton,
}

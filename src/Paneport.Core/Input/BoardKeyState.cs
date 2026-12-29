// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Whether a key of the app's keyboard is down.</summary>
public enum BoardKeyState
{
    /// <summary>It is up.</summary>
    Up,

    /// <summary>A finger holds it, or a tap left it down for the next key.</summary>
    Down,

    /// <summary>It stays down until it is tapped again.</summary>
    Locked,
}

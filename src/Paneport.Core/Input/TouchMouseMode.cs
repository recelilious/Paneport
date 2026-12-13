// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>How touches on the game view become mouse input (docs/design/input.md section 9).</summary>
public enum TouchMouseMode
{
    /// <summary>The pointer jumps to the finger, as on a touch screen.</summary>
    Direct,

    /// <summary>The finger moves the pointer by its motion, as on a trackpad.</summary>
    Trackpad,

    /// <summary>Touches on the game view do nothing.</summary>
    Off,
}

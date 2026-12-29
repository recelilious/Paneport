// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>How a finger on the picture moves the mouse.</summary>
public enum MouseMovement
{
    /// <summary>The pointer goes to the finger.</summary>
    Direct,

    /// <summary>The pointer goes as far as the finger does, as on a trackpad.</summary>
    Trackpad,

    /// <summary>The finger turns the view of a 3D game: motion without a pointer.</summary>
    Look,

    /// <summary>Not at all.</summary>
    Off,
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>What the x of a <see cref="PadElement"/> counts from.</summary>
public enum PadAnchor
{
    /// <summary>The frame's left edge, toward the right.</summary>
    Left,

    /// <summary>The frame's middle, toward the right.</summary>
    Middle,

    /// <summary>The frame's right edge, toward the left.</summary>
    Right,
}

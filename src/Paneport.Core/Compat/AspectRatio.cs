// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Compat;

/// <summary>
/// The shape of the monitor that the game sees, and so of its picture on the screen, the
/// <c>graphics.aspectRatio</c> field (docs/design/compat-db.md).
/// </summary>
/// <remarks>The default value, <see cref="Screen"/>, is also the schema default.</remarks>
public enum AspectRatio
{
    /// <summary>The shape of the device's screen, which the picture fills, written <c>screen</c>.</summary>
    Screen,

    /// <summary>16 to 9, written <c>16:9</c>.</summary>
    Ratio16x9,

    /// <summary>16 to 10, written <c>16:10</c>.</summary>
    Ratio16x10,

    /// <summary>4 to 3, written <c>4:3</c>.</summary>
    Ratio4x3,
}

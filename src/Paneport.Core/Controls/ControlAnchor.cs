// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// What a control's place counts from, so that it stays under the same thumb on a larger or smaller phone.
/// </summary>
public enum ControlAnchor
{
    /// <summary>The lower left corner.</summary>
    BottomLeft,

    /// <summary>The lower right corner.</summary>
    BottomRight,

    /// <summary>The middle of the lower edge.</summary>
    BottomMiddle,

    /// <summary>The upper left corner.</summary>
    TopLeft,

    /// <summary>The upper right corner.</summary>
    TopRight,

    /// <summary>The middle of the upper edge.</summary>
    TopMiddle,
}

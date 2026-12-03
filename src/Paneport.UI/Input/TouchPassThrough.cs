// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Paneport.UI.Input;

/// <summary>
/// Decides which view a touch belongs to: the overlay or the game view under it
/// (docs/design/game-view-and-overlay.md section 6). It has no state and needs no UIKit.
/// </summary>
public static class TouchPassThrough
{
    /// <summary>Tells whether the overlay keeps a touch at a point.</summary>
    /// <param name="root">The overlay's root.</param>
    /// <param name="point">The point in the root's coordinates.</param>
    /// <returns>
    /// True if something other than the root and its own template is hit, a disabled control
    /// included; false if the touch goes to the game view.
    /// </returns>
    public static bool Keeps(TopLevel root, Point point)
    {
        ArgumentNullException.ThrowIfNull(root);

        // Disabled controls are included, because a tap on a disabled button must not reach the
        // game under it.
        var hit = root.InputHitTest(point, enabledElementsOnly: false);
        if (hit is null || ReferenceEquals(hit, root))
        {
            return false;
        }

        // A part of another control's template has that control as its templated parent, so only
        // the root's own parts, such as its content presenter, pass.
        return hit is not StyledElement element || !ReferenceEquals(element.TemplatedParent, root);
    }
}

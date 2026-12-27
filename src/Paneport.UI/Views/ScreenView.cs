// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The content of the overlay view's root: an overlay over the game view, or nothing while no game shows
/// (docs/design/game-view-and-overlay.md section 2). It has no background, so it draws and catches
/// nothing of its own.
/// </summary>
public sealed class ScreenView : Panel
{
    /// <summary>Gets or sets the overlay, or null for none.</summary>
    public Control? Overlay
    {
        get => Children is [var overlay] ? overlay : null;
        set
        {
            if (ReferenceEquals(Overlay, value))
            {
                return;
            }

            Children.Clear();
            if (value is not null)
            {
                Children.Add(value);
            }
        }
    }

    /// <summary>Gets whether an overlay is shown.</summary>
    public bool IsOverlayShown => Overlay is not null;
}

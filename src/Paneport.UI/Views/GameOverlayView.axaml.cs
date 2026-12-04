// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>The overlay over a running game: the menu button, the in-game menu and the HUD.</summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.GameOverlayViewModel"/>.</remarks>
public sealed partial class GameOverlayView : UserControl
{
    /// <summary>Creates the overlay.</summary>
    public GameOverlayView()
    {
        InitializeComponent();
    }
}

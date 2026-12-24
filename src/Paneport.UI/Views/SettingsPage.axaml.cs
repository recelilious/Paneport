// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The Settings page: the locale for game sessions, the way touches on the game act as the mouse, the frame rate caps of the thermal states, the button that opens the Input check page, the Steam sign-in state, and the JIT state with the button that opens the JIT setup page.
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.SettingsViewModel"/>.</remarks>
public sealed partial class SettingsPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public SettingsPage()
    {
        InitializeComponent();
    }
}

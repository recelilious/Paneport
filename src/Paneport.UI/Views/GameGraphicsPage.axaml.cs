// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>The graphics settings of one title: the resolution, the upscaling and the frame rate limit.</summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.GameGraphicsViewModel"/>.</remarks>
public sealed partial class GameGraphicsPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public GameGraphicsPage()
    {
        InitializeComponent();
    }
}

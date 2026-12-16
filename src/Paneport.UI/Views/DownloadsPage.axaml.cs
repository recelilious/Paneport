// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The Downloads page: each download of the Steam library with its progress and the buttons that
/// fit its state (S7.1.8).
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.DownloadsViewModel"/>.</remarks>
public sealed partial class DownloadsPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public DownloadsPage()
    {
        InitializeComponent();
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The page of a Steam title: its state with the progress of a download, its size and rating, and
/// the actions that fit its state (S7.1.8).
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.SteamTitleDetailsViewModel"/>.</remarks>
public sealed partial class SteamTitleDetailsPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public SteamTitleDetailsPage()
    {
        InitializeComponent();
    }
}

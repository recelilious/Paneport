// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The page that brings a game in: a folder, its program and its name, with the progress of the
/// copy.
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.ImportViewModel"/>.</remarks>
public sealed partial class ImportPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public ImportPage()
    {
        InitializeComponent();
    }
}

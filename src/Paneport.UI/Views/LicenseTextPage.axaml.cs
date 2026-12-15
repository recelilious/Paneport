// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The full text of one component of the open-source licenses screen, in paragraphs.
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.LicenseTextViewModel"/>.</remarks>
public sealed partial class LicenseTextPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public LicenseTextPage()
    {
        InitializeComponent();
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The open-source licenses screen: the components of the notices in order, each of which opens its
/// full text, or the placeholder or the message that says why it cannot list them.
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.LicensesViewModel"/>.</remarks>
public sealed partial class LicensesPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public LicensesPage()
    {
        InitializeComponent();
    }
}

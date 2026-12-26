// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// One page without the shell around it: its view, that it loads, and why it could not. The iOS head puts it into
/// its native frame, whose bar has the page's heading and the way back (docs/design/native-pages.md section 15).
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.PageViewModel"/>.</remarks>
public sealed partial class HostedPage : UserControl
{
    /// <summary>Creates the view.</summary>
    public HostedPage()
    {
        InitializeComponent();
    }
}

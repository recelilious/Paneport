// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The JIT setup screen: the steps, the Enable JIT button, the state of the host's JIT provider
/// with a progress indicator, the reason of a failure, and the warnings of C-0006 sections 3 and 6.
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.JitSetupViewModel"/>.</remarks>
public sealed partial class JitSetupPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public JitSetupPage()
    {
        InitializeComponent();
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The console of the device test flavor: it runs a Windows test program, shows what the program
/// and the runtime write, and sums up the run (stage S4.0.2).
/// </summary>
/// <remarks>
/// Its data context is a <see cref="Core.ViewModels.ConsoleViewModel"/>. The main app does not
/// have it: no template of <c>App.axaml</c> builds it, and the device test flavor registers it with
/// <see cref="ViewTemplates.For{T}"/>.
/// </remarks>
public sealed partial class ConsolePage : UserControl
{
    /// <summary>Creates the page.</summary>
    public ConsolePage()
    {
        InitializeComponent();
    }
}

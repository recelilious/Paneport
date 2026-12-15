// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Paneport.Core.ViewModels;

namespace Paneport.UI.Views;

/// <summary>
/// The Library page, which lists the titles. Choosing a title opens its Title details page. With
/// the Steam library it also shows the sync, the downloads, a search box and a filter, and the list
/// builds only the rows that the screen shows.
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.LibraryViewModel"/>.</remarks>
public sealed partial class LibraryPage : UserControl
{
    private bool _virtualized;

    /// <summary>Creates the page.</summary>
    public LibraryPage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => VirtualizeForSteam();
    }

    // A list of thousands of Steam titles must not build a row for each. The effective viewport of
    // the page's one scroll viewer tells the panel which rows to build. Without the Steam library
    // the list stays as it was, with all its rows.
    private void VirtualizeForSteam()
    {
        if (_virtualized || DataContext is not LibraryViewModel { HasSteam: true })
        {
            return;
        }

        _virtualized = true;
        TitleList.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
        TitleList.Classes.Add("virtualized");
    }
}

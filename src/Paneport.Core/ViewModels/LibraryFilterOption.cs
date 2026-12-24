// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels;

/// <summary>One choice of the Library page's filter, and whether it is the one made.</summary>
public sealed partial class LibraryFilterOption : ObservableObject
{
    internal LibraryFilterOption(LibraryFilter filter)
    {
        Filter = filter;
    }

    /// <summary>Gets the filter that the choice sets.</summary>
    public LibraryFilter Filter { get; }

    /// <summary>Gets the name that the page shows.</summary>
    public string Name => Filter switch
    {
        LibraryFilter.Games => LibraryTexts.FilterGames,
        LibraryFilter.Installed => LibraryTexts.FilterInstalled,
        LibraryFilter.Everything => LibraryTexts.FilterEverything,
        _ => throw new UnreachableException(),
    };

    /// <summary>Gets whether this is the filter that is on.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; internal set; }
}

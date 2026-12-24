// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels;

/// <summary>
/// An entry of the shell's navigation bar: a section, and whether the bar marks it as the one
/// shown.
/// </summary>
public sealed partial class NavigationEntry : ObservableObject
{
    /// <summary>Creates the entry of a section.</summary>
    /// <param name="section">The section that the entry opens.</param>
    public NavigationEntry(ShellSection section)
    {
        Section = section;
    }

    /// <summary>Gets the section that the entry opens.</summary>
    public ShellSection Section { get; }

    /// <summary>
    /// Gets the entry's name. The sections of the developer mode keep the name that <see cref="ShellSection"/>
    /// writes, in every language.
    /// </summary>
    public string Name => Section switch
    {
        ShellSection.Library => LibraryTexts.NavigationLibrary,
        ShellSection.Settings => LibraryTexts.NavigationSettings,
        _ => Section.ToString(),
    };

    /// <summary>Gets a value indicating whether the navigation bar marks this entry.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; internal set; }
}

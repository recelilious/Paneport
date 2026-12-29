// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// A row of a page whose rows stand in groups (<c>docs/design/native-pages.md</c> section 14). The object stays
/// for as long as the row does, and only what changed raises an event.
/// </summary>
public abstract class RowViewModel : ObservableObject
{
    private protected RowViewModel(string name) => Name = name;

    /// <summary>Gets what the row is about.</summary>
    public string Name { get; private set; }

    // For a row whose words follow what it is about just now.
    internal void Rename(string name)
    {
        if (name != Name)
        {
            Name = name;
            OnPropertyChanged(nameof(Name));
        }
    }
}

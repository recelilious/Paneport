// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Files;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A file or a folder of a folder's page. The object stays while the folder holds the name.</summary>
public sealed partial class FileEntryViewModel : ObservableObject
{
    internal FileEntryViewModel(FileItem item, Func<FileEntryViewModel, CancellationToken, Task> open)
    {
        Item = item;
        Name = item.Name;
        OpenCommand = new AsyncRelayCommand(token => open(this, token));
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets what a tap does.</summary>
    public ICommand OpenCommand { get; }

    /// <summary>Gets what the entry is, by which the page draws its symbol.</summary>
    [ObservableProperty]
    public partial FileItemKind Kind { get; private set; }

    /// <summary>Gets the grey line: the number of entries of a folder, that it cannot be read, or the size.</summary>
    [ObservableProperty]
    public partial string Line { get; private set; } = string.Empty;

    /// <summary>Gets the sections of the menu. An entry with nothing to offer has none.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<IReadOnlyList<ShelfMenuItem>> Menu { get; private set; } = [];

    /// <summary>Gets whether the player has ticked it.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; internal set; }

    internal FileItem Item { get; private set; }

    internal void Show(FileItem item, IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu)
    {
        Item = item;
        Kind = item.Kind;
        Line = item.IsUnreadable ? FileTexts.CannotBeRead
            : item.Kind == FileItemKind.Folder ? FileTexts.Items(item.Size)
            : LibraryText.Size(item.Size);
        Menu = menu;
    }
}

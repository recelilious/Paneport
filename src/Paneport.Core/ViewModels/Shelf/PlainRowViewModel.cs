// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>What a row does when it is tapped, which decides how it looks.</summary>
public enum RowKind
{
    /// <summary>It only says something. A command, where it has one, shows nowhere.</summary>
    Fact,

    /// <summary>It opens a page.</summary>
    Page,

    /// <summary>It leaves the app.</summary>
    Web,

    /// <summary>It does something at once.</summary>
    Button,

    /// <summary>It takes something away.</summary>
    Destructive,
}

/// <summary>A row that says something, opens a page or does something.</summary>
public sealed partial class PlainRowViewModel : RowViewModel
{
    internal PlainRowViewModel(string name, RowKind kind, ICommand? command = null)
        : base(name)
    {
        Kind = kind;
        Command = command;
    }

    /// <summary>Gets what a tap does.</summary>
    public RowKind Kind { get; }

    /// <summary>Gets the command that a tap runs, or null.</summary>
    public ICommand? Command { get; }

    /// <summary>Gets the value at the end of the row, or an empty text.</summary>
    [ObservableProperty]
    public partial string Value { get; internal set; } = string.Empty;

    /// <summary>Gets the smaller text under the name, or an empty text.</summary>
    [ObservableProperty]
    public partial string Detail { get; internal set; } = string.Empty;

    /// <summary>Gets whether what the row started still runs.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; internal set; }
}

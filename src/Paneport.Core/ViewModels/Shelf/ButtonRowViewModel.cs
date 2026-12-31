// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A row with a small button at its end.</summary>
public sealed partial class ButtonRowViewModel : RowViewModel
{
    internal ButtonRowViewModel(string name, ICommand command)
        : base(name) => Command = command;

    /// <summary>Gets what the button does.</summary>
    public ICommand Command { get; }

    /// <summary>Gets whether the button opens a page, which its sign says.</summary>
    public bool OpensPage { get; internal init; }

    /// <summary>Gets whether the button can be pressed.</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; internal set; } = true;

    /// <summary>Gets what the button says.</summary>
    [ObservableProperty]
    public partial string ButtonText { get; internal set; } = string.Empty;

    /// <summary>Gets the smaller text under the name, or an empty text.</summary>
    [ObservableProperty]
    public partial string Detail { get; internal set; } = string.Empty;
}

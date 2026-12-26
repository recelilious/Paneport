// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A row with a switch.</summary>
public sealed partial class SwitchRowViewModel : RowViewModel
{
    private readonly Action<bool> _change;

    internal SwitchRowViewModel(string name, Action<bool> change)
        : base(name) => _change = change;

    /// <summary>Gets whether the switch is on.</summary>
    [ObservableProperty]
    public partial bool IsOn { get; internal set; }

    /// <summary>
    /// Takes the player's change. The event of <see cref="IsOn"/> comes in any case, because the switch on the
    /// screen has moved already and goes back when the change was not taken.
    /// </summary>
    /// <param name="on">Where the player moved it to.</param>
    public void Change(bool on)
    {
        _change(on);
        OnPropertyChanged(nameof(IsOn));
    }
}

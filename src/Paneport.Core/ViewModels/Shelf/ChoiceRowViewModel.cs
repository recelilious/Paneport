// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A row with a few choices, which all show at once.</summary>
public sealed partial class ChoiceRowViewModel : RowViewModel
{
    private readonly Action<int> _choose;

    internal ChoiceRowViewModel(string name, IReadOnlyList<string> choices, Action<int> choose)
        : base(name)
    {
        Choices = choices;
        _choose = choose;
    }

    /// <summary>Gets what can be chosen.</summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>Gets the number of the choice in force, from 0.</summary>
    [ObservableProperty]
    public partial int Chosen { get; internal set; }

    /// <summary>Takes the player's choice.</summary>
    /// <param name="index">The number of the choice, from 0.</param>
    public void Choose(int index)
    {
        if (index != Chosen && index >= 0 && index < Choices.Count)
        {
            _choose(index);
        }
    }
}

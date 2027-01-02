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

    /// <summary>Gets what can be chosen. Another list takes its place where that changes.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Choices { get; private set; }

    /// <summary>Gets the number of the choice in force, from 0.</summary>
    [ObservableProperty]
    public partial int Chosen { get; internal set; }

    // The same choices keep their list, so that a view builds anew only what changed.
    internal void Offer(IReadOnlyList<string> choices)
    {
        if (!choices.SequenceEqual(Choices))
        {
            Choices = choices;
        }
    }

    // A view's control may already show a choice that was then not taken.
    internal void ShowChosenAgain() => OnPropertyChanged(nameof(Chosen));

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

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A row whose number goes up and down by one.</summary>
public sealed partial class StepperRowViewModel : RowViewModel
{
    private readonly Func<int, string> _say;
    private readonly Action<int> _change;

    internal StepperRowViewModel(string name, int minimum, int maximum, Func<int, string> say, Action<int> change)
        : base(name)
    {
        Minimum = minimum;
        Maximum = maximum;
        _say = say;
        _change = change;
    }

    /// <summary>Gets the lowest number.</summary>
    public int Minimum { get; }

    /// <summary>Gets the highest number.</summary>
    public int Maximum { get; }

    /// <summary>Gets the number in force.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Value))]
    public partial int Number { get; internal set; }

    /// <summary>Gets the number with its unit.</summary>
    public string Value => _say(Number);

    /// <summary>Gets the highest number with its unit, for which a view keeps room.</summary>
    public string Widest => _say(Maximum);

    /// <summary>Gets whether the number can be changed now.</summary>
    [ObservableProperty]
    public partial bool CanChange { get; internal set; }

    /// <summary>Takes the player's change. The row shows it once it is in force.</summary>
    /// <param name="number">The new number.</param>
    public void Change(int number)
    {
        if (CanChange)
        {
            _change(Math.Clamp(number, Minimum, Maximum));
        }
    }
}

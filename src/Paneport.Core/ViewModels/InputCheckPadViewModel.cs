// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Input;

namespace Paneport.Core.ViewModels;

/// <summary>One connected controller on the Input check page.</summary>
public sealed partial class InputCheckPadViewModel : ObservableObject
{
    /// <summary>Creates the controller.</summary>
    /// <param name="slot">Its player slot, 0 to 3.</param>
    /// <param name="name">Its name, or null when the system gives none.</param>
    /// <param name="state">Its state.</param>
    public InputCheckPadViewModel(int slot, string? name, PadState state)
    {
        Slot = slot;
        Title = string.IsNullOrWhiteSpace(name)
            ? string.Create(CultureInfo.InvariantCulture, $"Controller {slot + 1}")
            : string.Create(CultureInfo.InvariantCulture, $"Controller {slot + 1}: {name}");
        State = state;
    }

    /// <summary>Gets the player slot, 0 to 3.</summary>
    public int Slot { get; }

    /// <summary>Gets the player's number and the controller's name.</summary>
    public string Title { get; }

    /// <summary>Gets the state, as Windows would get it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial PadState State { get; internal set; }

    /// <summary>Gets the state in words, so that the drawing is not the only place that tells it.</summary>
    public string StateText => string.Create(
        CultureInfo.InvariantCulture,
        $"Buttons: {InputNames.OfPadButtons((uint)State.Buttons)}. "
        + $"Left stick: {Axis(State.LeftX)}, {Axis(State.LeftY)}. Right stick: {Axis(State.RightX)}, {Axis(State.RightY)}. "
        + $"Triggers: {Trigger(State.LeftTrigger)}, {Trigger(State.RightTrigger)}.");

    private static string Axis(short value) => Percent((double)value / short.MaxValue);

    private static string Trigger(byte value) => Percent((double)value / byte.MaxValue);

    // A stick or trigger that does not reach its end never reads 100%.
    private static string Percent(double value)
    {
        var limit = Math.Abs(value) < 1 ? 99 : 100;
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp((int)Math.Round(value * 100), -limit, limit)}%");
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// One control preset with its little picture: a row of the page of the presets, or a card of the menu in a game.
/// </summary>
public sealed partial class PresetRowViewModel : RowViewModel
{
    internal PresetRowViewModel(ControlPreset preset, ICommand choose)
        : base(preset.Name)
    {
        Preset = preset;
        Choose = choose;
    }

    /// <summary>Gets the preset, which the picture of the row is drawn from.</summary>
    [ObservableProperty]
    public partial ControlPreset Preset { get; private set; }

    /// <summary>Gets where the preset comes from, and for the user's own what it holds or who uses it.</summary>
    [ObservableProperty]
    public partial string Detail { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets what was just done with it in a game, which its card says in the place of <see cref="Detail"/>, or an empty
    /// text.
    /// </summary>
    [ObservableProperty]
    public partial string Said { get; internal set; } = string.Empty;

    /// <summary>Gets whether it is the default of its kind, or in a game the one in use.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; internal set; }

    /// <summary>Gets what makes it the default of its kind, or in a game the one in use.</summary>
    public ICommand Choose { get; }

    /// <summary>Gets the sections of the menu. The list is a new one only when an entry changed.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<IReadOnlyList<ShelfMenuItem>> Menu { get; internal set; } = [];

    // A preset that reads as before keeps its object, so that its picture is not drawn anew.
    internal void Show(ControlPreset preset)
    {
        if (ControlPresetCode.Write(preset) != ControlPresetCode.Write(Preset))
        {
            Preset = preset;
            Rename(preset.Name);
        }
    }
}

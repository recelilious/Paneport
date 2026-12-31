// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The card of the control presets on the page of a title and on that of the defaults: the picture and the name of the
/// preset in use. A tap opens the page of the presets.
/// </summary>
public sealed partial class PresetCardViewModel : RowViewModel
{
    internal PresetCardViewModel(ICommand open)
        : base(ControlPresetTexts.Presets) => Open = open;

    /// <summary>Gets the preset in use, which the picture is drawn from, or null while it is not known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Value))]
    [NotifyPropertyChangedFor(nameof(Kind))]
    public partial ControlPreset? Preset { get; private set; }

    /// <summary>Gets the name of the preset in use, or an empty text.</summary>
    public string Value => Preset?.Name ?? string.Empty;

    /// <summary>Gets which kind of controls the preset has, or an empty text.</summary>
    public string Kind => Preset is { } preset ? ControlPresetTexts.OfTheKind(preset.Kind) : string.Empty;

    /// <summary>Gets what opens the page of the presets.</summary>
    public ICommand Open { get; }

    // A preset that reads as before keeps its object, so that its picture is not drawn anew.
    internal void Show(ControlPreset? preset)
    {
        if (preset is null || Preset is null || ControlPresetCode.Write(preset) != ControlPresetCode.Write(Preset))
        {
            Preset = preset;
        }
    }
}

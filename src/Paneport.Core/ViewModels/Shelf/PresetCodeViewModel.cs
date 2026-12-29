// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The sheet that shows a control preset as a text.</summary>
public sealed partial class PresetCodeViewModel : ObservableObject
{
    private readonly ITextClipboard? _clipboard;

    internal PresetCodeViewModel(ControlPreset preset, ITextClipboard? clipboard, Action close)
    {
        _clipboard = clipboard;
        Preset = preset;
        Text = ControlPresetCode.Write(preset);
        About = ControlPresetTexts.AboutTheCode(Text.Length);
        Close = new RelayCommand(close);
        Copy = new(ControlPresetTexts.CopyCode, new RelayCommand(CopyText, () => _clipboard is not null));
    }

    /// <summary>Gets the preset's name.</summary>
    public string Title => Preset.Name;

    /// <summary>Gets the preset.</summary>
    public ControlPreset Preset { get; }

    /// <summary>Gets the preset as a text.</summary>
    public string Text { get; }

    /// <summary>Gets how long the text is and what it holds.</summary>
    public string About { get; }

    /// <summary>Gets the button that puts the text in the clipboard, which says so afterwards.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem Copy { get; private set; }

    /// <summary>Gets what closes the sheet.</summary>
    public ICommand Close { get; }

    private void CopyText()
    {
        _clipboard!.Copy(Text);
        Copy = Copy with { Text = ControlPresetTexts.Copied };
    }
}

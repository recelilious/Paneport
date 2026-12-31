// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// What takes a control preset from a text that the player pasted: a sheet, or in a game a page of the menu.
/// </summary>
public sealed partial class PresetImportViewModel : ObservableObject
{
    // Around a name, so that one that is read from right to left does not turn the rest of its line around.
    private const char FirstStrongIsolate = (char)0x2068;
    private const char PopDirectionalIsolate = (char)0x2069;

    private readonly ShelfMenuItem _use;
    private readonly ShelfMenuItem _keep;
    private readonly Func<ControlPreset, bool>? _canUse;
    private string _text = string.Empty;
    private bool _isTaken;

    // canUse says whether a preset can be used where it is taken in, and not only be kept. Without it each one can.
    internal PresetImportViewModel(
        string useText, Action<ControlPreset, bool> take, Action close, Func<ControlPreset, bool>? canUse = null)
    {
        _canUse = canUse;

        // Both show only while there is a preset.
        _use = new(useText, new RelayCommand(() => takeIt(choose: true)));
        _keep = new(ControlPresetTexts.OnlyKeep, new RelayCommand(() => takeIt(choose: false)));
        Close = new RelayCommand(close);

        void takeIt(bool choose)
        {
            // The sheet is on the screen for a moment longer, where a second tap adds nothing more.
            if (Preset is { } preset && !_isTaken)
            {
                _isTaken = true;
                take(preset, choose);
            }
        }
    }

    /// <summary>
    /// Gets or sets what the player pasted, at most as long as <see cref="ControlPresetCode"/> reads. A longer text
    /// is refused whole.
    /// </summary>
    public string Text
    {
        get => _text;
        set
        {
            var text = value ?? string.Empty;
            var isTooLong = text.Length > ControlPresetCode.MaxTextLength;
            _text = isTooLong ? text[..ControlPresetCode.MaxTextLength] : text;
            var result = isTooLong ? new ControlPresetCodeResult(null, ControlPresetCodeProblem.TooLong)
                : string.IsNullOrWhiteSpace(_text) ? default
                : ControlPresetCode.Read(_text);
            OnPropertyChanged();
            Show(result);
        }
    }

    /// <summary>Gets the preset that the text holds, or null.</summary>
    [ObservableProperty]
    public partial ControlPreset? Preset { get; private set; }

    /// <summary>Gets the preset's name, or an empty text.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets the preset's kind, how much it holds and how it moves the mouse, or an empty text.</summary>
    [ObservableProperty]
    public partial string About { get; private set; } = string.Empty;

    /// <summary>Gets a line for each macro: its name, how often it runs and what it presses, with the pauses.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Macros { get; private set; } = [];

    /// <summary>Gets why the text is refused, or an empty text.</summary>
    [ObservableProperty]
    public partial string Problem { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the button that adds the preset and makes it the default of its kind, or in a game the one in use, or null.
    /// </summary>
    [ObservableProperty]
    public partial ShelfMenuItem? Use { get; private set; }

    /// <summary>Gets the button that only adds the preset, or null.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem? Keep { get; private set; }

    /// <summary>Gets what closes the sheet.</summary>
    public ICommand Close { get; }

    // Asks again whether the preset can be used here, which may have changed since it was pasted.
    internal void CheckUse() => Use = Preset is not { } preset || _canUse?.Invoke(preset) == false ? null : _use;

    // For a page without a field for the text, which has to say something about an empty one too.
    internal void Paste(string text)
    {
        Text = text;
        if (Preset is null && Problem.Length == 0)
        {
            Problem = ControlPresetTexts.Refused(ControlPresetCodeProblem.NoPreset);
        }
    }

    private static string AboutOf(ControlPreset preset) => string.Join(
        " · ",
        ControlPresetTexts.OfTheKind(preset.Kind),
        ControlPresetTexts.ControlsOf(preset.Controls.Count),
        ControlPresetTexts.MacrosOf(preset.Macros.Count),
        preset.Mouse.Movement switch
        {
            MouseMovement.Direct => ControlPresetTexts.Direct,
            MouseMovement.Trackpad => preset.Mouse.Clicks == MouseClicks.Halves
                ? ControlPresetTexts.Halves
                : ControlPresetTexts.Trackpad,
            MouseMovement.Look => ControlPresetTexts.TurnsTheView,
            _ => ControlPresetTexts.NoMouse,
        });

    private static string LineOf(ControlMacro macro, ControlPreset preset) =>
        $"{FirstStrongIsolate}{macro.Name}{PopDirectionalIsolate} ({ControlPresetTexts.OfThePlay(macro.Play)}): "
        + string.Join(" → ", macro.Steps.Select(step => ControlLook.Say(step, preset)));

    private void Show(ControlPresetCodeResult result)
    {
        var preset = result.Preset;
        Preset = preset;
        Name = preset?.Name ?? string.Empty;
        About = preset is null ? string.Empty : AboutOf(preset);
        Macros = preset is null ? [] : [.. preset.Macros.Select(macro => LineOf(macro, preset))];
        Problem = result.Problem == ControlPresetCodeProblem.None
            ? string.Empty
            : ControlPresetTexts.Refused(result.Problem);
        CheckUse();
        Keep = preset is null ? null : _keep;
    }
}

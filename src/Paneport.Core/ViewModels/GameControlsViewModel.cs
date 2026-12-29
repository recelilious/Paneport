// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The on-screen controls of a running game: the control preset that is drawn, the panel that adjusts it, and
/// whether a touch on the picture is the mouse.
/// </summary>
/// <remarks><see cref="GameOverlayViewModel"/> makes it and tells it of everything that changes.</remarks>
public sealed partial class GameControlsViewModel : ObservableObject
{
    private readonly GameOverlayViewModel _overlay;
    private readonly IGameInput _input;
    private readonly GameKeyboard? _keyboard;
    private readonly TitlePlaySettings? _kept;
    private readonly RelayCommand _reset;
    private GameSessionConfig? _config;

    // The preset in use once all that was to be kept is kept, so that the next change goes into the same file.
    private Task<UsedControlPreset>? _used;

    // The preset as the panel found it.
    private ControlPreset? _begun;

    // The title's way of the touches, which counts while nothing turns the mouse off.
    private TouchMouseMode _way;
    private bool _isExplained;

    internal GameControlsViewModel(
        GameOverlayViewModel overlay, IGameInput input, GameKeyboard? keyboard, TitlePlaySettings? kept)
    {
        _overlay = overlay;
        _input = input;
        _keyboard = keyboard;
        _kept = kept;
        _reset = new(
            () => Preset = Preset with { Size = 100, Strength = 100 },
            () => Size!.Number != 100 || Opacity!.Number != 100);
        Size = new(
            TitleTexts.Size,
            ControlPresetRules.MinSize,
            ControlPresetRules.MaxSize,
            Percent,
            size => Preset = Preset with { Size = size });
        Opacity = new(
            OverlayTexts.Opacity,
            ControlPresetRules.MinStrength,
            ControlPresetRules.MaxStrength,
            Percent,
            strength => Preset = Preset with { Strength = strength });
        Reset = new(OverlayTexts.Reset, _reset);
        Done = new(FileTexts.Done, new RelayCommand(EndAdjusting));
        Preset = TitleControlPresets.Default.Gamepad.Preset;
    }

    /// <summary>Gets the preset as it is drawn now, also while it is being changed.</summary>
    [ObservableProperty]
    public partial ControlPreset Preset { get; private set; }

    /// <summary>Gets whether the controls are on the screen.</summary>
    [ObservableProperty]
    public partial bool AreShown { get; private set; }

    /// <summary>Gets whether the panel that adjusts the controls is open.</summary>
    [ObservableProperty]
    public partial bool IsAdjusting { get; private set; }

    /// <summary>Gets the size of all controls, in percent.</summary>
    public StepperRowViewModel Size { get; }

    /// <summary>Gets how strongly the controls are drawn, in percent.</summary>
    public StepperRowViewModel Opacity { get; }

    /// <summary>Gets the panel's button that sets both back to 100.</summary>
    public ShelfMenuItem Reset { get; }

    /// <summary>Gets the panel's button that closes it and keeps the change.</summary>
    public ShelfMenuItem Done { get; }

    // The switch "Disable the touch mouse" exists only where the preset sends the gamepad alone and the controls
    // are not turned off.
    internal bool HasTouchMouseSwitch =>
        _config is not null && Preset.SendsGamepadAlone && _input.ShowsOnScreenGamepad;

    internal bool IsTouchMouseDisabled { get; private set; }

    internal TouchMouseMode Way => _config is null ? _input.TouchMode : _way;

    /// <summary>Does what a control of the preset asks of the app when it is tapped.</summary>
    /// <param name="control">What it asks for.</param>
    public void Ask(AppControl control)
    {
        if (!_overlay.IsRunning || _overlay.IsMenuOpen || IsAdjusting)
        {
            return;
        }

        switch (control)
        {
            case AppControl.Keyboard:
                _overlay.ToggleKeyboard();
                break;
            case AppControl.Menu:
                _overlay.OpenMenuCommand.Execute(null);
                break;
            case AppControl.ChangePreset:
                // A later stage brings the choice of another preset.
                break;
        }
    }

    // What a launch starts with.
    internal void Take(GameSessionConfig config)
    {
        EndAdjusting();
        var used = config.Presets.Of(config.Presets.Kind);
        _config = config;
        _used = Task.FromResult(used);
        _way = config.TouchMode;
        _isExplained = config.IsTouchMouseExplained;
        IsTouchMouseDisabled = !used.TouchMouse;
        Preset = used.Preset;
    }

    internal void Show(bool shown) => AreShown = shown;

    internal void BeginAdjusting()
    {
        _begun = Preset;
        Size.CanChange = true;
        Opacity.CanChange = true;
        IsAdjusting = true;
    }

    // Closes the panel, however that came, and keeps what was changed.
    internal void EndAdjusting()
    {
        if (!IsAdjusting)
        {
            return;
        }

        Size.CanChange = false;
        Opacity.CanChange = false;
        IsAdjusting = false;
        _overlay.UpdateBlocked();
        if (Preset != _begun && _kept is { } kept && _config is { } config && _used is { } used)
        {
            _used = KeepAsync(kept, config, used, Preset);
        }
    }

    internal void DisableTouchMouse(bool disabled)
    {
        IsTouchMouseDisabled = disabled;
        ApplyTouchMode();
    }

    internal void ChooseWay(TouchMouseMode way)
    {
        _way = way;
        if (_config is null)
        {
            _input.TouchMode = way;
        }

        ApplyTouchMode();
    }

    internal void ApplyTouchMode()
    {
        if (_config is null)
        {
            return;
        }

        _input.TouchMode = !HasTouchMouseSwitch ? _way
            : IsTouchMouseDisabled && _keyboard is not { IsOpen: true } ? TouchMouseMode.Off
            : _way == TouchMouseMode.Off ? TouchMouseMode.Direct
            : _way;
    }

    // The first time in a player's life that a touch does nothing because of the switch, it is said where that is.
    internal void NoteIgnoredTouch()
    {
        if (_isExplained || !_overlay.IsRunning || _input.IsBlocked || !HasTouchMouseSwitch || !IsTouchMouseDisabled)
        {
            return;
        }

        _isExplained = true;
        _overlay.Say(OverlayTexts.TouchMouseIsOff);
        _ = _kept?.NoteTouchMouseExplainedAsync();
    }

    partial void OnPresetChanged(ControlPreset value)
    {
        Size.Number = value.Size;
        Opacity.Number = value.Strength;
        _reset.NotifyCanExecuteChanged();
    }

    private static string Percent(int number) => string.Create(CultureInfo.InvariantCulture, $"{number}%");

    // Does not fail, because a change that could not be kept is an answer. It holds until the game ends then.
    private async Task<UsedControlPreset> KeepAsync(
        TitlePlaySettings kept, GameSessionConfig config, Task<UsedControlPreset> before, ControlPreset changed)
    {
        var used = await before;
        if (await kept.KeepPresetAsync(config.Id, used, changed) is { } now)
        {
            return now;
        }

        _overlay.Say(OverlayTexts.NotKept);
        return used;
    }
}

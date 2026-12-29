// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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
    private readonly RelayCommand _continue;
    private GameSessionConfig? _config;

    // The preset in use once all that was to be kept is kept, so that the next change goes into the same file.
    private Task<UsedControlPreset>? _used;

    // The preset as it is kept, or is about to be: what differs from it when the panel closes is kept.
    private ControlPreset? _begun;

    // The title's way of the touches, which counts while nothing turns the mouse off.
    private TouchMouseMode _way;
    private bool _isExplained;
    private bool _areInUse;

    internal GameControlsViewModel(
        GameOverlayViewModel overlay, IGameInput input, GameKeyboard? keyboard, TitlePlaySettings? kept)
    {
        _overlay = overlay;
        _input = input;
        _keyboard = keyboard;
        _kept = kept;
        _continue = new(ContinueAdjusting, () => IsTrying);
        Continue = new(ControlPresetTexts.Continue, _continue);
        Preset = TitleControlPresets.Default.Gamepad.Preset;
        Editor = new(this, Preset);
    }

    /// <summary>Gets the preset as it is drawn now, also while it is being changed.</summary>
    [ObservableProperty]
    public partial ControlPreset Preset { get; private set; }

    /// <summary>Gets whether the controls are on the screen.</summary>
    [ObservableProperty]
    public partial bool AreShown { get; private set; }

    /// <summary>
    /// Gets where the game's picture stands now: where the preset has it, or over the whole screen while nobody plays
    /// with the preset's controls, as with a controller.
    /// </summary>
    [ObservableProperty]
    public partial PresetPicture Picture { get; private set; } = new();

    /// <summary>Gets whether the panel that adjusts the controls is open.</summary>
    [ObservableProperty]
    public partial bool IsAdjusting { get; private set; }

    /// <summary>Gets what the panel shows.</summary>
    public ControlsEditorViewModel Editor { get; }

    /// <summary>Gets whether the panel is closed for a while, so that the change can be tried.</summary>
    [ObservableProperty]
    public partial bool IsTrying { get; private set; }

    /// <summary>Gets the button that opens the panel again after a try.</summary>
    public ShelfMenuItem Continue { get; }

    // The switch "Disable the touch mouse" exists only where the preset sends the gamepad alone and the controls
    // are not turned off.
    internal bool HasTouchMouseSwitch =>
        _config is not null && Preset.SendsGamepadAlone && _input.ShowsOnScreenGamepad;

    internal bool IsTouchMouseDisabled { get; private set; }

    internal TouchMouseMode Way => _config is null ? _input.TouchMode : _way;

    // Where the picture stood as the running game started, which its monitor was made for.
    internal PresetPicture? LaunchPicture => _config?.Graphics.Picture;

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
        EndTrying();
        var used = config.Presets.Of(config.Presets.Kind);
        _config = config;
        _used = Task.FromResult(used);
        _way = config.TouchMode;
        _isExplained = config.IsTouchMouseExplained;
        IsTouchMouseDisabled = !used.TouchMouse;
        Preset = used.Preset;
        Editor.Controls.Take(Preset);
    }

    // The controls can be in use and yet not shown: the phone's keyboard needs their place for a while.
    internal void Show(bool shown, bool areInUse)
    {
        AreShown = shown;
        _areInUse = areInUse;
        PlaceThePicture();
        if (!shown)
        {
            EndTrying();
        }
    }

    internal void BeginAdjusting()
    {
        EndTrying();
        Editor.Controls.Take(Preset);
        _begun = Preset;
        IsAdjusting = true;
        Editor.Open(anew: true);
    }

    // Closes the panel, however that came, and keeps what was changed.
    internal void EndAdjusting()
    {
        if (!IsAdjusting)
        {
            return;
        }

        Editor.Controls.LetGo();
        Editor.Close();
        IsAdjusting = false;
        _overlay.UpdateBlocked();
        if (_begun is { } begun && !ControlsEditor.Same(begun, Preset))
        {
            // The preset may now send other things, which says whether the switch of the touch mouse counts.
            ApplyTouchMode();
            if (_kept is { } kept && _config is { } config && _used is { } used)
            {
                _used = KeepAsync(kept, config, used, Preset);
            }
        }

        _begun = Preset;
    }

    // Closes the panel so that the game has the input, and leaves the steps for later.
    internal void Try()
    {
        if (IsAdjusting)
        {
            EndAdjusting();
            IsTrying = true;
        }
    }

    internal void EndTrying() => IsTrying = false;

    // The preset is what the editor holds while the panel is open.
    internal void Follow()
    {
        if (IsAdjusting)
        {
            Preset = Editor.Controls.Preset;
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

    partial void OnIsTryingChanged(bool value) => _continue.NotifyCanExecuteChanged();

    partial void OnPresetChanged(ControlPreset value) => PlaceThePicture();

    private void PlaceThePicture() => Picture = _areInUse ? Preset.Picture : new();

    private void ContinueAdjusting()
    {
        IsTrying = false;
        IsAdjusting = true;
        _overlay.UpdateBlocked();
        Follow();
        Editor.Open(anew: false);
    }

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

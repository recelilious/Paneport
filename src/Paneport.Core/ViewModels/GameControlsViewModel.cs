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

    private bool _isExplained;
    private bool _areInUse;

    // The try that a change waits for before it can be asked about: true once the try ends by itself, and false when
    // the player goes on adjusting.
    private TaskCompletionSource<bool>? _trial;

    // The player went on adjusting after a try, or left the app with the panel open, so what the panel closes with is
    // kept in any case.
    private bool _isContinued;
    private bool _isChanging;

    // The title's preset of the kind gamepad, which real controllers work by while the game is on.
    private ControlPreset? _gamepad;
    private bool _isGameOn;

    // Whether the switch "Disable the touch mouse" is on, for each kind. While the game runs this says so and not the
    // stored setting, which may be older.
    private readonly bool[] _isTouchMouseDisabled = new bool[2];

    internal GameControlsViewModel(
        GameOverlayViewModel overlay, IGameInput input, GameKeyboard? keyboard, TitlePlaySettings? kept,
        TimeProvider time)
    {
        _overlay = overlay;
        _input = input;
        _keyboard = keyboard;
        _kept = kept;
        _continue = new(ContinueAdjusting, () => IsTrying);
        Continue = new(ControlPresetTexts.Continue, _continue);
        Preset = TitleControlPresets.Default.Gamepad.Preset;
        Editor = new(this, Preset, time);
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

    // Whether a real controller is connected, which works by the title's gamepad preset, whatever the kind on the
    // screen.
    internal bool IsControllerUsed => _gamepad is not null && _overlay.IsRunning && !_input.HasOnScreenGamepad;

    // The preset of the input that is used.
    internal ControlPreset Played => IsControllerUsed ? _gamepad! : Preset;

    // The switch "Disable the touch mouse" exists only where the preset in use sends the gamepad alone and the
    // controls are not turned off.
    internal bool HasTouchMouseSwitch =>
        _config is not null && Played.SendsGamepadAlone && _input.ShowsOnScreenGamepad;

    internal bool IsTouchMouseDisabled => _isTouchMouseDisabled[(int)Played.Kind];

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
                _ = ChangeKindAsync();
                break;
        }
    }

    /// <summary>
    /// Keeps what the open panel has changed so far. Whoever shows the game calls it when the app is no longer active,
    /// because iOS may end the app without another word. A change of a shared preset that needs the question waits for
    /// the panel's close, since nobody could answer now.
    /// </summary>
    public void KeepChange()
    {
        if (IsAdjusting && _begun is { } begun && (_isContinued || !ControlsEditor.Same(begun, Preset))
            && _kept is { } kept && _config is { } config && _used is { } used)
        {
            // Also a change that the player takes back afterwards has to be written then.
            _isContinued = true;
            _used = KeepAsync(kept, config, used, Preset, trial: null, isLeaving: true);
        }
    }

    // What a launch starts with.
    internal void Take(GameSessionConfig config)
    {
        EndAdjusting();
        EndTrying();
        var used = config.Presets.Of(config.Presets.Kind);
        _isContinued = false;
        _config = config;
        _used = Task.FromResult(used);
        _isExplained = config.IsTouchMouseExplained;
        foreach (var kind in Enum.GetValues<ControlPresetKind>())
        {
            _isTouchMouseDisabled[(int)kind] = !config.Presets.Of(kind).TouchMouse;
        }

        _gamepad = config.Presets.Gamepad.Preset;
        Preset = used.Preset;
        GiveControllers();
        Editor.Controls.TakeGame(config.Graphics.TitleShape, config.Graphics.Picture);
        Editor.Controls.Take(Preset);
    }

    // The controls can be in use and yet not shown: the app's keyboard needs their place for a while.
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
    internal void EndAdjusting() => EndAdjusting(forATry: false);

    private void EndAdjusting(bool forATry)
    {
        if (!IsAdjusting)
        {
            return;
        }

        Editor.Controls.LetGo();
        Editor.Close();
        IsAdjusting = false;
        _overlay.UpdateBlocked();
        if (_begun is { } begun && (_isContinued || !ControlsEditor.Same(begun, Preset)))
        {
            _isContinued = false;
            if (_kept is { } kept && _config is { } config && _used is { } used)
            {
                _trial = forATry ? new TaskCompletionSource<bool>() : null;
                _used = KeepAsync(kept, config, used, Preset, _trial?.Task);
            }
        }

        _begun = Preset;
    }

    // Closes the panel so that the game has the input, and leaves the steps for later.
    internal void Try()
    {
        if (IsAdjusting)
        {
            EndAdjusting(forATry: true);
            IsTrying = true;
        }
    }

    internal void EndTrying()
    {
        IsTrying = false;
        _trial?.TrySetResult(true);
        _trial = null;
    }

    // The preset is what the editor holds while the panel is open.
    internal void Follow()
    {
        if (IsAdjusting)
        {
            Preset = Editor.Controls.Preset;
        }
    }

    // The switch "Disable the touch mouse", which is kept for the title. What gives back whether it was kept does
    // not fail, and a program that is no title has nothing to keep it in.
    internal Task<bool> DisableTouchMouse(bool disabled)
    {
        var kind = Played.Kind;
        _isTouchMouseDisabled[(int)kind] = disabled;
        ApplyTouchMode();
        return _kept is { } kept && _config is { } config
            ? kept.KeepTouchMouseAsync(config.Id, kind, !disabled)
            : Task.FromResult(true);
    }

    internal async Task SayIfNotKept(Task<bool> kept)
    {
        if (!await kept)
        {
            _overlay.Say(OverlayTexts.NotKept);
        }
    }

    // The input gets what the preset says about a finger on the picture, also while the preset is being changed. A
    // game that fails at its start says so in a message box of Windows, which the player has to be able to tap
    // away, so until the game has shown a picture a finger is the mouse whatever the switch says.
    internal void ApplyTouchMode()
    {
        if (_config is not null)
        {
            _input.TouchMouse = Played.TouchMouseFor(
                HasTouchMouseSwitch,
                IsTouchMouseDisabled,
                isAlwaysMouse: _keyboard is { IsOpen: true } || !_input.ShowsOnScreenGamepad
                    || _overlay.IsAwaitingPicture);
        }
    }

    // The first time in a player's life that a touch does nothing because of the switch, it is said where that is.
    // While a finger is the mouse all the same, the one time is not used up.
    internal void NoteIgnoredTouch()
    {
        if (_isExplained || !_overlay.IsRunning || _input.IsBlocked || !HasTouchMouseSwitch || !IsTouchMouseDisabled
            || _input.TouchMouse.Movement != MouseMovement.Off)
        {
            return;
        }

        _isExplained = true;
        _overlay.Say(OverlayTexts.TouchMouseIsOff);
        _ = _kept?.NoteTouchMouseExplainedAsync();
    }

    partial void OnIsTryingChanged(bool value) => _continue.NotifyCanExecuteChanged();

    partial void OnPresetChanged(ControlPreset value)
    {
        if (value.Kind == ControlPresetKind.Gamepad)
        {
            _gamepad = value;
            GiveControllers();
        }

        PlaceThePicture();
        ApplyTouchMode();
    }

    private void PlaceThePicture() => Picture = _areInUse ? Preset.Picture : new();

    // Real controllers work by the title's gamepad preset from the start of the game to its end.
    internal void Play(bool isGameOn)
    {
        _isGameOn = isGameOn;
        GiveControllers();
    }

    // A preset that only reads differently, as after it was stored, is not given again, which would let go.
    private void GiveControllers()
    {
        var next = _isGameOn ? _gamepad : null;
        if (next is null || _input.ControllerPreset is not { } now || !ControlsEditor.Same(now, next))
        {
            _input.ControllerPreset = next;
        }
    }

    private void ContinueAdjusting()
    {
        // A change that waits for the end of the try is left to the panel's next close.
        _isContinued = _trial is not null;
        _trial?.TrySetResult(false);
        _trial = null;
        IsTrying = false;
        IsAdjusting = true;
        _overlay.UpdateBlocked();
        Follow();
        Editor.Open(anew: false);
    }

    // Changes to another preset while the game runs, as if the title had started with it, and keeps the choice. What
    // gives back whether it was kept does not fail.
    internal Task<bool> ChangeTo(UsedControlPreset next)
    {
        if (_config is not { } config || _used is not { } before)
        {
            return Task.FromResult(true);
        }

        EndTrying();
        _isContinued = false;
        _begun = next.Preset;
        Editor.Controls.Take(next.Preset);
        Preset = next.Preset;
        ApplyTouchMode();
        var written = KeepChoiceAsync(config, before, next, use: true);
        _used = ThenAsync(written, Task.FromResult(next));
        return written;
    }

    // What the row of the menu chooses. While a controller is used, a preset of the other kind than the one on the
    // screen is for the controller alone, and the screen has its own again once the controller has gone.
    internal Task<bool> Choose(UsedControlPreset next)
    {
        if (!IsControllerUsed || next.Preset.Kind == Preset.Kind || _config is not { } config || _used is not { } before)
        {
            return ChangeTo(next);
        }

        _gamepad = next.Preset;
        GiveControllers();
        ApplyTouchMode();
        var written = KeepChoiceAsync(config, before, next, use: false);
        _used = ThenAsync(written, before);
        return written;
    }

    // The preset in use, once all that was to be kept is kept.
    internal Task<UsedControlPreset>? Used => _used;

    private static async Task<UsedControlPreset> ThenAsync(Task<bool> written, Task<UsedControlPreset> used)
    {
        await written;
        return await used;
    }

    private async Task<bool> KeepChoiceAsync(
        GameSessionConfig config, Task<UsedControlPreset> before, UsedControlPreset next, bool use)
    {
        // After what was changed in the preset before, which would else name its copy last.
        await before;
        return _kept?.Library is not { } library
            || await (use ? library.ChooseAndUseAsync(config.Id, next.Name) : library.ChooseAsync(config.Id, next.Name));
    }

    // A control that asks for another preset changes to the title's default of the other kind.
    private async Task ChangeKindAsync()
    {
        if (_isChanging || _config is not { } config || _used is not { } used)
        {
            return;
        }

        // It would change what the screen has once the controller has gone, and nothing that the player notices now.
        if (IsControllerUsed)
        {
            _overlay.Say(OverlayTexts.ControllerKeepsItsKind);
            return;
        }

        _isChanging = true;
        try
        {
            // A change that waits for the end of the try would hold this up until then.
            EndTrying();
            var kind = Preset.Kind == ControlPresetKind.Gamepad
                ? ControlPresetKind.KeyboardMouse
                : ControlPresetKind.Gamepad;
            await used;
            var next = config.Presets.Of(kind);
            if (_kept?.Library is { } library
                && await library.ListAsync(config.Id, CancellationToken.None) is { } list)
            {
                var group = list.Of(kind);
                next = new(group.InForce.Name, group.InForce.Preset, group.TouchMouse);
            }

            if (ReferenceEquals(config, _config) && _overlay.IsRunning && !IsAdjusting && !await ChangeTo(next))
            {
                _overlay.Say(OverlayTexts.NotKept);
            }
        }
        finally
        {
            _isChanging = false;
        }
    }

    // Does not fail, because a change that could not be kept is an answer. It holds until the game ends then.
    private async Task<UsedControlPreset> KeepAsync(
        TitlePlaySettings kept,
        GameSessionConfig config,
        Task<UsedControlPreset> before,
        ControlPreset changed,
        Task<bool>? trial,
        bool isLeaving = false)
    {
        var used = await before;

        // As it is stored already, as after a change that was taken back.
        if (ControlsEditor.Same(used.Preset with { Name = changed.Name }, changed))
        {
            return used;
        }

        UsedControlPreset? now;
        if (kept.Library is { } library && await library.OthersUsingAsync(config.Id, used.Name) is { } others)
        {
            // A preset that all titles share: where another place uses it too, the player says whom it is for.
            var forAll = others is { Titles: 0, Defaults: false };
            if (!forAll)
            {
                if (isLeaving || (trial is not null && !await trial))
                {
                    return used;
                }

                forAll = _overlay.CanAsk && ReferenceEquals(config, _config)
                    && await _overlay.Menu.AskForAllAsync(used.Preset.Name, others.Titles, others.Defaults);
            }

            now = forAll
                ? await kept.KeepSharedAsync(config.Id, used, changed)
                : await kept.KeepPresetAsync(config.Id, used, changed);
        }
        else
        {
            now = await kept.KeepPresetAsync(config.Id, used, changed);
        }

        if (now is not null)
        {
            return now;
        }

        _overlay.Say(OverlayTexts.NotKept);
        return used;
    }
}

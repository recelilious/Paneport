// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The menu over a running game (<c>docs/design/native-pages.md</c> section 26): back to the game, its end, and the
/// few settings that a player wants at hand.
/// </summary>
/// <remarks>
/// The on-screen controls, the touch mouse and the touches are kept as the title's own settings (C-0008 section 5).
/// The numbers and the old on-screen controls show until the game ends.
/// </remarks>
public sealed partial class GameMenuViewModel : ObservableObject, IQuestionSource
{
    private static readonly TouchMouseMode[] s_touchModes =
        [.. TouchModeOption.Supported.Select(option => option.Mode)];

    // Beside the switch "Disable the touch mouse" there is no third way.
    private static readonly TouchMouseMode[] s_mouseModes = [TouchMouseMode.Direct, TouchMouseMode.Trackpad];

    private readonly GameOverlayViewModel _overlay;
    private readonly GameSessionController _controller;
    private readonly SessionMonitor _monitor;
    private readonly IGameInput _input;
    private readonly GameKeyboard? _keyboard;
    private readonly TitlePlaySettings? _kept;
    private readonly SettingRowViewModel _preset = new(ControlPresetTexts.Preset);
    private readonly SwitchRowViewModel _controls;
    private readonly SwitchRowViewModel _noMouse;
    private readonly ChoiceRowViewModel _touch;
    private readonly ChoiceRowViewModel _mouseWay;
    private readonly SwitchRowViewModel _numbers;
    private readonly ButtonRowViewModel _measurement;
    private readonly SwitchRowViewModel _old;

    // The question about a changed shared preset, while it stands: true for the change in all titles.
    private TaskCompletionSource<bool>? _forAll;

    // The name of the preset in use as the latest list has it, which a copy that was kept can differ in.
    private string? _presetName;
    private int _presetsRound;

    // The player has said yes to the end once, so the game is asked to close and the next tap ends it.
    private bool _isAsked;

    internal GameMenuViewModel(
        GameOverlayViewModel overlay,
        GameSessionController controller,
        SessionMonitor monitor,
        IGameInput input,
        GameKeyboard? keyboard,
        TitlePlaySettings? kept)
    {
        _overlay = overlay;
        _controller = controller;
        _monitor = monitor;
        _input = input;
        _keyboard = keyboard;
        _kept = kept;
        Resume = new(OverlayTexts.Resume, new RelayCommand(overlay.CloseMenu));
        End = new(OverlayTexts.End, new RelayCommand(AskToEnd), IsDestructive: true);
        Adjust = new(OverlayTexts.AdjustControls, new RelayCommand(overlay.Adjust))
        {
            ButtonText = OverlayTexts.AdjustControls,
        };
        Keys = keyboard is null ? null : new(OverlayTexts.Keyboard, new RelayCommand(overlay.ToggleKeyboard));
        _controls = new(SettingsTexts.ControlsHeading, ShowControls);
        _noMouse = new(OverlayTexts.DisableTouchMouse, DisableTouchMouse);
        _touch = new(
            SettingsTexts.TouchHeading,
            [.. s_touchModes.Select(mode => TouchModeOption.Find(mode).Name)],
            index => ChooseTouch(s_touchModes[index]));
        _mouseWay = new(
            SettingsTexts.TouchHeading,
            [.. s_mouseModes.Select(mode => TouchModeOption.Find(mode).Name)],
            index => ChooseTouch(s_mouseModes[index]));
        _numbers = new(OverlayTexts.PerformanceNumbers, overlay.ShowHud);
        _measurement = new(OverlayTexts.Measurement, new RelayCommand(ToggleMeasurement));
        _old = new(OverlayTexts.OldControls, old => overlay.IsOldGamepadUsed = old);
        Refresh();
    }

    /// <summary>Gets the button that goes back to the game.</summary>
    public ShelfMenuItem Resume { get; }

    /// <summary>Gets the button that ends the game, after a question.</summary>
    public ShelfMenuItem End { get; }

    /// <summary>Gets the button that opens the panel of the on-screen controls, which closes the menu.</summary>
    public ButtonRowViewModel Adjust { get; }

    /// <summary>Gets whether the on-screen controls are visible and are not the old ones.</summary>
    [ObservableProperty]
    public partial bool CanAdjust { get; private set; }

    /// <summary>Gets the button of the phone's keyboard, or null where there is none.</summary>
    public ButtonRowViewModel? Keys { get; }

    /// <summary>
    /// Gets the rows below the buttons: the preset, the on-screen controls, the switch of the touch mouse where it
    /// counts, the touches, the numbers and, in the developer mode, the measurement and the old on-screen controls.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<RowViewModel> Rows { get; private set; } = [];

    /// <summary>Gets what the player should know about the latest change, or an empty text.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    // Shows what the game's parts say now.
    internal void Refresh()
    {
        var hasControls = _input.HasOnScreenGamepad;
        if (Keys is not null)
        {
            Keys.ButtonText = _keyboard is { IsOpen: true } ? OverlayTexts.CloseKeyboard : OverlayTexts.OpenKeyboard;
        }

        var controls = _overlay.Controls;
        CanAdjust = _input.IsOnScreenGamepadVisible && !_overlay.IsOldGamepadUsed;
        _preset.Value = _presetName ?? controls.Preset.Name;
        _preset.CanChange = _preset.Menu.Count > 0;
        _controls.IsOn = _input.ShowsOnScreenGamepad;
        _controls.CanChange = hasControls;
        _controls.Detail = hasControls ? string.Empty : OverlayTexts.ControllerConnected;
        var hasSwitch = controls.HasTouchMouseSwitch;
        _noMouse.IsOn = controls.IsTouchMouseDisabled;
        _touch.Chosen = Math.Max(0, Array.IndexOf(s_touchModes, controls.Way));
        _mouseWay.Chosen = Math.Max(0, Array.IndexOf(s_mouseModes, controls.Way));
        _old.IsOn = _overlay.IsOldGamepadUsed;
        _numbers.IsOn = _overlay.IsHudShown;
        _measurement.ButtonText = _monitor.IsMeasuring ? OverlayTexts.StopMeasurement : OverlayTexts.StartMeasurement;
        _measurement.Detail = _monitor.IsMeasuring
            ? OverlayTexts.MeasuredOf(Clock(_monitor.MeasurementElapsed), Clock(SessionMonitor.MeasurementSpan))
            : string.Empty;

        var developer = _controller.Config is { IsDeveloperModeOn: true };
        RowViewModel?[] rows =
        [
            _kept?.Library is not null && _controller.Config is not null && CanAdjust ? _preset : null,
            _controls,
            hasSwitch ? _noMouse : null,
            !hasSwitch ? _touch : controls.IsTouchMouseDisabled ? null : _mouseWay,
            _numbers,
            developer ? _measurement : null,
            developer && controls.Preset.SendsGamepad ? _old : null,
        ];
        var shown = rows.OfType<RowViewModel>().ToList();
        if (!shown.SequenceEqual(Rows))
        {
            Rows = shown;
        }
    }

    // Another launch has other presets.
    internal void ForgetPresets()
    {
        _presetsRound++;
        _presetName = null;
        _preset.Menu = [];
    }

    // The menu is closed, however that came.
    internal void Leave()
    {
        DropPresetQuestion();
        Question = null;
        Note = string.Empty;
    }

    internal bool IsAskingForAll => _forAll is not null;

    // Asks whom a change of a shared preset is for. It shows over the game, whether or not the menu is open.
    internal Task<bool> AskForAllAsync(string name, int titles, bool defaults)
    {
        DropPresetQuestion();
        var answer = _forAll = new TaskCompletionSource<bool>();
        ICommand give(bool all) => new RelayCommand(() =>
        {
            if (ReferenceEquals(_forAll, answer))
            {
                _forAll = null;
                Question = null;
                _overlay.UpdateBlocked();
                answer.TrySetResult(all);
            }
        });
        Question = new(
            ControlPresetTexts.ChangeForAllQuestion,
            ControlPresetTexts.ChangeForAllExplained(name, titles, defaults),
            ControlPresetTexts.ChangeForAll,
            give(true),
            ControlPresetTexts.ChangeOnlyHere,
            give(false),
            IsDestructive: false);
        _overlay.UpdateBlocked();
        return answer.Task;
    }

    // Takes the question away without an answer, which counts as the change for this title alone.
    internal void DropPresetQuestion()
    {
        if (_forAll is { } answer)
        {
            _forAll = null;
            Question = null;
            _overlay.UpdateBlocked();
            answer.TrySetResult(false);
        }
    }

    // Reads the presets for the menu of their row, once all that is being kept is kept.
    internal async Task ReadPresetsAsync()
    {
        var round = ++_presetsRound;
        if (_kept?.Library is not { } library
            || _controller.Config is not { } config
            || _overlay.Controls.Used is not { } pending)
        {
            return;
        }

        var used = await pending;
        if (await library.ListAsync(config.Id, CancellationToken.None) is not { } list || round != _presetsRound)
        {
            return;
        }

        _presetName = list.Find(used.Name)?.Preset.Name;
        List<IReadOnlyList<ShelfMenuItem>> menu =
        [
            .. new[] { list.Gamepad, list.KeyboardMouse }.Select(group => (IReadOnlyList<ShelfMenuItem>)
            [
                .. group.Presets.Select(preset => new ShelfMenuItem(
                    preset.Preset.Name,
                    new RelayCommand(() => ChoosePreset(new(preset.Name, preset.Preset, group.TouchMouse))),
                    preset.Name == used.Name,
                    ControlPresetTexts.OfTheKind(group.Kind))),
            ]),
        ];

        // Always the new list: its commands hold the presets as they are now.
        _preset.Menu = menu;
        Refresh();
    }

    private void ChoosePreset(UsedControlPreset next)
    {
        var written = _overlay.Controls.ChangeTo(next);
        _presetName = null;
        Refresh();
        _ = ShowKeptAsync(written);
        _ = ReadPresetsAsync();
    }

    internal static string Clock(TimeSpan time) => time.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private void AskToEnd()
    {
        if (_isAsked)
        {
            _overlay.Quit();
            return;
        }

        // The phone takes the keyboard from the game for an alert, and may give it back afterwards.
        _keyboard?.Close();
        Question = new(
            OverlayTexts.EndQuestion,
            OverlayTexts.EndExplained,
            OverlayTexts.End,
            new RelayCommand(EndTheGame),
            CommonTexts.Cancel,
            new RelayCommand(() => Question = null),
            IsDestructive: true);
    }

    private void EndTheGame()
    {
        _isAsked = true;
        _overlay.Quit();
    }

    private void ShowControls(bool shown)
    {
        if (_input.HasOnScreenGamepad)
        {
            _input.ShowsOnScreenGamepad = shown;
            Keep((kept, id) => kept.KeepControlsAsync(id, shown));
        }
    }

    private void DisableTouchMouse(bool disabled)
    {
        var kind = _overlay.Controls.Preset.Kind;
        _overlay.Controls.DisableTouchMouse(disabled);
        Refresh();
        Keep((kept, id) => kept.KeepTouchMouseAsync(id, kind, !disabled));
    }

    private void ChooseTouch(TouchMouseMode mode)
    {
        _overlay.Controls.ChooseWay(mode);
        Refresh();
        Keep((kept, id) => kept.KeepTouchAsync(id, mode));
    }

    // A program that is no title has nothing to keep it in.
    private void Keep(Func<TitlePlaySettings, TitleId, Task<bool>> keep)
    {
        if (_kept is not null && _controller.Config is { } config)
        {
            _ = ShowKeptAsync(keep(_kept, config.Id));
        }
    }

    // Does not fail, because a change that could not be kept is an answer.
    private async Task ShowKeptAsync(Task<bool> kept) => Note = await kept ? string.Empty : OverlayTexts.NotKept;

    private void ToggleMeasurement()
    {
        if (_monitor.IsMeasuring)
        {
            _monitor.StopMeasurement();
            Refresh();
        }
        else
        {
            _monitor.StartMeasurement();
            _overlay.CloseMenu();
        }
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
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
/// The on-screen controls and the switch of the touch mouse are kept as the title's own settings (C-0008 section 5).
/// The numbers and the old on-screen controls show until the game ends. The presets have a page of their own, which
/// shows each with its picture. A tap on one counts at once and leaves the page open, so that they can be compared.
/// </remarks>
public sealed partial class GameMenuViewModel : ObservableObject, IQuestionSource
{
    private readonly GameOverlayViewModel _overlay;
    private readonly GameSessionController _controller;
    private readonly SessionMonitor _monitor;
    private readonly IGameInput _input;
    private readonly GameKeyboard? _keyboard;
    private readonly TitlePlaySettings? _kept;
    private readonly ButtonRowViewModel _preset;
    private readonly SwitchRowViewModel _controls;
    private readonly SwitchRowViewModel _noMouse;
    private readonly SwitchRowViewModel _numbers;
    private readonly ButtonRowViewModel _measurement;
    private readonly SwitchRowViewModel _old;

    // The question about a changed shared preset, while it stands: true for the change in all titles.
    private TaskCompletionSource<bool>? _forAll;

    // The cards by the names of their presets. Each stays for as long as its preset does.
    private readonly Dictionary<string, PresetRowViewModel> _cards = new(StringComparer.Ordinal);

    // What a tap on a card changes to, as the latest list has it. Empty while the list is read for a controller.
    private Dictionary<string, UsedControlPreset> _listed = new(StringComparer.Ordinal);

    // The name of the preset in use as the latest list has it, which a copy that was kept can differ in.
    private string? _presetName;
    private int _presetsRound;

    // Whether the row of the preset is for a real controller, which works by the title's default of its kind.
    private bool _isForController;

    // The player has said yes to the end once, so the game is asked to close and the next tap ends it.
    private bool _isAsked;

    internal GameMenuViewModel(
        GameOverlayViewModel overlay,
        GameSessionController controller,
        SessionMonitor monitor,
        IGameInput input,
        GameKeyboard? keyboard,
        TitlePlaySettings? kept,
        ITextClipboard? clipboard)
    {
        _overlay = overlay;
        _controller = controller;
        _monitor = monitor;
        _input = input;
        _keyboard = keyboard;
        _kept = kept;
        _clipboard = clipboard;
        Resume = new(OverlayTexts.Resume, new RelayCommand(overlay.CloseMenu));
        End = new(OverlayTexts.End, new RelayCommand(AskToEnd), IsDestructive: true);
        Adjust = new(OverlayTexts.AdjustControls, new RelayCommand(overlay.Adjust))
        {
            ButtonText = OverlayTexts.AdjustControls,
        };
        AdjustThis = new(ControlPresetTexts.AdjustThis, Adjust.Command);
        Back = new(CommonTexts.Back, new RelayCommand(() =>
            Page = Page == GameMenuPage.Pasted ? GameMenuPage.Presets : GameMenuPage.Main));
        _preset = new(ControlPresetTexts.Preset, new RelayCommand(OpenPresets)) { OpensPage = true };
        Keys = keyboard is null ? null : new(OverlayTexts.Keyboard, new RelayCommand(overlay.ToggleKeyboard));
        _controls = new(SettingsTexts.ControlsHeading, ShowControls);
        _noMouse = new(OverlayTexts.DisableTouchMouse, DisableTouchMouse);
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

    /// <summary>Gets the button of the app's keyboard, or null where there is none.</summary>
    public ButtonRowViewModel? Keys { get; }

    /// <summary>
    /// Gets the rows below the buttons: the preset, the on-screen controls, the switch of the touch mouse where it
    /// counts, the numbers and, in the developer mode, the measurement and the old on-screen controls.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<RowViewModel> Rows { get; private set; } = [];

    /// <summary>Gets the page that shows. The menu always opens with the main one.</summary>
    [ObservableProperty]
    public partial GameMenuPage Page { get; private set; }

    /// <summary>Gets the title of the page of the presets.</summary>
    public string PresetsTitle { get; } = ControlPresetTexts.Presets;

    /// <summary>
    /// Gets the presets that can be chosen, by their kinds. Each row is a <see cref="PresetRowViewModel"/>. A real
    /// controller works by those of the gamepad alone, which the text below them says.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<RowGroup> PresetGroups { get; private set; } = [];

    /// <summary>
    /// Gets the button that goes back: from the page of the presets to the main one, and from that of a pasted preset
    /// to the presets.
    /// </summary>
    public ShelfMenuItem Back { get; }

    /// <summary>Gets the button of the page of the presets that does what <see cref="Adjust"/> does.</summary>
    public ShelfMenuItem AdjustThis { get; }

    /// <summary>Gets what the player should know about the latest change, or an empty text.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    // The menu opens.
    internal void Enter()
    {
        Page = GameMenuPage.Main;
        Added = null;
        ForgetWhatWasCopied();
        Refresh();
    }

    // Shows what the game's parts say now.
    internal void Refresh()
    {
        if (_overlay.Controls.IsControllerUsed != _isForController)
        {
            // The cards that show do nothing until they are read for the controller, or for the screen again.
            _isForController = !_isForController;
            Pasted?.CheckUse();
            _presetsRound++;
            _presetName = null;
            _listed = new(StringComparer.Ordinal);
            if (_overlay.IsMenuOpen)
            {
                _ = ReadPresetsAsync();
            }
        }

        var hasControls = _input.HasOnScreenGamepad;
        if (Keys is not null)
        {
            Keys.ButtonText = _keyboard is { IsOpen: true } ? OverlayTexts.CloseKeyboard : OverlayTexts.OpenKeyboard;
        }

        var controls = _overlay.Controls;
        CanAdjust = _input.IsOnScreenGamepadVisible && !_overlay.IsOldGamepadUsed;
        _preset.ButtonText = _presetName ?? controls.Played.Name;
        _preset.IsEnabled = _listed.Count > 0;
        _controls.IsOn = _input.ShowsOnScreenGamepad;
        _controls.CanChange = hasControls;
        _controls.Detail = hasControls ? string.Empty : OverlayTexts.ControllerConnected;
        var hasSwitch = controls.HasTouchMouseSwitch;
        _noMouse.IsOn = controls.IsTouchMouseDisabled;
        _old.IsOn = _overlay.IsOldGamepadUsed;
        _numbers.IsOn = _overlay.IsHudShown;
        _measurement.ButtonText = _monitor.IsMeasuring ? OverlayTexts.StopMeasurement : OverlayTexts.StartMeasurement;
        _measurement.Detail = _monitor.IsMeasuring
            ? OverlayTexts.MeasuredOf(Clock(_monitor.MeasurementElapsed), Clock(SessionMonitor.MeasurementSpan))
            : string.Empty;

        var developer = _controller.Config is { IsDeveloperModeOn: true };
        var hasPreset = _kept?.Library is not null && _controller.Config is not null;
        RowViewModel?[] rows =
        [
            hasPreset && (CanAdjust || controls.IsControllerUsed) ? _preset : null,
            _controls,
            hasSwitch ? _noMouse : null,
            _numbers,
            developer ? _measurement : null,
            developer && controls.Preset.SendsGamepad ? _old : null,
        ];
        var shown = rows.OfType<RowViewModel>().ToList();
        if (!shown.SequenceEqual(Rows))
        {
            Rows = shown;
        }

        // As after a controller that goes while the on-screen controls are hidden.
        if (!shown.Contains(_preset))
        {
            Page = GameMenuPage.Main;
        }
    }

    // Another launch has other presets.
    internal void ForgetPresets()
    {
        _presetsRound++;
        _presetName = null;
        _listed = new(StringComparer.Ordinal);
        _cards.Clear();
        Added = null;
        PresetGroups = [];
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

    // Reads the presets for their page, once all that is being kept is kept.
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

        ControlPresetGroup[] groups = _isForController ? [list.Gamepad] : [list.Gamepad, list.KeyboardMouse];
        var chosen = _isForController ? list.Gamepad.InForce.Name : used.Name;
        _presetName = list.Find(chosen)?.Preset.Name;
        _listed = groups
            .SelectMany(group => group.Presets
                .Select(preset => new UsedControlPreset(preset.Name, preset.Preset, group.TouchMouse)))
            .ToDictionary(preset => preset.Name, StringComparer.Ordinal);
        foreach (var gone in _cards.Keys.Where(name => !_listed.ContainsKey(name)).ToList())
        {
            _cards.Remove(gone);
        }

        var note = _isForController ? ControlPresetTexts.ControllerExplained : string.Empty;
        List<RowGroup> shown =
        [
            .. groups.Select(group => new RowGroup(
                group.Kind == ControlPresetKind.Gamepad ? "gamepad" : "keys",
                ControlPresetTexts.OfTheKind(group.Kind),
                [.. group.Presets.Select(preset => CardOf(preset, preset.Name == chosen))],
                note)),
        ];
        if (shown.Count != PresetGroups.Count || !shown.Zip(PresetGroups).All(pair => pair.First.Shows(pair.Second)))
        {
            PresetGroups = shown;
        }

        Refresh();
    }

    // A preset that stays keeps its card, so that its picture is not drawn again and VoiceOver stays where it is.
    private PresetRowViewModel CardOf(ListedControlPreset listed, bool isChosen)
    {
        var name = listed.Name;
        if (!_cards.TryGetValue(name, out var card))
        {
            _cards[name] = card = new(listed.Preset, new RelayCommand(() => ChoosePreset(name)))
            {
                Menu = MenuOf(name),
            };
        }

        card.Show(listed.Preset);
        card.IsChosen = isChosen;
        card.Detail = listed.Origin switch
        {
            ControlPresetOrigin.Shipped => ControlPresetTexts.BuiltIn,
            ControlPresetOrigin.Title => ControlPresetTexts.OnlyForThisTitle,
            _ => ControlPresetTexts.Shared,
        };
        return card;
    }

    private void OpenPresets()
    {
        if (_listed.Count > 0)
        {
            Page = GameMenuPage.Presets;
        }
    }

    // The preset is looked up as the card is tapped, because it may have changed since the card was made.
    private void ChoosePreset(string name)
    {
        if (!_listed.TryGetValue(name, out var next) || _cards[name].IsChosen)
        {
            return;
        }

        foreach (var card in _cards.Values)
        {
            card.IsChosen = ReferenceEquals(card, _cards[name]);
        }

        var written = _overlay.Controls.Choose(next);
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

        // The keyboard would lie over the question.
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
        _ = ShowKeptAsync(_overlay.Controls.DisableTouchMouse(disabled));
        Refresh();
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

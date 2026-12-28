// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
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
/// The on-screen controls and the touches are kept as the title's own settings (C-0008 section 5). The numbers show
/// until the game ends.
/// </remarks>
public sealed partial class GameMenuViewModel : ObservableObject, IQuestionSource
{
    private static readonly TouchMouseMode[] s_touchModes =
        [.. TouchModeOption.Supported.Select(option => option.Mode)];

    private readonly GameOverlayViewModel _overlay;
    private readonly GameSessionController _controller;
    private readonly SessionMonitor _monitor;
    private readonly IGameInput _input;
    private readonly GameKeyboard? _keyboard;
    private readonly TitlePlaySettings? _kept;
    private readonly ButtonRowViewModel _keys;
    private readonly SwitchRowViewModel _controls;
    private readonly ChoiceRowViewModel _touch;
    private readonly SwitchRowViewModel _numbers;
    private readonly ButtonRowViewModel _measurement;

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
        _keys = new(OverlayTexts.Keyboard, new RelayCommand(ToggleKeyboard));
        _controls = new(SettingsTexts.ControlsHeading, ShowControls);
        _touch = new(
            SettingsTexts.TouchHeading, [.. TouchModeOption.Supported.Select(option => option.Name)], ChooseTouch);
        _numbers = new(OverlayTexts.PerformanceNumbers, overlay.ShowHud);
        _measurement = new(OverlayTexts.Measurement, new RelayCommand(ToggleMeasurement));
        Refresh();
    }

    /// <summary>Gets the button that goes back to the game.</summary>
    public ShelfMenuItem Resume { get; }

    /// <summary>Gets the button that ends the game, after a question.</summary>
    public ShelfMenuItem End { get; }

    /// <summary>
    /// Gets the rows below the two buttons: the phone's keyboard, where there is one, the on-screen controls, the
    /// touches, the numbers and, in the developer mode, the measurement.
    /// </summary>
    /// <remarks>The keyboard comes first, because an open one covers the lower half of the screen.</remarks>
    [ObservableProperty]
    public partial IReadOnlyList<RowViewModel> Rows { get; private set; } = [];

    /// <summary>Gets what the player should know about the latest change, or an empty text.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    // The latest change that is kept for the title, which does not fail; tests await it.
    internal Task Kept { get; private set; } = Task.CompletedTask;

    // Shows what the game's parts say now.
    internal void Refresh()
    {
        var hasControls = _input.HasOnScreenGamepad;
        _keys.ButtonText = _keyboard is { IsOpen: true } ? OverlayTexts.CloseKeyboard : OverlayTexts.OpenKeyboard;
        _controls.IsOn = _input.ShowsOnScreenGamepad;
        _controls.CanChange = hasControls;
        _controls.Detail = hasControls ? string.Empty : OverlayTexts.ControllerConnected;
        _touch.Chosen = Math.Max(0, Array.IndexOf(s_touchModes, _input.TouchMode));
        _numbers.IsOn = _overlay.IsHudShown;
        _measurement.ButtonText = _monitor.IsMeasuring ? OverlayTexts.StopMeasurement : OverlayTexts.StartMeasurement;
        _measurement.Detail = _monitor.IsMeasuring
            ? OverlayTexts.MeasuredOf(Clock(_monitor.MeasurementElapsed), Clock(SessionMonitor.MeasurementSpan))
            : string.Empty;

        RowViewModel?[] rows =
        [
            _keyboard is null ? null : _keys,
            _controls,
            _touch,
            _numbers,
            _controller.Config is { IsDeveloperModeOn: true } ? _measurement : null,
        ];
        var shown = rows.OfType<RowViewModel>().ToList();
        if (!shown.SequenceEqual(Rows))
        {
            Rows = shown;
        }
    }

    // The menu is closed, however that came.
    internal void Leave()
    {
        Question = null;
        Note = string.Empty;
    }

    internal static string Clock(TimeSpan time) => time.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private void AskToEnd()
    {
        if (_isAsked)
        {
            _overlay.Quit();
        // The phone takes the keyboard from the game for an alert, and may give it back afterwards.
        _keyboard?.Close();
            return;
        }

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

    // The menu closes first in both cases: the keyboard opens only while the game has the input, and a player who
    // hides it wants to play on.
    private void ToggleKeyboard()
    {
        _overlay.CloseMenu();
        if (_keyboard is { IsOpen: true })
        {
            _keyboard.Close();
        }
        else
        {
            _keyboard?.Open();
        }
    }

    private void ShowControls(bool shown)
    {
        if (_input.HasOnScreenGamepad)
        {
            _input.ShowsOnScreenGamepad = shown;
            Keep((kept, id) => kept.KeepControlsAsync(id, shown));
        }
    }

    private void ChooseTouch(int index)
    {
        var mode = s_touchModes[index];
        _input.TouchMode = mode;
        Refresh();
        Keep((kept, id) => kept.KeepTouchAsync(id, mode));
    }

    // A program that is no title has nothing to keep it in.
    private void Keep(Func<TitlePlaySettings, TitleId, Task<bool>> keep)
    {
        if (_kept is not null && _controller.Config is { } config)
        {
            Kept = ShowKeptAsync(keep(_kept, config.Id));
        }
    }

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

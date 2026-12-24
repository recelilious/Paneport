// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Display;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The overlay over a running game: the button of the in-game menu, the menu and the performance HUD
/// (docs/design/session-flow.md sections 5 and 6). While the menu is open, the input is held back
/// from the game; the game itself keeps running.
/// </summary>
public sealed partial class GameOverlayViewModel : ObservableObject, IDisposable
{
    // How many readings of the monitor the notice of a limit by heat stays: about ten seconds.
    private const int HeatNoticeReadings = 20;

    // The same for the notice that no picture has come yet.
    private const int PictureNoticeReadings = 20;

    private readonly GameSessionController _controller;
    private readonly SessionMonitor _monitor;
    private readonly IGameInput _input;
    private readonly GameKeyboard? _keyboard;
    private int _heatLimit;
    private int _heatNoticeLeft;
    private bool _wasCritical;
    private int _criticalNoticeLeft;
    private bool _pictureMissing;
    private int _pictureNoticeLeft;

    /// <summary>Creates the overlay of one session screen.</summary>
    /// <param name="controller">The launch flow.</param>
    /// <param name="monitor">The session's readings.</param>
    /// <param name="input">The input that goes to the game.</param>
    /// <param name="keyboard">The phone's keyboard, or null where there is none.</param>
    public GameOverlayViewModel(
        GameSessionController controller, SessionMonitor monitor, IGameInput input, GameKeyboard? keyboard = null)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(input);
        _controller = controller;
        _monitor = monitor;
        _input = input;
        _keyboard = keyboard;
        _controller.PropertyChanged += OnControllerChanged;
        _monitor.Updated += OnMonitorUpdated;
        _input.MenuRequested += OnMenuRequested;
        _input.OnScreenGamepadChanged += OnGamepadChanged;
        if (_keyboard is not null)
        {
            _keyboard.Changed += OnKeyboardChanged;
        }

        ShowPhase();
        ShowGamepad();
        ShowReadings();
    }

    /// <summary>
    /// Gets the layout of the on-screen gamepad: the one that the title's entry names in
    /// <c>touchLayout</c>, or the standard layout (docs/design/input.md section 10).
    /// </summary>
    [ObservableProperty]
    public partial PadLayout Layout { get; private set; } = PadLayout.Standard;

    /// <summary>Gets whether the menu is open.</summary>
    [ObservableProperty]
    public partial bool IsMenuOpen { get; private set; }

    /// <summary>Gets whether the performance HUD is shown.</summary>
    [ObservableProperty]
    public partial bool IsHudShown { get; private set; }

    /// <summary>Gets whether the game runs, so that the menu can be opened.</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; private set; }

    /// <summary>
    /// Gets what happens while the game does not run, or while Steam prepares it on the Dock path, or an
    /// empty text.
    /// </summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>Gets the lines of the performance HUD.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTopPanelShown))]
    public partial string HudText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets what the player should know about the device while they play, or an empty text: that the
    /// memory is nearly full, for as long as it is, or that the heat limits the frame rate, for some
    /// seconds after a limit began (docs/design/memory.md section 7), or that no picture has come from the
    /// game yet, for some seconds after <see cref="SessionMonitor.PictureWait"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTopPanelShown))]
    public partial string NoticeText { get; private set; } = string.Empty;

    /// <summary>Gets why the phone's keyboard refused the last text, or an empty text.</summary>
    public string KeyboardNoticeText => _keyboard?.Notice ?? string.Empty;

    /// <summary>Gets whether the panel at the top has a notice or the HUD to show.</summary>
    public bool IsTopPanelShown => HudText.Length > 0 || NoticeText.Length > 0 || KeyboardNoticeText.Length > 0;

    /// <summary>Gets the label of the measurement's button.</summary>
    [ObservableProperty]
    public partial string MeasurementButtonText { get; private set; } = string.Empty;

    /// <summary>Gets the label of the HUD's button.</summary>
    public string HudButtonText => IsHudShown ? "Hide the performance HUD" : "Show the performance HUD";

    /// <summary>
    /// Gets whether the on-screen gamepad is drawn: the input says it is visible, the game runs, and the
    /// phone's keyboard, which would cover its lower half, is closed.
    /// </summary>
    [ObservableProperty]
    public partial bool IsGamepadShown { get; private set; }

    /// <summary>Gets whether there is an on-screen gamepad to show.</summary>
    public bool HasGamepad => _input.HasOnScreenGamepad;

    /// <summary>Gets the label of the gamepad's button.</summary>
    public string GamepadButtonText =>
        _input.ShowsOnScreenGamepad ? "Hide the on-screen gamepad" : "Show the on-screen gamepad";

    /// <summary>Gets whether there is a phone's keyboard to type with.</summary>
    public bool HasKeyboard => _keyboard is not null;

    /// <summary>Gets the label of the keyboard's button.</summary>
    public string KeyboardButtonText => _keyboard is { IsOpen: true } ? "Hide the keyboard" : "Show the keyboard";

    /// <inheritdoc/>
    public void Dispose()
    {
        _controller.PropertyChanged -= OnControllerChanged;
        _monitor.Updated -= OnMonitorUpdated;
        _input.MenuRequested -= OnMenuRequested;
        _input.OnScreenGamepadChanged -= OnGamepadChanged;
        if (_keyboard is not null)
        {
            _keyboard.Changed -= OnKeyboardChanged;
            _keyboard.Close();
        }

        Close();
    }

    /// <summary>Passes the state that the touches on the on-screen gamepad make to the input.</summary>
    /// <param name="state">The state.</param>
    public void UpdateGamepad(PadState state) => _input.UpdateOnScreen(state);

    [RelayCommand]
    private void OpenMenu()
    {
        if (!IsRunning)
        {
            return;
        }

        _input.IsBlocked = true;
        IsMenuOpen = true;
        ShowReadings();
    }

    [RelayCommand]
    private void Resume() => Close();

    [RelayCommand]
    private void Quit()
    {
        Close();
        _controller.Quit();
    }

    [RelayCommand]
    private void ToggleHud()
    {
        IsHudShown = !IsHudShown;
        OnPropertyChanged(nameof(HudButtonText));
        ShowReadings();
    }

    [RelayCommand]
    private void ToggleGamepad()
    {
        if (_input.HasOnScreenGamepad)
        {
            _input.ShowsOnScreenGamepad = !_input.ShowsOnScreenGamepad;
            ShowGamepad();
        }
    }

    // The menu closes first in both cases: the keyboard opens only while the game has the input, and a
    // player who hides it wants to play on.
    [RelayCommand]
    private void ToggleKeyboard()
    {
        Close();
        if (_keyboard is { IsOpen: true })
        {
            _keyboard.Close();
        }
        else
        {
            _keyboard?.Open();
        }
    }

    [RelayCommand]
    private void ToggleMeasurement()
    {
        if (_monitor.IsMeasuring)
        {
            _monitor.StopMeasurement();
        }
        else
        {
            _monitor.StartMeasurement();
            Close();
        }
    }

    private void Close()
    {
        IsMenuOpen = false;
        _input.IsBlocked = false;
    }

    private void OnMenuRequested(object? sender, EventArgs e) => OpenMenu();

    private void OnGamepadChanged(object? sender, EventArgs e) => ShowGamepad();

    private void OnKeyboardChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(KeyboardButtonText));
        OnPropertyChanged(nameof(KeyboardNoticeText));
        OnPropertyChanged(nameof(IsTopPanelShown));
        ShowGamepad();
    }

    private void ShowGamepad()
    {
        OnPropertyChanged(nameof(HasGamepad));
        OnPropertyChanged(nameof(GamepadButtonText));
        IsGamepadShown = IsRunning && _input.IsOnScreenGamepadVisible && _keyboard is not { IsOpen: true };
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(GameSessionController.Phase) or nameof(GameSessionController.Message))
        {
            ShowPhase();
        }
    }

    private void OnMonitorUpdated(object? sender, EventArgs e)
    {
        ShowNotice();
        ShowReadings();
    }

    private void ShowNotice()
    {
        var limit = _monitor.Limit.IsHeatCap ? _monitor.Limit.FramesPerSecond : 0;
        if (limit != _heatLimit)
        {
            // A limit that is relaxed needs no notice; one that begins or tightens does, when the phone is
            // hot. A preset's cap for a cool phone is not news.
            var lower = limit != 0 && (_heatLimit == 0 || limit < _heatLimit);
            // A cap that only meets the game's own rate slows nothing.
            _heatNoticeLeft = lower && _monitor.Limit.IsHot && !_monitor.Limit.IsOwnRate ? HeatNoticeReadings : 0;
            _heatLimit = limit;
        }

        // Once each time the phone becomes very hot, whether or not a cap applies. It goes before the notice
        // of a limit, and the two never show together.
        var critical = _monitor.IsRunning && _monitor.Memory is { Thermal: ThermalState.Critical };
        if (critical != _wasCritical)
        {
            _wasCritical = critical;
            _criticalNoticeLeft = critical ? HeatNoticeReadings : 0;
        }

        if (critical)
        {
            _heatNoticeLeft = 0;
        }

        if (_monitor.IsPictureMissing != _pictureMissing)
        {
            _pictureMissing = _monitor.IsPictureMissing;
            _pictureNoticeLeft = _pictureMissing ? PictureNoticeReadings : 0;
        }

        if (!_monitor.IsRunning)
        {
            NoticeText = string.Empty;
        }
        else if (_monitor.Memory is { Pressure: MemoryPressure.Critical })
        {
            NoticeText = "Memory is nearly full. Save your game now: iOS may close Paneport.";
        }
        else if (_criticalNoticeLeft > 0)
        {
            _criticalNoticeLeft--;
            NoticeText = "The phone is very hot. Take a break, or lower the game's resolution.";
        }
        else if (_heatNoticeLeft > 0)
        {
            _heatNoticeLeft--;
            NoticeText = string.Create(
                CultureInfo.InvariantCulture,
                $"The phone is hot. The game is limited to {limit} frames per second until it cools down.");
        }
        else if (_pictureNoticeLeft > 0)
        {
            _pictureNoticeLeft--;
            NoticeText = "Paneport has not seen a picture from the game yet. Some games take longer to start.";
        }
        else
        {
            NoticeText = string.Empty;
        }
    }

    // The controller sets its Config in StartAsync, just before the Starting phase, and until then it
    // holds the previous launch's value, or none. The game screen, and with it this view model, is made
    // after that, so the name that the first phase shows is the entry's touchLayout. A phase before
    // Starting, which nothing shows, may read an older one. A name that this build does not ship gives
    // the standard layout.
    private void ShowLayout() => Layout = PadLayout.Find(_controller.Config?.TouchLayout);

    private void ShowPhase()
    {
        ShowLayout();
        IsRunning = _controller.Phase == GameLaunchPhase.Running;
        if (!IsRunning)
        {
            _keyboard?.Close();
        }

        ShowGamepad();

        // A running game has no message, except on the Dock path until a process of the title runs.
        StatusText = _controller.Phase is GameLaunchPhase.Starting or GameLaunchPhase.Launching
            or GameLaunchPhase.Running or GameLaunchPhase.Stopping
            ? _controller.Message
            : string.Empty;
        if (!IsRunning && IsMenuOpen)
        {
            Close();
        }
    }

    // The texts change only when the monitor reads, which is at most twice a second.
    private void ShowReadings()
    {
        MeasurementButtonText = _monitor.IsMeasuring
            ? $"Stop the measurement ({Clock(_monitor.MeasurementElapsed)} of {Clock(SessionMonitor.MeasurementSpan)})"
            : "Start the 10-minute measurement";
        if (!IsHudShown)
        {
            HudText = string.Empty;
            return;
        }

        var lines = new List<string> { "Now: " + Rates(_monitor.Recent) };
        if (_monitor.Measurement is { } measured)
        {
            var length = _monitor.IsMeasuring ? "so far " : "over ";
            lines.Add($"Measured {length}{Clock(_monitor.MeasurementElapsed)}: {Rates(measured)}");
            if (_monitor.MeasurementInterruptions is > 0 and var trips)
            {
                lines.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Interrupted {(trips == 1 ? "once" : $"{trips} times")}: the time out of Paneport does not count"));
            }
        }

        if (_monitor.Limit is { FramesPerSecond: > 0 } limit)
        {
            var why = !limit.IsHeatCap ? string.Empty
                : limit.IsOwnRate ? ", the game's own rate"
                : limit.IsHot ? ", because the phone is hot"
                : ", by the heat preset";
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Limit: {limit.FramesPerSecond} fps{why}"));
        }

        if (_monitor.Memory is { } memory)
        {
            lines.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Memory: {Megabytes(memory.Budget.FootprintBytes)} of {Megabytes(memory.Budget.LimitBytes)} MB"));
            lines.Add($"Game Mode: {(memory.Budget.GameModeLevelReached ? "on" : "off")}; thermal: {memory.Thermal.ToString().ToLowerInvariant()}");
        }
        else
        {
            lines.Add("Memory: not read");
        }

        HudText = string.Join('\n', lines);
    }

    private static string Rates(GameFrameRates rates) => rates.Frames == 0
        ? "no frames reported"
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{rates.MedianFramesPerSecond:0.0} fps, 1% low {rates.LowOnePercentFramesPerSecond:0.0}");

    private static string Clock(TimeSpan time) => time.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private static ulong Megabytes(ulong bytes) => bytes / MemoryLimitCheck.BytesPerMegabyte;
}

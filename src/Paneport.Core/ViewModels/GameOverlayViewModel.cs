// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Diagnostics;
using Paneport.Core.Display;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>
/// What lies over a running game: the button of the in-game menu, the menu, the numbers, what happens and the
/// on-screen controls (docs/design/session-flow.md sections 5 and 6). While the menu or the panel that adjusts the
/// controls is open, the input is held back from the game; the game itself keeps running.
/// </summary>
public sealed partial class GameOverlayViewModel : ObservableObject, IDisposable
{
    // How many readings of the monitor the notice of a limit by heat stays: about ten seconds.
    private const int HeatNoticeReadings = 20;

    // The same for the notice that no picture has come yet.
    private const int PictureNoticeReadings = 20;

    // The same for what something else says (Say).
    private const int SaidReadings = 20;

    private const double MegabytesPerGigabyte = 1024;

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
    private string _said = string.Empty;
    private int _saidLeft;
    private bool _isOldGamepadUsed;
    private bool _isDisposed;
    private GameSessionConfig? _config;

    /// <summary>Creates the overlay of one session screen.</summary>
    /// <param name="controller">The launch flow.</param>
    /// <param name="monitor">The session's readings.</param>
    /// <param name="input">The input that goes to the game.</param>
    /// <param name="keyboard">The app's keyboard, or null where there is none.</param>
    /// <param name="kept">What keeps the menu's changes for the title, or null where nothing does.</param>
    /// <param name="time">The clock of a recorded macro, or null for the system's.</param>
    /// <param name="clipboard">Where the code of a copied preset goes, or null where there is no clipboard.</param>
    public GameOverlayViewModel(
        GameSessionController controller,
        SessionMonitor monitor,
        IGameInput input,
        GameKeyboard? keyboard = null,
        TitlePlaySettings? kept = null,
        TimeProvider? time = null,
        ITextClipboard? clipboard = null)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(input);
        _controller = controller;
        _monitor = monitor;
        _input = input;
        _keyboard = keyboard;
        Controls = new(this, input, keyboard, kept, time ?? TimeProvider.System);
        Menu = new(this, controller, monitor, input, keyboard, kept, clipboard);
        Keyboard = keyboard is null ? null : new(keyboard, kept);
        _controller.PropertyChanged += OnControllerChanged;
        _monitor.Updated += OnMonitorUpdated;
        _input.MenuRequested += OnMenuRequested;
        _input.OnScreenGamepadChanged += OnGamepadChanged;
        _input.TouchIgnored += OnTouchIgnored;
        _input.ControllerAsked += OnControllerAsked;
        if (_keyboard is not null)
        {
            _keyboard.Changed += OnKeyboardChanged;
        }

        ShowPhase();
        ShowControls();
        ShowReadings();
    }

    /// <summary>
    /// Gets the layout of the on-screen gamepad: the one that the title's entry names in
    /// <c>touchLayout</c>, or the standard layout (docs/design/input.md section 10).
    /// </summary>
    [ObservableProperty]
    public partial PadLayout Layout { get; private set; } = PadLayout.Standard;

    /// <summary>Gets the menu.</summary>
    public GameMenuViewModel Menu { get; }

    /// <summary>Gets the on-screen controls of the title's control preset.</summary>
    public GameControlsViewModel Controls { get; }

    /// <summary>Gets what the app's keyboard shows, or null where there is none.</summary>
    public KeyboardViewModel? Keyboard { get; }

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

    /// <summary>
    /// Gets the numbers: one line of the frame rate, the memory and the phone's heat, or with the developer mode
    /// all that is known.
    /// </summary>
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

    /// <summary>Gets why the keyboard refused the last text, or an empty text.</summary>
    public string KeyboardNoticeText => _keyboard?.Notice ?? string.Empty;

    /// <summary>Gets whether the panel at the top has a notice or the HUD to show.</summary>
    public bool IsTopPanelShown => HudText.Length > 0 || NoticeText.Length > 0 || KeyboardNoticeText.Length > 0;

    /// <summary>
    /// Gets whether the old on-screen gamepad is drawn: the developer's switch asks for it, the input says it is
    /// visible, the game runs, and the app's keyboard, which would cover its lower half, is closed.
    /// </summary>
    [ObservableProperty]
    public partial bool IsGamepadShown { get; private set; }

    // The developer's switch, for a comparison. It is not kept and is off at each launch.
    internal bool IsOldGamepadUsed
    {
        get => _isOldGamepadUsed;
        set
        {
            _isOldGamepadUsed = value;
            ShowControls();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _controller.PropertyChanged -= OnControllerChanged;
        _monitor.Updated -= OnMonitorUpdated;
        _input.MenuRequested -= OnMenuRequested;
        _input.OnScreenGamepadChanged -= OnGamepadChanged;
        _input.TouchIgnored -= OnTouchIgnored;
        _input.ControllerAsked -= OnControllerAsked;
        Controls.Play(isGameOn: false);
        if (_keyboard is not null)
        {
            _keyboard.Changed -= OnKeyboardChanged;
            _keyboard.Close();
            Keyboard!.Leave();
        }

        _isDisposed = true;
        Controls.EndAdjusting();
        Controls.EndTrying();
        CloseMenu();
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
        Menu.Enter();
        IsMenuOpen = true;
        Controls.EndAdjusting();
        Controls.EndTrying();
        _ = Menu.ReadPresetsAsync();
    }

    internal void CloseMenu()
    {
        IsMenuOpen = false;
        Menu.Leave();
        UpdateBlocked();
    }

    internal void UpdateBlocked() => _input.IsBlocked = IsMenuOpen || Controls.IsAdjusting || Menu.IsAskingForAll;

    internal bool IsAwaitingPicture => _monitor.IsAwaitingPicture;

    // Whether a question can stand over the game now. A game that goes, or whose controls are away, asks nothing.
    internal bool CanAsk => !_isDisposed && IsRunning && _input.IsOnScreenGamepadVisible;

    // The menu closes and the panel opens with the input held back all along.
    internal void Adjust()
    {
        if (!IsRunning || !Menu.CanAdjust)
        {
            return;
        }

        _keyboard?.Close();
        Controls.BeginAdjusting();
        CloseMenu();
    }

    // The menu closes first in both cases: the keyboard opens only while the game has the input, and a player who
    // hides it wants to play on.
    internal void ToggleKeyboard()
    {
        CloseMenu();
        if (_keyboard is { IsOpen: true })
        {
            _keyboard.Close();
        }
        else
        {
            _keyboard?.Open();
        }
    }

    // Shows a text at once for some seconds. Only the notice of memory that is nearly full goes before it.
    internal void Say(string text)
    {
        if (!IsRunning)
        {
            return;
        }

        _said = text;
        _saidLeft = SaidReadings;
        if (_monitor.Memory is not { Pressure: MemoryPressure.Critical })
        {
            NoticeText = text;
        }
    }

    // The menu closes first, so that the keys that ask the game to close reach it.
    internal void Quit()
    {
        CloseMenu();
        _controller.Quit();
    }

    internal void ShowHud(bool shown)
    {
        IsHudShown = shown;
        Menu.Refresh();
        ShowReadings();
    }

    // A controller has nothing else to close it with.
    private void OnMenuRequested(object? sender, EventArgs e)
    {
        if (Menu.IsAskingForAll)
        {
            Menu.DropPresetQuestion();
        }
        else if (Controls.IsAdjusting)
        {
            Controls.EndAdjusting();
        }
        else if (IsMenuOpen)
        {
            CloseMenu();
        }
        else
        {
            OpenMenu();
        }
    }

    private void OnGamepadChanged(object? sender, EventArgs e) => ShowControls();

    private void OnTouchIgnored(object? sender, EventArgs e) => Controls.NoteIgnoredTouch();

    private void OnControllerAsked(object? sender, AppControlEventArgs e) => Controls.Ask(e.Control);

    private void OnKeyboardChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(KeyboardNoticeText));
        OnPropertyChanged(nameof(IsTopPanelShown));
        ShowControls();
    }

    // Whatever changes what is drawn or what a touch is comes here.
    private void ShowControls()
    {
        // A controller that connects takes the controls away, and the panel with them.
        if (!_input.IsOnScreenGamepadVisible)
        {
            Controls.EndAdjusting();
            Controls.EndTrying();
            Menu.DropPresetQuestion();
        }

        var shown = IsRunning && _input.IsOnScreenGamepadVisible && _keyboard is not { IsOpen: true };
        IsGamepadShown = shown && IsOldGamepadUsed;
        Controls.Show(shown && !IsOldGamepadUsed, _input.IsOnScreenGamepadVisible && !IsOldGamepadUsed);
        Keyboard?.Follow(IsRunning);
        Controls.ApplyTouchMode();
        Menu.Refresh();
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
        // The first picture changes what a finger on it is.
        Controls.ApplyTouchMode();
        ShowNotice();
        Menu.Refresh();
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
            NoticeText = OverlayTexts.MemoryNearlyFull;
        }
        else if (_saidLeft > 0)
        {
            _saidLeft--;
            NoticeText = _said;
        }
        else if (_criticalNoticeLeft > 0)
        {
            _criticalNoticeLeft--;
            NoticeText = OverlayTexts.PhoneVeryHot;
        }
        else if (_heatNoticeLeft > 0)
        {
            _heatNoticeLeft--;
            NoticeText = OverlayTexts.PhoneHot(limit);
        }
        else if (_pictureNoticeLeft > 0)
        {
            _pictureNoticeLeft--;
            NoticeText = _controller.UnsupportedGraphics is { } graphics
                ? OverlayTexts.NoPictureWith(graphics)
                : OverlayTexts.NoPictureYet;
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
    //
    // Whether the gamepad shows at first is the title's setting too. It counts once for a launch, so that a change
    // in the menu stays, and in both directions, because the input outlives a launch that failed.
    private void ShowLayout()
    {
        Layout = PadLayout.Find(_controller.Config?.TouchLayout);
        if (_controller.Config is { } config && !ReferenceEquals(config, _config))
        {
            _config = config;
            _saidLeft = 0;
            _isOldGamepadUsed = false;
            Menu.ForgetPresets();
            Keyboard?.Take(config);
            Controls.Take(config);
            _input.ShowsOnScreenGamepad = TitlePlaySettings.ShowsOnScreenControls(config.Controls);
        }
    }

    private void ShowPhase()
    {
        ShowLayout();
        var wasRunning = IsRunning;
        IsRunning = _controller.Phase == GameLaunchPhase.Running;
        if (IsRunning && !wasRunning && _config is { } running && _controller.IsBuiltIn(running.Id))
        {
            Say(GameCheckTexts.AtTheStart);
        }

        Controls.Play(_controller.Phase is GameLaunchPhase.Starting or GameLaunchPhase.Launching
            or GameLaunchPhase.Running or GameLaunchPhase.Stopping);
        if (!IsRunning)
        {
            Controls.EndAdjusting();
            Controls.EndTrying();
            Menu.DropPresetQuestion();
            _keyboard?.Close();
        }

        ShowControls();

        // A running game has no message, except on the Dock path until a process of the title runs.
        StatusText = _controller.Phase is GameLaunchPhase.Starting or GameLaunchPhase.Launching
            or GameLaunchPhase.Running or GameLaunchPhase.Stopping
            ? _controller.Message
            : string.Empty;
        if (!IsRunning && IsMenuOpen)
        {
            CloseMenu();
        }
    }

    // The texts change only when the monitor reads, which is at most twice a second.
    private void ShowReadings() => HudText = !IsHudShown ? string.Empty
        : _controller.Config is { IsDeveloperModeOn: true } ? Details()
        : Line();

    private string Line()
    {
        var recent = _monitor.Recent;
        var parts = new List<string>
        {
            recent.Frames == 0
                ? OverlayTexts.NoFrames
                : SettingsTexts.Rate((int)Math.Round(recent.MedianFramesPerSecond)),
        };
        if (_monitor.Memory is { } memory)
        {
            parts.Add(OverlayTexts.MemoryInUse(
                Megabytes(memory.Budget.FootprintBytes) / MegabytesPerGigabyte,
                Megabytes(memory.Budget.LimitBytes) / MegabytesPerGigabyte));
            parts.Add(OverlayTexts.Heat(memory.Thermal));
        }

        return string.Join(" · ", parts);
    }

    private string Details()
    {
        var lines = new List<string> { OverlayTexts.Now(Rates(_monitor.Recent)) };
        if (_monitor.Measurement is { } measured)
        {
            var time = GameMenuViewModel.Clock(_monitor.MeasurementElapsed);
            lines.Add(_monitor.IsMeasuring
                ? OverlayTexts.MeasuredSoFar(time, Rates(measured))
                : OverlayTexts.MeasuredOver(time, Rates(measured)));
            if (_monitor.MeasurementInterruptions is > 0 and var trips)
            {
                lines.Add(OverlayTexts.Interrupted(trips));
            }
        }

        if (_monitor.Limit is { FramesPerSecond: > 0 } limit)
        {
            var rate = limit.FramesPerSecond;
            lines.Add(!limit.IsHeatCap ? OverlayTexts.Limit(rate)
                : limit.IsOwnRate ? OverlayTexts.LimitOwnRate(rate)
                : limit.IsHot ? OverlayTexts.LimitHot(rate)
                : OverlayTexts.LimitPreset(rate));
        }

        if (_monitor.Memory is { } memory)
        {
            lines.Add(OverlayTexts.Memory(Megabytes(memory.Budget.FootprintBytes), Megabytes(memory.Budget.LimitBytes)));
            lines.Add(OverlayTexts.GameModeAndHeat(memory.Budget.GameModeLevelReached, memory.Thermal));
        }
        else
        {
            lines.Add(OverlayTexts.MemoryNotRead);
        }

        return string.Join('\n', lines);
    }

    private static string Rates(GameFrameRates rates) => rates.Frames == 0
        ? OverlayTexts.NoFrames
        : OverlayTexts.Rates(rates.MedianFramesPerSecond, rates.LowOnePercentFramesPerSecond.GetValueOrDefault());

    private static ulong Megabytes(ulong bytes) => bytes / MemoryLimitCheck.BytesPerMegabyte;
}

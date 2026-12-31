// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Input;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Input check page (docs/design/input.md section 11): what Paneport receives from controllers, the
/// keyboard, the mouse and fingers, as it would give it to a game. It needs no Windows session and no JIT.
/// </summary>
/// <remarks>
/// The page reads only while it is shown, the app is in front and no game has the input. It keeps what is
/// held now and nothing else, forgets it when the reading ends, and never logs a key.
/// </remarks>
public sealed partial class InputCheckViewModel : PageViewModel
{
    private const double PositionMax = 65535;
    private const double CountsPerNotch = 120;

    private readonly IInputCheckSource _source;
    private readonly InputStartGate _gate;
    private readonly InputState _state = new();
    private readonly PageSink _sink;
    private IDisposable? _reading;
    private bool _isStarting;
    private bool _isPaused;

    /// <summary>Creates the page.</summary>
    /// <param name="source">What the page reads.</param>
    /// <param name="log">The log.</param>
    /// <param name="openGameCheck">Opens the page of the check program; null where the library does not have it.</param>
    public InputCheckViewModel(IInputCheckSource source, ILog log, ICommand? openGameCheck = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        GameCheckRow = openGameCheck is null ? null : new(GameCheckTexts.Name, RowKind.Page, openGameCheck);
        _sink = new PageSink(this);
        _gate = new InputStartGate(
            source.PrepareAsync,
            source.Post,
            source.RunLater,
            type => Log.Write(LogLevel.Warning, nameof(InputCheckViewModel), $"Handing the answer to the UI thread failed with {type}."));
    }

    /// <inheritdoc />
    public override string Header => InputCheckTexts.Header;

    /// <summary>Gets what the page is for.</summary>
    public static string Introduction => InputCheckTexts.Introduction;

    /// <summary>Gets what to do when no controller is connected.</summary>
    public static string ConnectText => InputCheckTexts.ConnectController;

    /// <summary>Gets how a controller opens the in-game menu (<see cref="MenuChord"/>).</summary>
    public static string MenuText => InputCheckTexts.OpenMenu;

    /// <summary>Gets the row that opens the page of the check program, or null where there is none.</summary>
    public PlainRowViewModel? GameCheckRow { get; }

    /// <summary>Gets the note under that row.</summary>
    public static string GameCheckNote => GameCheckTexts.FromTheInputCheck;

    /// <summary>Gets the connected controllers in the order of their player slots.</summary>
    public ObservableCollection<InputCheckPadViewModel> Pads { get; } = [];

    /// <summary>Gets why the page reads nothing now, or an empty text while it reads.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>Gets whether the page reads the input now.</summary>
    [ObservableProperty]
    public partial bool IsReading { get; private set; }

    /// <summary>
    /// Gets whether keys, and controller buttons that iOS turns into keys, belong to the page, so that
    /// none of them moves the focus or presses a button of the app: while it reads or is about to.
    /// </summary>
    public bool HoldsKeys => IsReading || _isStarting;

    /// <summary>Gets whether the page reads and finds no controller.</summary>
    [ObservableProperty]
    public partial bool LacksController { get; private set; }

    /// <summary>Gets the keys that are held now.</summary>
    [ObservableProperty]
    public partial string KeyboardText { get; private set; } = string.Empty;

    /// <summary>Gets the mouse's buttons, motion and wheel.</summary>
    [ObservableProperty]
    public partial string MouseText { get; private set; } = string.Empty;

    /// <summary>Gets the fingers on the page's touch area.</summary>
    [ObservableProperty]
    public partial string TouchText { get; private set; } = string.Empty;

    /// <summary>Takes a finger on the page's touch area.</summary>
    /// <param name="id">The number of the finger.</param>
    /// <param name="phase">The phase.</param>
    /// <param name="x">From 0 at the area's left edge to 1 at its right edge; others are clamped.</param>
    /// <param name="y">From 0 at the area's top edge to 1 at its bottom edge; others are clamped.</param>
    public void Touch(uint id, TouchPhase phase, double x, double y)
    {
        if (!IsReading)
        {
            return;
        }

        _state.Apply(InputEvent.Touch(id, phase, ToPosition(x), ToPosition(y)));
        ShowTouches();
    }

    /// <inheritdoc />
    protected override void OnShown()
    {
        _source.Changed += OnSourceChanged;
        Begin();
    }

    /// <inheritdoc />
    protected override void OnHidden()
    {
        _source.Changed -= OnSourceChanged;
        _isPaused = false;
        End(string.Empty);
    }

    private static int ToPosition(double value) =>
        double.IsNaN(value) ? 0 : (int)Math.Round(Math.Clamp(value, 0, 1) * PositionMax, MidpointRounding.AwayFromZero);

    private void Begin()
    {
        _isPaused = false;
        switch (_source.Access)
        {
            case InputCheckAccess.Game:
                End(InputCheckTexts.TakenByGame);
                break;
            case InputCheckAccess.Background:
                _isPaused = true;
                End(InputCheckTexts.InBackground);
                break;
            default:
                _isStarting = true;
                Status = InputCheckTexts.Looking;
                _gate.Begin(() => Status = InputCheckTexts.NoAnswer, Read);
                break;
        }
    }

    // The rest of the start, once the system answered. The source gives the controllers that are there
    // while it starts, so the page takes events before it has the reading.
    private void Read()
    {
        _isStarting = false;
        IsReading = true;
        try
        {
            _reading = _source.Start(_sink);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(InputCheckViewModel), $"Starting the input failed with {exception.GetType().Name}.");
            End(InputCheckTexts.CannotRead);
            return;
        }

        Status = string.Empty;
        LacksController = Pads.Count == 0;
        ShowKeys();
        ShowMouse();
        ShowTouches();
    }

    // Gives the sources back and forgets what was held, also in the texts.
    private void End(string status)
    {
        _gate.Cancel();
        _isStarting = false;
        IsReading = false;
        var reading = _reading;
        _reading = null;
        try
        {
            reading?.Dispose();
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(InputCheckViewModel), $"Stopping the input failed with {exception.GetType().Name}.");
        }

        _state.Clear();
        Pads.Clear();
        LacksController = false;
        KeyboardText = string.Empty;
        MouseText = string.Empty;
        TouchText = string.Empty;
        Status = status;
    }

    private void OnSourceChanged(object? sender, EventArgs e)
    {
        if (_source.Access != InputCheckAccess.Free)
        {
            // A page that lost the input to a game stays so until it is opened again.
            if (HoldsKeys || _isPaused)
            {
                Begin();
            }
        }
        else if (_isPaused)
        {
            Begin();
        }
        else if (IsReading)
        {
            ShowKeys();
            ShowMouse();
        }
    }

    private void Take(ReadOnlySpan<InputEvent> events)
    {
        if (!IsReading)
        {
            return;
        }

        foreach (ref readonly var inputEvent in events)
        {
            _state.Apply(in inputEvent);
            switch (inputEvent.Kind)
            {
                case InputEventKind.Gamepad:
                    ShowPad((int)inputEvent.Id);
                    break;
                case InputEventKind.Key:
                    ShowKeys();
                    break;
                default:
                    ShowMouse();
                    break;
            }
        }
    }

    // A controller that is gone leaves the page with everything that it held.
    private void ShowPad(int slot)
    {
        var index = 0;
        while (index < Pads.Count && Pads[index].Slot < slot)
        {
            index++;
        }

        var isListed = index < Pads.Count && Pads[index].Slot == slot;
        if (_state.Pad(slot) is not { } state)
        {
            if (isListed)
            {
                Pads.RemoveAt(index);
            }
        }
        else if (isListed)
        {
            Pads[index].State = state;
        }
        else
        {
            Pads.Insert(index, new InputCheckPadViewModel(slot, _source.ControllerName(slot), state));
        }

        LacksController = Pads.Count == 0;
    }

    private void ShowKeys() => KeyboardText = _source.HasKeyboard
        ? InputCheckTexts.KeysHeld(Held(InputNames.OfKeys(_state.Keys)))
        : InputCheckTexts.NoKeyboard;

    private void ShowMouse() => MouseText = _source.HasMouse
        ? InputCheckTexts.MouseState(
            Held(string.Join('+', _state.MouseButtons.Select(MouseButtonName))),
            Way(_state.MovedX, InputCheckTexts.ToTheRight, InputCheckTexts.ToTheLeft),
            Way(_state.MovedY, InputCheckTexts.Downwards, InputCheckTexts.Upwards),
            Way(_state.WheelY / CountsPerNotch, InputCheckTexts.Upwards, InputCheckTexts.Downwards),
            Way(_state.WheelX / CountsPerNotch, InputCheckTexts.ToTheRight, InputCheckTexts.ToTheLeft))
        : InputCheckTexts.NoMouse;

    private void ShowTouches()
    {
        var touches = _state.Touches;
        var places = touches.Select(
            touch => InputCheckTexts.FingerPlace(Math.Round(touch.X * 100 / PositionMax), Math.Round(touch.Y * 100 / PositionMax)));
        TouchText = touches.Count == 0
            ? InputCheckTexts.NoFingers
            : InputCheckTexts.Fingers(touches.Count, string.Join(UiLanguage.Pick("; ", "；"), places));
    }

    private static string Way(double value, Func<string, string> positive, Func<string, string> negative) =>
        (value < 0 ? negative : positive)(Math.Abs(value).ToString("0.#", CultureInfo.InvariantCulture));

    // The names that InputNames gives are the same in every language, save the word for nothing.
    private static string Held(string names) => names.Length == 0 || names == InputNames.None ? InputCheckTexts.NothingHeld : names;

    private static string MouseButtonName(uint button) => (MouseButton)button switch
    {
        MouseButton.Left => InputCheckTexts.LeftButton,
        MouseButton.Right => InputCheckTexts.RightButton,
        MouseButton.Middle => InputCheckTexts.MiddleButton,
        MouseButton.Extra1 => InputCheckTexts.ExtraButton(1),
        MouseButton.Extra2 => InputCheckTexts.ExtraButton(2),
        _ => InputCheckTexts.OtherButton(button),
    };

    private sealed class PageSink(InputCheckViewModel page) : IInputSink
    {
        public void Submit(ReadOnlySpan<InputEvent> events) => page.Take(events);
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Buttons = Paneport.Core.Input.MouseButton;

namespace Paneport.Core.Input;

/// <summary>
/// The one place that decides what reaches the game (docs/design/input.md sections 7 and 8): it
/// gives controllers their slots, lets the on-screen gamepad stand in for a missing one, holds the
/// input back while the menu is open and lets go of everything that is held when it does. Used from
/// the main thread only; the delayed action that the constructor takes must run on that thread too.
/// </summary>
public sealed class GameInputRouter : IGameInput, IInputUse, IGameCloseRequest
{
    private const int MaxBatch = 256;
    private const double CountsPerNotch = 120;
    private const double PositionMax = 65535;

    // The usages of Left Alt and F4 on the HID page 7.
    private const int LeftAltUsage = 0xE2;
    private const int F4Usage = 0x3D;

    // CapsLock, NumLock, and the keys of the number pad that need NumLock: the digits 1 to 0 and the point.
    private const int CapsLockUsage = 0x39;
    private const int NumLockUsage = 0x53;
    private const int FirstPadDigit = 0x59;
    private const int PadPoint = 0x63;

    // In the order in which they go down with a key.
    private static readonly (KeyModifiers Modifier, int Usage)[] s_modifiers =
    [
        (KeyModifiers.Control, 0xE0), (KeyModifiers.Shift, UsKeyboard.LeftShift), (KeyModifiers.Alt, LeftAltUsage),
        (KeyModifiers.Windows, 0xE3),
    ];

    private readonly IInputSink _sink;
    private readonly Func<TimeSpan, Action, IDisposable> _runLater;
    private readonly PlayerSlots _slots = new();
    private readonly PadState?[] _controllers = new PadState?[PlayerSlots.Count];
    private readonly PadState?[] _sent = new PadState?[PlayerSlots.Count];
    private readonly PadButtons[] _ignored = new PadButtons[PlayerSlots.Count];
    private readonly Source[] _sources = new Source[PlayerSlots.Count];
    private readonly ChordWatch[] _chords = new ChordWatch[PlayerSlots.Count];
    private readonly ChordWatch _onScreenChord;
    private readonly Dictionary<int, InputHolders> _heldKeys = [];
    private readonly Dictionary<Buttons, InputHolders> _heldButtons = [];
    private readonly List<InputEvent> _pending = [];
    private readonly TimeProvider _time;
    private readonly Dictionary<object, string> _categories = [];
    private readonly Dictionary<InputEventKind, long> _taken = [];
    private ControlOutput? _output;
    private readonly ControllerPlay?[] _plays = new ControllerPlay?[PlayerSlots.Count];
    private readonly ControllerMouse _controllerMouse = new();
    private ControllerParts _parts = new(null);

    // While this is true, what a controller's play makes of the gamepad is not sent at once but with what follows.
    private bool _isPlaying;
    private long? _onScreenSince;
    private TimeSpan _onScreenTime;
    private long _controllerStates;
    private string? _controller;
    private PadState _onScreen;
    private bool _isActive;
    private bool _isBlocked;
    private bool _isTyping;
    private bool _isNumLockPressed;
    private bool _showsOnScreenGamepad = true;
    private bool _onScreenSendsGamepad = true;
    private bool _menuPending;
    private bool _screenChangedPending;
    private double _moveX;
    private double _moveY;
    private double _wheelX;
    private double _wheelY;

    /// <summary>Creates the router.</summary>
    /// <param name="sink">Where the events go.</param>
    /// <param name="time">The clock of the menu chord.</param>
    /// <param name="runLater">
    /// Runs an action on the UI thread after a delay, so that the menu chord fires while no further
    /// event arrives. Disposing what it returns cancels the action.
    /// </param>
    public GameInputRouter(IInputSink sink, TimeProvider time, Func<TimeSpan, Action, IDisposable> runLater)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(runLater);
        _sink = sink;
        _time = time;
        _runLater = runLater;
        for (var slot = 0; slot < _chords.Length; slot++)
        {
            _chords[slot] = new ChordWatch(new MenuChord(time));
        }

        _onScreenChord = new ChordWatch(new MenuChord(time));
        Released += (_, _) => _output?.LetGo();
    }

    /// <inheritdoc/>
    public event EventHandler? MenuRequested;

    /// <summary>Raised when <see cref="HasOnScreenGamepad"/> or <see cref="IsOnScreenGamepadVisible"/> changed.</summary>
    public event EventHandler? OnScreenGamepadChanged;

    /// <summary>Raised after <see cref="IsBlocked"/> changed, when the menu opened or closed.</summary>
    public event EventHandler? IsBlockedChanged;

    /// <summary>
    /// Raised after everything that the game holds was let go of: by <see cref="ReleaseAll"/>, when the
    /// menu opened, and when no game shows any more. Raised as well when a controller came or went. What the controls
    /// and the app's keyboard hold is let go of then, and the other gamepads and a hardware keyboard stay as they are.
    /// </summary>
    public event EventHandler? Released;

    private enum Source
    {
        None,
        Controller,
        OnScreen,
    }

    /// <summary>
    /// Gets or sets whether a game shows. While it does not, nothing is submitted, and the game sees
    /// no gamepad. When it turns true, the controllers that are present connect.
    /// </summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (value == _isActive)
            {
                return;
            }

            var before = Snapshot();
            _isActive = value;
            if (value)
            {
                // A game starts with both off, and another game is another Windows.
                IsCapsLockOn = false;
                IsNumLockOn = false;
                _isNumLockPressed = false;
            }
            else
            {
                ReleaseHeld();
                LetGoAll();
            }

            Apply(before);
            Finish();
            if (!value)
            {
                Released?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <inheritdoc/>
    public bool IsBlocked
    {
        get => _isBlocked;
        set
        {
            if (value == _isBlocked)
            {
                return;
            }

            _isBlocked = value;
            if (value)
            {
                ReleaseHeld();
                LetGoAll();
            }

            UpdateAll();
            Finish();
            if (value)
            {
                Released?.Invoke(this, EventArgs.Empty);
            }

            IsBlockedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Gets or sets whether the app's keyboard is open. The on-screen controls are away meanwhile. A change lets go of
    /// what is held, so that nothing stays pressed.
    /// </summary>
    public bool IsTyping
    {
        get => _isTyping;
        set
        {
            if (value == _isTyping)
            {
                return;
            }

            _isTyping = value;
            TrackOnScreen();
            if (value)
            {
                ReleaseAll();
            }
            else
            {
                LetGoOfKeys();
            }
        }
    }

    /// <summary>Gets whether Windows takes CapsLock for on: each press that reached the game turned it.</summary>
    public bool IsCapsLockOn { get; private set; }

    /// <summary>Gets whether Windows takes NumLock for on, by the same rule.</summary>
    public bool IsNumLockOn { get; private set; }

    /// <inheritdoc/>
    public bool HasOnScreenGamepad => _isActive && _slots.Connected == 0;

    /// <inheritdoc/>
    /// <remarks>This is the user's wish; <see cref="IsOnScreenGamepadVisible"/> says what is shown now.</remarks>
    public bool ShowsOnScreenGamepad
    {
        get => _showsOnScreenGamepad;
        set
        {
            if (value == _showsOnScreenGamepad)
            {
                return;
            }

            var before = Snapshot();
            _showsOnScreenGamepad = value;
            Apply(before);
            Finish();
        }
    }

    /// <summary>
    /// Gets whether the on-screen gamepad is shown now, and takes slot 0: a game shows, the user
    /// wants it, and no controller is connected.
    /// </summary>
    public bool IsOnScreenGamepadVisible => HasOnScreenGamepad && _showsOnScreenGamepad;

    /// <summary>
    /// Gets or sets whether the controls on the screen send a gamepad. While they send only keys and the mouse, the game
    /// sees no controller in slot 0, so that it does not take its player for one who holds a controller.
    /// </summary>
    public bool OnScreenSendsGamepad
    {
        get => _onScreenSendsGamepad;
        set
        {
            if (value != _onScreenSendsGamepad)
            {
                _onScreenSendsGamepad = value;
                _onScreen = PadState.Neutral;
                ResetChord(_onScreenChord);
                UpdateSlot(0);
                Finish();
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The router does nothing with it. What turns the touches into mouse input asks for it, and so do the controls.
    /// </remarks>
    public PresetMouse TouchMouse { get; set; } = new();

    /// <inheritdoc/>
    public event EventHandler? TouchIgnored;

    /// <inheritdoc/>
    public event EventHandler<AppControlEventArgs>? ControllerAsked;

    /// <inheritdoc/>
    public ControlPreset? ControllerPreset
    {
        get => _parts.Preset;
        set
        {
            if (ReferenceEquals(value, _parts.Preset))
            {
                return;
            }

            var before = _parts;
            _parts = new ControllerParts(value);
            var changed = _parts.ChangedFrom(before);
            for (var slot = 0; slot < PlayerSlots.Count; slot++)
            {
                if (_controllers[slot] is { } state)
                {
                    // A button that does something else from now on counts only after it was up.
                    _ignored[slot] |= state.Buttons & (PadButtons)changed;
                    LetGo(slot);
                }
            }

            UpdateAll();
            Finish();
        }
    }

    private bool Passing => _isActive && !_isBlocked;

    // The one holder of the keys and buttons that the controls and the fingers on the picture press, so that neither
    // lets go of what the other holds.
    internal ControlOutput OutputFor(TimeProvider time, Func<TimeSpan, Action, IDisposable> runLater) =>
        _output ??= new ControlOutput(this, time, runLater);

    // As the app's keyboard closes, and before it types a text. That begins with everything up: a key that is down
    // already would not be pressed again, and a held Shift would change what is typed.
    internal void LetGoOfKeys()
    {
        ReleaseHeldKeys(InputHolders.Device | InputHolders.Typed);
        LetGoOfControllers();
    }

    // The shared output let everything go, or a keyboard's keys went up, which takes what the controllers hold by the
    // preset with it.
    internal void LetGoOfControllers()
    {
        _controllerMouse.Forget(_output);
        for (var slot = 0; slot < PlayerSlots.Count; slot++)
        {
            if (_plays[slot] is { HoldsAnything: true })
            {
                LetGo(slot);
                UpdateSlot(slot);
            }
        }

        Finish();
    }

    // What turns the touches into mouse input tells of a finger that it leaves alone.
    internal void IgnoreTouch() => TouchIgnored?.Invoke(this, EventArgs.Empty);

    /// <summary>Takes a controller. A controller that already has a slot keeps it; a fifth one is ignored.</summary>
    /// <param name="key">An object that stands for the controller.</param>
    /// <param name="category">The kind of controller, such as <c>DualSense</c>, which is not its name; null keeps what is known.</param>
    public void Connected(object key, string? category = null)
    {
        var before = Snapshot();
        var isNew = _slots.SlotOf(key) < 0;
        var slot = _slots.Connect(key);
        if (slot < 0)
        {
            return;
        }

        // What the controllers hold by the preset is let go when another one connects.
        if (isNew)
        {
            LetGoAll();
        }

        if (category is not null)
        {
            _categories[key] = category;
        }

        _controllers[slot] ??= PadState.Neutral;
        Apply(before);
        Finish();
        if (isNew)
        {
            LetGoOfControls();
        }
    }

    /// <summary>Takes a controller's new state. A controller that has no slot is ignored.</summary>
    /// <param name="key">The controller.</param>
    /// <param name="state">The state.</param>
    public void Update(object key, PadState state)
    {
        var slot = _slots.SlotOf(key);
        if (slot < 0)
        {
            return;
        }

        _controllers[slot] = state;
        if (Passing && state != PadState.Neutral)
        {
            _controllerStates++;
            _controller = _categories.GetValueOrDefault(key, "unknown");
        }

        FeedChord(_chords[slot], state.Buttons);
        var asked = Play(slot, state);
        UpdateSlot(slot);
        Finish();
        foreach (var control in asked)
        {
            ControllerAsked?.Invoke(this, new AppControlEventArgs(control));
        }
    }

    /// <summary>Frees a controller's slot. When it was the last controller, the on-screen gamepad may return.</summary>
    /// <param name="key">The controller.</param>
    public void Disconnected(object key)
    {
        var before = Snapshot();
        var slot = _slots.Disconnect(key);
        if (slot < 0)
        {
            return;
        }

        // The keys and locks of the other controllers go as well (C-0008 section 7).
        LetGoAll();
        _plays[slot] = null;
        _controllers[slot] = null;
        _categories.Remove(key);
        ResetChord(_chords[slot]);
        Apply(before);
        Finish();
        LetGoOfControls();
    }

    /// <summary>Finds the controller of a player slot.</summary>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <returns>The object that stands for it, or null when no controller has the slot.</returns>
    public object? ControllerAt(int slot) => _slots.KeyOf(slot);

    /// <summary>Takes the state of the on-screen gamepad. It counts only while that gamepad is visible.</summary>
    /// <param name="state">The state.</param>
    public void UpdateOnScreen(PadState state)
    {
        if (!IsOnScreenGamepadVisible || !_onScreenSendsGamepad)
        {
            return;
        }

        _onScreen = state;
        FeedChord(_onScreenChord, state.Buttons);
        UpdateSlot(0);
        Finish();
    }

    /// <summary>
    /// Takes a key of a hardware keyboard, or one that a control or the app's keyboard holds. A key that is already
    /// down, and a release of one that is not or that another still holds, are dropped.
    /// </summary>
    /// <param name="usage">The usage on the HID page 7, 1 to 65535.</param>
    /// <param name="down">Whether it went down.</param>
    /// <param name="holder">Who holds it.</param>
    public void Key(int usage, bool down, InputHolders holder = InputHolders.Device)
    {
        if (!Passing || usage is < 1 or > ushort.MaxValue)
        {
            return;
        }

        SetKey(usage, down, holder);
        Finish();
    }

    /// <summary>
    /// Takes a key that the app's keyboard types while <see cref="IsTyping"/> is true. What is held with it goes down
    /// before it and up after it, in one batch with it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="down">Whether it went down.</param>
    public void TypeKey(UsKey key, bool down)
    {
        if (!Passing || !_isTyping)
        {
            return;
        }

        if (down)
        {
            foreach (var (modifier, usage) in s_modifiers)
            {
                if (key.Modifiers.HasFlag(modifier))
                {
                    SetKey(usage, true, InputHolders.Typed);
                }
            }
        }

        SetKey(key.Usage, down, InputHolders.Typed);
        if (!down)
        {
            for (var at = s_modifiers.Length - 1; at >= 0; at--)
            {
                if (key.Modifiers.HasFlag(s_modifiers[at].Modifier))
                {
                    SetKey(s_modifiers[at].Usage, false, InputHolders.Typed);
                }
            }
        }

        Finish();
    }

    /// <summary>
    /// Lets go of what is held, then presses Alt and F4 and releases them, in one batch, also while the
    /// app's keyboard is open. No key stays held.
    /// </summary>
    /// <returns>False, with nothing sent, when no input passes to the game.</returns>
    public bool TryAskToClose()
    {
        if (!Passing)
        {
            return false;
        }

        ReleaseAll();
        SetKey(LeftAltUsage, true);
        SetKey(F4Usage, true);
        SetKey(F4Usage, false);
        SetKey(LeftAltUsage, false);
        Finish();
        return true;
    }

    /// <summary>Takes a motion of the mouse. What is less than one count is kept for the next call.</summary>
    /// <param name="dx">The counts to the right.</param>
    /// <param name="dy">The counts down.</param>
    public void MouseMove(float dx, float dy)
    {
        if (!Passing || !float.IsFinite(dx) || !float.IsFinite(dy))
        {
            return;
        }

        _moveX += dx;
        _moveY += dy;
        var x = TakeWhole(ref _moveX);
        var y = TakeWhole(ref _moveY);
        if (x != 0 || y != 0)
        {
            Emit(InputEvent.MouseMove(x, y));
        }

        Finish();
    }

    /// <summary>Takes a mouse button.</summary>
    /// <param name="button">The button.</param>
    /// <param name="down">Whether it went down.</param>
    /// <param name="holder">Who holds it.</param>
    public void MouseButton(Buttons button, bool down, InputHolders holder = InputHolders.Device)
    {
        if (!Passing || button is < Buttons.Left or > Buttons.Extra2)
        {
            return;
        }

        if (Changes(_heldButtons, button, down, holder))
        {
            Emit(InputEvent.MouseButton(button, down));
        }

        Finish();
    }

    /// <summary>Takes a turn of the wheel. What is less than 1/120 of a notch is kept for the next call.</summary>
    /// <param name="x">Notches of the horizontal wheel, right positive.</param>
    /// <param name="y">Notches of the wheel, away from the user positive.</param>
    public void MouseWheel(float x, float y)
    {
        if (!Passing || !float.IsFinite(x) || !float.IsFinite(y))
        {
            return;
        }

        _wheelX += x * CountsPerNotch;
        _wheelY += y * CountsPerNotch;
        var wholeX = TakeWhole(ref _wheelX);
        var wholeY = TakeWhole(ref _wheelY);
        if (wholeX != 0 || wholeY != 0)
        {
            Emit(InputEvent.MouseWheel(wholeX, wholeY));
        }

        Finish();
    }

    /// <summary>Takes the position of the pointer across the game's picture.</summary>
    /// <param name="x">From 0 at the left edge to 1 at the right edge; others are clamped.</param>
    /// <param name="y">From 0 at the top edge to 1 at the bottom edge; others are clamped.</param>
    public void MousePosition(float x, float y)
    {
        if (!Passing || !float.IsFinite(x) || !float.IsFinite(y))
        {
            return;
        }

        Emit(InputEvent.MousePosition(ToPosition(x), ToPosition(y)));
        Finish();
    }

    /// <summary>
    /// Lets go of everything that the game holds: the gamepads go neutral and stay connected, and
    /// every key and button is released. A button that is still held counts again only after its
    /// release; a stick or trigger counts with the next state.
    /// </summary>
    public void ReleaseAll()
    {
        ReleaseHeld();
        LetGoAll();
        for (var slot = 0; slot < PlayerSlots.Count; slot++)
        {
            if (SourceState(slot) is not { } state)
            {
                continue;
            }

            _ignored[slot] = state.Buttons;
            if (_sent[slot] is { } sent && sent != PadState.Neutral)
            {
                _sent[slot] = PadState.Neutral;
                Emit(InputEvent.Gamepad(slot, PadState.Neutral));
            }
        }

        Finish();
        Released?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public InputUse ReadUse() => new(
        new Dictionary<InputEventKind, long>(_taken),
        _onScreenTime + (_onScreenSince is { } since ? _time.GetElapsedTime(since) : TimeSpan.Zero),
        _controllerStates,
        _controller);

    /// <summary>Lets go of every key that a keyboard holds, for one that went away.</summary>
    public void ReleaseKeys()
    {
        ReleaseHeldKeys(InputHolders.Device);
        Finish();
    }

    /// <summary>Lets go of every button that a mouse holds, for one that went away.</summary>
    public void ReleaseMouseButtons()
    {
        ReleaseHeldButtons(InputHolders.Device);
        Finish();
    }

    private static int TakeWhole(ref double accumulated)
    {
        accumulated = Math.Clamp(accumulated, -1e6, 1e6);
        var whole = (int)Math.Truncate(accumulated);
        accumulated -= whole;
        return whole;
    }

    private static int ToPosition(float value) =>
        (int)Math.Round(Math.Clamp(value, 0f, 1f) * PositionMax, MidpointRounding.AwayFromZero);

    private ControllerPlay PlayOf(int slot) => _plays[slot] ??= new ControllerPlay(
        this,
        _time,
        _runLater,
        OutputFor(_time, _runLater),
        _controllerMouse,
        () =>
        {
            if (!_isPlaying)
            {
                UpdateSlot(slot);
                Finish();
            }
        });

    // Takes a controller's new state into the preset. What it gives back is what it asks of the app.
    private List<AppControl> Play(int slot, PadState state)
    {
        List<AppControl> asked = [];
        if (_parts.Preset is null)
        {
            return asked;
        }

        if (!Passing)
        {
            LetGo(slot);
            return asked;
        }

        var wasPlaying = _isPlaying;
        _isPlaying = true;
        try
        {
            PlayOf(slot).Take(state, _parts, asked);
        }
        finally
        {
            _isPlaying = wasPlaying;
        }

        return asked;
    }

    // Lets go of what a slot's controller holds by the preset. The caller brings the slot up to date.
    private void LetGo(int slot)
    {
        if (_controllers[slot] is not { } state || (_plays[slot] is null && _parts.Preset is null))
        {
            return;
        }

        var wasPlaying = _isPlaying;
        _isPlaying = true;
        try
        {
            PlayOf(slot).LetGo(state);
        }
        finally
        {
            _isPlaying = wasPlaying;
        }
    }

    // What the controls and the app's keyboard hold goes when a controller comes or goes (C-0008 section 7), whether or
    // not it is the only one.
    private void LetGoOfControls()
    {
        if (_isActive)
        {
            ReleaseHeldKeys(InputHolders.Typed);
            Finish();
            Released?.Invoke(this, EventArgs.Empty);
        }
    }

    private void LetGoAll()
    {
        for (var slot = 0; slot < PlayerSlots.Count; slot++)
        {
            LetGo(slot);
        }
    }

    private (bool Has, bool Visible) Snapshot() => (HasOnScreenGamepad, IsOnScreenGamepadVisible);

    // Called after a change that can alter which source a slot has.
    private void Apply((bool Has, bool Visible) before)
    {
        if (before.Visible && !IsOnScreenGamepadVisible)
        {
            _onScreen = PadState.Neutral;
            ResetChord(_onScreenChord);
        }

        TrackOnScreen();
        UpdateAll();
        if (before != Snapshot())
        {
            _screenChangedPending = true;
        }
    }

    // The overlay leaves the on-screen gamepad out while the app's keyboard is open.
    private void TrackOnScreen()
    {
        if (IsOnScreenGamepadVisible && !_isTyping)
        {
            _onScreenSince ??= _time.GetTimestamp();
        }
        else if (_onScreenSince is { } since)
        {
            _onScreenTime += _time.GetElapsedTime(since);
            _onScreenSince = null;
        }
    }

    private Source SourceOf(int slot)
    {
        if (_controllers[slot] is not null)
        {
            return Source.Controller;
        }

        return slot == 0 && IsOnScreenGamepadVisible && _onScreenSendsGamepad ? Source.OnScreen : Source.None;
    }

    private PadState? SourceState(int slot) => SourceOf(slot) switch
    {
        Source.Controller => _controllers[slot],
        Source.OnScreen => _onScreen,
        _ => null,
    };

    private void UpdateAll()
    {
        for (var slot = 0; slot < PlayerSlots.Count; slot++)
        {
            UpdateSlot(slot);
        }
    }

    // Brings what the game sees of one slot in line with its source. Buttons that were held while
    // the input was held back, or when everything was released, stay out until they are let go.
    private void UpdateSlot(int slot)
    {
        var kind = SourceOf(slot);
        if (kind != _sources[slot])
        {
            _sources[slot] = kind;
            _ignored[slot] = PadButtons.None;
        }

        PadState? target = null;
        if (SourceState(slot) is { } source)
        {
            _ignored[slot] = _isActive && !_isBlocked ? _ignored[slot] & source.Buttons : source.Buttons;
            if (_isActive)
            {
                target = _isBlocked ? PadState.Neutral : source with { Buttons = source.Buttons & ~_ignored[slot] };
            }

            if (kind == Source.Controller && _parts.Preset is not null)
            {
                // While the preset sends no part of a gamepad, the game sees none in this slot.
                if (!_parts.SendsGamepad)
                {
                    target = null;
                }
                else if (target is { } plain && !_isBlocked)
                {
                    target = PlayOf(slot).Compose(plain, _parts);
                }
            }
        }
        else
        {
            _ignored[slot] = PadButtons.None;
        }

        if (target == _sent[slot])
        {
            return;
        }

        _sent[slot] = target;
        Emit(target is { } state ? InputEvent.Gamepad(slot, state) : InputEvent.GamepadGone(slot));
    }

    private void SetKey(int usage, bool down, InputHolders holder = InputHolders.Device)
    {
        // Windows starts with NumLock off, and without it the digits of the number pad move the cursor.
        if (down && usage is >= FirstPadDigit and <= PadPoint && !_isNumLockPressed)
        {
            SetKey(NumLockUsage, true);
            SetKey(NumLockUsage, false);
        }

        if (!Changes(_heldKeys, usage, down, holder))
        {
            return;
        }

        if (down && usage == CapsLockUsage)
        {
            IsCapsLockOn = !IsCapsLockOn;
        }
        else if (down && usage == NumLockUsage)
        {
            IsNumLockOn = !IsNumLockOn;
            _isNumLockPressed = true;
        }

        Emit(InputEvent.Key(usage, down));
    }

    // Takes down who holds a key or button now, and says whether that turns it for the game.
    private static bool Changes<T>(Dictionary<T, InputHolders> held, T what, bool down, InputHolders holder)
        where T : notnull
    {
        var before = held.GetValueOrDefault(what);
        var after = down ? before | holder : before & ~holder;
        if (after == InputHolders.None)
        {
            held.Remove(what);
        }
        else
        {
            held[what] = after;
        }

        return (before == InputHolders.None) != (after == InputHolders.None);
    }

    private void ReleaseHeld()
    {
        const InputHolders Everybody = InputHolders.Device | InputHolders.Screen | InputHolders.Typed;
        ReleaseHeldKeys(Everybody);
        ReleaseHeldButtons(Everybody);
    }

    private void ReleaseHeldKeys(InputHolders holders)
    {
        foreach (var usage in _heldKeys.Keys.ToList())
        {
            SetKey(usage, false, holders);
        }
    }

    private void ReleaseHeldButtons(InputHolders holders)
    {
        foreach (var button in _heldButtons.Keys.ToList())
        {
            if (Changes(_heldButtons, button, false, holders))
            {
                Emit(InputEvent.MouseButton(button, false));
            }
        }

        _moveX = 0;
        _moveY = 0;
        _wheelX = 0;
        _wheelY = 0;
    }

    private void FeedChord(ChordWatch watch, PadButtons buttons)
    {
        watch.Buttons = buttons;
        var view = (buttons & PadButtons.View) != 0;
        var menu = (buttons & PadButtons.Menu) != 0;
        if (!view || !menu)
        {
            watch.Timer?.Dispose();
            watch.Timer = null;
            watch.Chord.Update(view, menu);
            watch.Fired &= view || menu;
            return;
        }

        if (watch.Chord.Update(true, true))
        {
            watch.Fired = true;
            _menuPending |= _isActive;
        }
        else if (!watch.Fired && watch.Timer is null)
        {
            // No further event may come while the buttons are held still, so a timer asks again.
            watch.Timer = _runLater(watch.Chord.Remaining, () =>
            {
                watch.Timer = null;
                FeedChord(watch, watch.Buttons);
                Finish();
            });
        }
    }

    private static void ResetChord(ChordWatch watch)
    {
        watch.Timer?.Dispose();
        watch.Timer = null;
        watch.Buttons = PadButtons.None;
        watch.Fired = false;
        watch.Chord.Update(false, false);
    }

    private void Emit(InputEvent inputEvent) => _pending.Add(inputEvent);

    // Sends what the call produced as one ordered stream, and only then tells listeners, so that a
    // handler that reacts sees the game's input already delivered. A sink that throws loses the rest of
    // the call's events: sent later, they would be older than what the game has by then.
    private void Finish()
    {
        try
        {
            for (var start = 0; start < _pending.Count; start += MaxBatch)
            {
                var count = Math.Min(MaxBatch, _pending.Count - start);
                _sink.Submit(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pending).Slice(start, count));
                for (var index = start; index < start + count; index++)
                {
                    _taken[_pending[index].Kind] = _taken.GetValueOrDefault(_pending[index].Kind) + 1;
                }
            }
        }
        finally
        {
            _pending.Clear();
            Announce();
        }
    }

    private void Announce()
    {
        if (_screenChangedPending)
        {
            _screenChangedPending = false;
            OnScreenGamepadChanged?.Invoke(this, EventArgs.Empty);
        }

        if (_menuPending)
        {
            _menuPending = false;
            MenuRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class ChordWatch(MenuChord chord)
    {
        public MenuChord Chord { get; } = chord;

        public PadButtons Buttons { get; set; }

        public IDisposable? Timer { get; set; }

        public bool Fired { get; set; }
    }
}

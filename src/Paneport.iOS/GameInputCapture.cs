// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Threading;
using Foundation;
using GameController;
using Paneport.Core.Input;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// Takes controllers, the keyboard and mice from GameController and gives them to the router
// (docs/design/input.md section 7). Nothing is subscribed until an owner calls Enable, and the last
// owner's lease takes everything back: the observers are removed and every handler is set to null.
// The handlers run on GameController's handler queue, which stays the main queue, and the
// notifications are brought to the main thread, which is the UI thread. Every delegate that is given
// to GameController is also kept in a field, so that it cannot be collected. A missing framework or
// an exception of a binding is logged by type and never ends the app. Not yet verified on device.
internal sealed class GameInputCapture
{
    // How many notches of the wheel one unit of GCMouseInput.Scroll counts for. Apple does not say
    // what the unit is; one notch for one unit is the assumption to confirm on a device.
    private const float NotchesPerScrollUnit = 1f;

    private readonly GameInputRouter _router;
    private readonly ILog _log;
    private readonly List<Pad> _pads = [];
    private readonly List<Mouse> _mice = [];
    private readonly List<NSObject> _observers = [];
    private readonly GCKeyboardValueChangedHandler _keyHandler;
    private GCKeyboardInput? _keyboard;
    private int _leases;
    private int _gameLeases;
    private readonly HashSet<string> _handlerFailures = [];

    public GameInputCapture(GameInputRouter router, ILog log)
    {
        _router = router;
        _log = log;
        _keyHandler = OnKey;
    }

    // Raised when the first mouse connects or the last one goes, on the main thread.
    public event EventHandler? MouseConnectionChanged;

    // Raised while the capture is on, when a keyboard connects or the last one goes, on the main thread.
    public event EventHandler? KeyboardConnectionChanged;

    public bool IsEnabled => _leases > 0;

    public int ControllerCount => _pads.Count;

    public bool HasKeyboard => _keyboard is not null;

    public int MouseCount => _mice.Count;

    public bool HasMouse => _mice.Count > 0;

    // The name of the controller in a player slot as iOS gives it, or null.
    public string? NameOf(int slot) => _router.ControllerAt(slot) is Pad pad ? pad.Controller.VendorName : null;

    // Asks GameController for what Enable would ask for on the main thread, and throws the answers away.
    // GameController probably gets the first answers from the system's controller service (not shown by a
    // stack), so a caller that does not want to wait for that service on the UI thread calls this on another
    // thread first and calls Enable when it returns. That is not shown to make Enable fast: Enable asks the
    // same three again on the main thread, and Subscribe and the sync calls ask more. The calls here only
    // read and touch no field of the capture, so any thread may make them. Each is guarded on its own, and
    // a failure is logged by type. Any thread; Enable and everything else of the capture is main thread only.
    public void Prepare()
    {
        Guard("Asking for the controllers", () => _ = GCController.Controllers);
        Guard("Asking for the keyboard", () => _ = GCKeyboard.CoalescedKeyboard?.KeyboardInput);
        Guard("Asking for the mice", () => _ = GCMouse.Mice);
    }

    // Starts the capture, or adds an owner to it. A lease that is for a game also turns off the
    // system's gestures on the controllers' Menu and View buttons for as long as it lasts; the
    // developer page's does not. Disposing the lease more than once does nothing. Main thread.
    public IDisposable Enable(bool forGame)
    {
        _leases++;
        if (forGame)
        {
            _gameLeases++;
        }

        if (_leases == 1)
        {
            Subscribe();
        }
        else if (forGame && _gameLeases == 1)
        {
            foreach (var pad in _pads)
            {
                TakeGestures(pad);
            }
        }

        return new Lease(this, forGame);
    }

    private static bool Same(NSObject first, NSObject second) => first.Handle == second.Handle;

    // GameController posts from the main thread in practice; this does not rely on it.
    private static void OnMain(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private static PadReading Read(GCExtendedGamepad gamepad) => new()
    {
        DPadUp = gamepad.DPad.Up.IsPressed,
        DPadDown = gamepad.DPad.Down.IsPressed,
        DPadLeft = gamepad.DPad.Left.IsPressed,
        DPadRight = gamepad.DPad.Right.IsPressed,
        Menu = gamepad.ButtonMenu.IsPressed,
        View = gamepad.ButtonOptions?.IsPressed ?? false,
        LeftThumb = gamepad.LeftThumbstickButton?.IsPressed ?? false,
        RightThumb = gamepad.RightThumbstickButton?.IsPressed ?? false,
        LeftShoulder = gamepad.LeftShoulder.IsPressed,
        RightShoulder = gamepad.RightShoulder.IsPressed,
        A = gamepad.ButtonA.IsPressed,
        B = gamepad.ButtonB.IsPressed,
        X = gamepad.ButtonX.IsPressed,
        Y = gamepad.ButtonY.IsPressed,
        LeftTrigger = gamepad.LeftTrigger.Value,
        RightTrigger = gamepad.RightTrigger.Value,
        LeftX = gamepad.LeftThumbstick.XAxis.Value,
        LeftY = gamepad.LeftThumbstick.YAxis.Value,
        RightX = gamepad.RightThumbstick.XAxis.Value,
        RightY = gamepad.RightThumbstick.YAxis.Value,
    };

    private void Release(bool forGame)
    {
        if (_leases == 0)
        {
            return;
        }

        _leases--;
        if (forGame)
        {
            _gameLeases--;
        }

        if (_leases == 0)
        {
            Unsubscribe();
        }
        else if (forGame && _gameLeases == 0)
        {
            foreach (var pad in _pads)
            {
                RestoreGestures(pad);
            }
        }
    }

    private void Guard(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(GameInputCapture), $"{what} failed with {exception.GetType().Name}.");
        }
    }

    private void Subscribe()
    {
        Guard("Observing the controllers", () =>
        {
            _observers.Add(Observe(GCController.DidConnectNotification, OnControllerConnected));
            _observers.Add(Observe(GCController.DidDisconnectNotification, OnControllerDisconnected));
        });
        Guard("Observing the keyboard", () =>
        {
            _observers.Add(Observe(GCKeyboard.DidConnectNotification, OnKeyboardChanged));
            _observers.Add(Observe(GCKeyboard.DidDisconnectNotification, OnKeyboardDisconnected));
        });
        Guard("Observing the mice", () =>
        {
            _observers.Add(Observe(GCMouse.DidConnectNotification, OnMiceChanged));
            _observers.Add(Observe(GCMouse.DidDisconnectNotification, OnMiceChanged));
        });
        Guard("Taking the controllers", SyncControllers);
        Guard("Taking the keyboard", SyncKeyboard);
        Guard("Taking the mice", SyncMice);
    }

    private void Unsubscribe()
    {
        foreach (var observer in _observers)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
        }

        _observers.Clear();
        Guard("Letting go of the controllers", () =>
        {
            foreach (var pad in _pads.ToArray())
            {
                Guard("Letting go of a controller", () => Remove(pad));
            }
        });
        Guard("Letting go of the keyboard", DetachKeyboard);
        Guard("Letting go of the mice", () =>
        {
            var hadMouse = HasMouse;
            foreach (var mouse in _mice.ToArray())
            {
                Guard("Letting go of a mouse", () => DetachMouse(mouse));
            }

            if (hadMouse)
            {
                MouseConnectionChanged?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    private NSObject Observe(NSString name, Action<NSNotification> handler) =>
        NSNotificationCenter.DefaultCenter.AddObserver(name, notification => OnMain(() =>
        {
            if (_leases > 0)
            {
                handler(notification);
            }
        }));

    // Controllers. A controller without the extended gamepad profile is ignored.

    private void OnControllerConnected(NSNotification notification) =>
        Guard("Taking a controller", () =>
        {
            if (notification.Object is GCController controller)
            {
                Attach(controller);
            }

            SyncControllers();
        });

    private void OnControllerDisconnected(NSNotification notification) =>
        Guard("Letting go of a controller", () =>
        {
            if (notification.Object is GCController controller && FindPad(controller) is { } pad)
            {
                Remove(pad);
            }

            SyncControllers();
        });

    private Pad? FindPad(GCController controller)
    {
        foreach (var pad in _pads)
        {
            if (Same(pad.Controller, controller))
            {
                return pad;
            }
        }

        return null;
    }

    // Brings the pads in line with GCController.Controllers, which is also what finds the controllers
    // that were there before the capture began.
    private void SyncControllers()
    {
        var present = GCController.Controllers;
        foreach (var pad in _pads.ToArray())
        {
            if (!Array.Exists(present, controller => Same(controller, pad.Controller)))
            {
                Remove(pad);
            }
        }

        foreach (var controller in present)
        {
            Attach(controller);
        }

        OfferAgain();
    }

    private void Attach(GCController controller)
    {
        if (controller.ExtendedGamepad is not { } gamepad || FindPad(controller) is not null)
        {
            return;
        }

        // The kind of controller, such as "DualSense", for the session's record; never its name. It is read
        // on its own, so that a controller whose category cannot be read still plays.
        string? category = null;
        Guard("Reading a controller's category", () => category = controller.ProductCategory);
        var pad = new Pad(controller, gamepad, category);
        pad.Handler = (_, _) => OnPadChanged(pad);
        _pads.Add(pad);
        gamepad.ValueChangedHandler = pad.Handler;
        _router.Connected(pad, pad.Category);
        _router.Update(pad, PadMapping.ToState(Read(gamepad)));

        // Last and guarded, so that a controller whose gestures cannot change still plays.
        if (_gameLeases > 0)
        {
            TakeGestures(pad);
        }
    }

    // The router hears of it in any case, or the pad's slot and what it holds would stay.
    private void Remove(Pad pad)
    {
        _pads.Remove(pad);
        try
        {
            pad.Gamepad.ValueChangedHandler = null;
            RestoreGestures(pad);
        }
        finally
        {
            _router.Disconnected(pad);
        }
    }

    // The router keeps a free slot for the first controller that asks, so after a slot is freed the
    // ones that were turned away ask again, in the order in which they came.
    private void OfferAgain()
    {
        foreach (var pad in _pads)
        {
            _router.Connected(pad, pad.Category);
            _router.Update(pad, PadMapping.ToState(Read(pad.Gamepad)));
        }
    }

    private void OnPadChanged(Pad pad) =>
        Deliver(pad, static (router, changed) => router.Update(changed, PadMapping.ToState(Read(changed.Gamepad))));

    // Every handler runs inside a callback of GameController and reaches the router's listeners, so an
    // exception is logged, once for each type, and not thrown.
    private void Deliver<T>(T value, Action<GameInputRouter, T> deliver)
    {
        try
        {
            deliver(_router, value);
        }
        catch (Exception exception)
        {
            var type = exception.GetType().Name;
            if (_handlerFailures.Add(type))
            {
                _log.Write(LogLevel.Warning, nameof(GameInputCapture), $"Handling input failed with {type}; later failures of this type are not logged.");
            }
        }
    }

    private void TakeGestures(Pad pad) => Guard("Turning off a controller's gestures", () => DisableGestures(pad));

    // The Menu and View buttons, and every other button that the system binds to a gesture, such as
    // Share, go to the game while it shows. Home stays the system's, because it is how the player
    // leaves a game that no longer answers (docs/design/input.md section 7).
    private static void DisableGestures(Pad pad)
    {
        if (pad.Gestures.Count > 0)
        {
            return;
        }

        var gamepad = pad.Gamepad;
        var home = gamepad.ButtonHome;
        List<GCControllerButtonInput> buttons = [gamepad.ButtonMenu];
        if (gamepad.ButtonOptions is { } options)
        {
            buttons.Add(options);
        }

        foreach (var button in gamepad.AllButtons.ToArray())
        {
            if (button.IsBoundToSystemGesture && !buttons.Exists(known => Same(known, button)))
            {
                buttons.Add(button);
            }
        }

        foreach (var button in buttons)
        {
            if (home is not null && Same(home, button))
            {
                continue;
            }

            pad.Gestures.Add((button, button.PreferredSystemGestureState));
            button.PreferredSystemGestureState = GCSystemGestureState.Disabled;
        }
    }

    private static void RestoreGestures(Pad pad)
    {
        foreach (var (button, previous) in pad.Gestures)
        {
            button.PreferredSystemGestureState = previous;
        }

        pad.Gestures.Clear();
    }

    // The keyboard. GCKeyboard gives all keyboards as one, and its key codes are HID usages.

    private void OnKeyboardChanged(NSNotification notification) => Guard("Taking the keyboard", SyncKeyboard);

    // While another keyboard stays, the keyboard that stands for all of them stays too. Which keys the
    // lost one held is not known, so all are let go.
    private void OnKeyboardDisconnected(NSNotification notification) =>
        Guard("Letting go of a keyboard", () =>
        {
            _router.ReleaseKeys();
            SyncKeyboard();
        });

    private void SyncKeyboard()
    {
        var input = GCKeyboard.CoalescedKeyboard?.KeyboardInput;
        if (input is not null && _keyboard is not null && Same(input, _keyboard))
        {
            return;
        }

        var hadKeyboard = HasKeyboard;
        DetachKeyboard();
        if (input is not null)
        {
            input.KeyChangedHandler = _keyHandler;
            _keyboard = input;
        }

        if (hadKeyboard != HasKeyboard)
        {
            KeyboardConnectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void DetachKeyboard()
    {
        if (_keyboard is { } keyboard)
        {
            _keyboard = null;
            try
            {
                keyboard.KeyChangedHandler = null;
            }
            finally
            {
                // No release comes for a key that was held when the keyboard went away.
                _router.ReleaseKeys();
            }
        }
    }

    private void OnKey(GCKeyboardInput keyboard, GCControllerButtonInput key, nint keyCode, bool pressed)
    {
        if (keyCode >= 1 && keyCode <= ushort.MaxValue)
        {
            Deliver(((int)keyCode, pressed), static (router, change) => router.Key(change.Item1, change.pressed));
        }
    }

    // Mice. Several may be connected at once, and each reports to the router.

    private void OnMiceChanged(NSNotification notification) => Guard("Taking the mice", SyncMice);

    private void SyncMice()
    {
        var hadMouse = HasMouse;
        var present = GCMouse.Mice;
        foreach (var mouse in _mice.ToArray())
        {
            if (!Array.Exists(present, device => Same(device, mouse.Device)))
            {
                DetachMouse(mouse);
            }
        }

        foreach (var device in present)
        {
            if (device.MouseInput is { } input && !_mice.Exists(mouse => Same(mouse.Device, device)))
            {
                AttachMouse(device, input);
            }
        }

        if (hadMouse != HasMouse)
        {
            MouseConnectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void AttachMouse(GCMouse device, GCMouseInput input)
    {
        var mouse = new Mouse(device, input);
        _mice.Add(mouse);

        // GameController reports up as positive and the host wants down, so the motion is turned
        // round (docs/design/input.md section 2).
        mouse.Moved = (_, deltaX, deltaY) =>
            Deliver((deltaX, deltaY), static (router, delta) => router.MouseMove(delta.deltaX, -delta.deltaY));
        input.MouseMovedHandler = mouse.Moved;
        Bind(mouse, input.LeftButton, MouseButton.Left);
        Bind(mouse, input.RightButton, MouseButton.Right);
        Bind(mouse, input.MiddleButton, MouseButton.Middle);
        if (input.AuxiliaryButtons is { } auxiliary)
        {
            if (auxiliary.Length > 0)
            {
                Bind(mouse, auxiliary[0], MouseButton.Extra1);
            }

            if (auxiliary.Length > 1)
            {
                Bind(mouse, auxiliary[1], MouseButton.Extra2);
            }
        }

        // The wheel: up is positive on both sides. One unit is taken for one notch.
        mouse.Scrolled = (_, x, y) =>
            Deliver((x, y), static (router, turn) => router.MouseWheel(turn.x * NotchesPerScrollUnit, turn.y * NotchesPerScrollUnit));
        input.Scroll.ValueChangedHandler = mouse.Scrolled;
    }

    private void Bind(Mouse mouse, GCControllerButtonInput? button, MouseButton which)
    {
        if (button is null)
        {
            return;
        }

        GCControllerButtonValueChanged handler = (_, _, pressed) =>
            Deliver((which, pressed), static (router, change) => router.MouseButton(change.which, change.pressed));
        button.PressedChangedHandler = handler;
        mouse.Buttons.Add((button, handler));
    }

    private void DetachMouse(Mouse mouse)
    {
        _mice.Remove(mouse);
        try
        {
            mouse.Input.MouseMovedHandler = null;
            mouse.Input.Scroll.ValueChangedHandler = null;
            foreach (var (button, _) in mouse.Buttons)
            {
                button.PressedChangedHandler = null;
            }

            mouse.Buttons.Clear();
        }
        finally
        {
            _router.ReleaseMouseButtons();
        }
    }

    private sealed class Pad(GCController controller, GCExtendedGamepad gamepad, string? category)
    {
        public GCController Controller { get; } = controller;

        public string? Category { get; } = category;

        public GCExtendedGamepad Gamepad { get; } = gamepad;

        // The handler is kept here, as GameController holds only a copy of it.
        public GCExtendedGamepadValueChangedHandler? Handler { get; set; }

        // The buttons whose gesture was turned off, with what they were before.
        public List<(GCControllerButtonInput Button, GCSystemGestureState Previous)> Gestures { get; } = [];
    }

    private sealed class Mouse(GCMouse device, GCMouseInput input)
    {
        public GCMouse Device { get; } = device;

        public GCMouseInput Input { get; } = input;

        public GCMouseMoved? Moved { get; set; }

        public GCControllerDirectionPadValueChangedHandler? Scrolled { get; set; }

        public List<(GCControllerButtonInput Button, GCControllerButtonValueChanged Handler)> Buttons { get; } = [];
    }

    private sealed class Lease(GameInputCapture owner, bool forGame) : IDisposable
    {
        private GameInputCapture? _owner = owner;

        public void Dispose()
        {
            var current = _owner;
            _owner = null;
            current?.Release(forGame);
        }
    }
}

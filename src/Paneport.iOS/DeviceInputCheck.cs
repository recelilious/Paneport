// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Threading;
using Paneport.Core.Input;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// What the Input check page reads on the device (docs/design/input.md section 11). Each reading has a
// router and a capture of its own, the same types and so the same slots and mapping as a game's, and its
// router's sink is the page: nothing goes to the host. GameController keeps one handler for each
// controller, keyboard and mouse, so a second capture would take them from the first. Therefore a
// reading ends before a game's capture turns on (DeviceGameInput.Starting) and none begins while the
// app's own capture is on, and it also ends when the app goes to the background. Main thread, except for
// the question of PrepareAsync. Not yet verified on device.
internal sealed class DeviceInputCheck : IInputCheckSource
{
    private readonly DeviceGameInput _game;
    private readonly ILog _log;
    private Reading? _reading;
    private Task? _asking;
    private bool _inBackground;

    public DeviceInputCheck(DeviceGameInput game, AppLifecycle lifecycle, ILog log)
    {
        _game = game;
        _log = log;
        game.Starting += (_, _) => TakeBack();
        lifecycle.EnteredBackground += (_, _) =>
        {
            _inBackground = true;
            TakeBack();
        };
        lifecycle.Activated += (_, _) =>
        {
            if (_inBackground)
            {
                _inBackground = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };

        // As in a game: a scene that goes inactive may not report the release of what is held.
        lifecycle.Deactivated += (_, _) => _reading?.Router.ReleaseAll();
    }

    public event EventHandler? Changed;

    public InputCheckAccess Access =>
        _game.IsStarted || _game.Capture.IsEnabled ? InputCheckAccess.Game
        : _inBackground ? InputCheckAccess.Background
        : InputCheckAccess.Free;

    public bool HasKeyboard => _reading?.Capture.HasKeyboard ?? false;

    public bool HasMouse => _reading?.Capture.HasMouse ?? false;

    // On a thread of the pool, since a slow answer of the system must not hold the UI thread. Prepare
    // touches no field, so the app's own capture can ask. Each visit has a page of its own, so the question
    // that is out is kept here: a system that never answers holds one thread and not one for each visit.
    public Task PrepareAsync()
    {
        if (_asking is not { IsCompleted: false })
        {
            _asking = Task.Run(_game.Capture.Prepare);
        }

        return _asking;
    }

    public IDisposable Start(IInputSink sink)
    {
        if (Access != InputCheckAccess.Free || _reading is not null)
        {
            throw new InvalidOperationException("The input is not free.");
        }

        var router = new GameInputRouter(sink, TimeProvider.System, DeviceGameInput.RunLater) { ShowsOnScreenGamepad = false };
        var reading = new Reading(this, router, new GameInputCapture(router, _log));
        _reading = reading;
        try
        {
            reading.Begin();
        }
        catch
        {
            reading.Dispose();
            throw;
        }

        return reading;
    }

    public string? ControllerName(int slot) => _reading?.Capture.NameOf(slot);

    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    public IDisposable RunLater(TimeSpan delay, Action action) => DeviceGameInput.RunLater(delay, action);

    // The sources go back first, and then the page hears of it.
    private void TakeBack()
    {
        _reading?.Dispose();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Reading(DeviceInputCheck owner, GameInputRouter router, GameInputCapture capture) : IDisposable
    {
        private IDisposable? _lease;
        private IDisposable? _awake;
        private bool _ended;

        public GameInputRouter Router { get; } = router;

        public GameInputCapture Capture { get; } = capture;

        // The lease is a game's, so that Menu, View and Share reach the page as they reach a game. The
        // screen stays on as in a game, because iOS's idle timer follows touches and not these devices.
        public void Begin()
        {
            _awake = ScreenAwake.Shared.Hold();
            Capture.KeyboardConnectionChanged += OnConnectionChanged;
            Capture.MouseConnectionChanged += OnConnectionChanged;
            _lease = Capture.Enable(forGame: true);
            Router.IsActive = true;
        }

        // Each step runs even when one before it failed, because a handler that stays would take the
        // input from the next game.
        public void Dispose()
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            Capture.KeyboardConnectionChanged -= OnConnectionChanged;
            Capture.MouseConnectionChanged -= OnConnectionChanged;
            Guard("Letting go of what is held", () => Router.IsActive = false);
            Guard("Giving the sources back", () => _lease?.Dispose());
            Guard("Letting the screen turn off", () => _awake?.Dispose());
            owner._reading = null;
        }

        private void Guard(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                owner._log.Write(LogLevel.Warning, nameof(DeviceInputCheck), $"{what} failed with {exception.GetType().Name}.");
            }
        }

        private void OnConnectionChanged(object? sender, EventArgs e) => owner.Changed?.Invoke(owner, EventArgs.Empty);
    }
}

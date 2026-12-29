// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Threading;
using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// The device's side of the input stack (docs/design/input.md sections 1, 7 and 9): what runs while a
// game shows. Start turns the router on and the capture on, takes the game view's touches for
// touch-to-mouse, lets go of everything when the scene deactivates and asks for the pointer lock;
// Stop undoes all of it. Both run on the main thread, and Stop does nothing when Start did not run.
// Not yet verified on device.
internal sealed class DeviceGameInput
{
    private readonly CompatDatabase _compat;
    private readonly AppLifecycle _lifecycle;
    private readonly ILog _log;
    private RootViewController? _root;
    private IDisposable? _lease;
    private GameTouchInput? _touch;

    public DeviceGameInput(
        GameInputRouter router, GameInputCapture capture, CompatDatabase compat, AppLifecycle lifecycle, ILog log)
    {
        Router = router;
        Capture = capture;
        _compat = compat;
        _lifecycle = lifecycle;
        _log = log;
    }

    // Raised at each start, before this capture turns on, so that whoever reads GameController gives it
    // back first (DeviceInputCheck). IsStarted is true by then.
    public event EventHandler? Starting;

    public GameInputRouter Router { get; }

    public GameInputCapture Capture { get; }

    // Whether a game's screen has the input now.
    public bool IsStarted => _root is not null;

    // Runs an action on the UI thread after a delay, for the menu chord and the touch gestures.
    public static IDisposable RunLater(TimeSpan delay, Action action) => DispatcherTimer.RunOnce(action, delay);

    // The user's default mode of touch-to-mouse, for a program that is no title, whose own mode comes
    // with its launch. Defaults that cannot be read give the app's own mode, because the program must
    // start anyway.
    public async Task<TouchMouseMode> LoadModeAsync()
    {
        try
        {
            var defaults = await _compat.LoadUserDefaultsAsync(CancellationToken.None);
            return defaults.Play?.Touch ?? TouchMouseMode.Direct;
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(DeviceGameInput), $"Reading the touch mode failed with {exception.GetType().Name}.");
            return TouchMouseMode.Direct;
        }
    }

    // The way of the touches is the router's, which whoever shows the game has set.
    public void Start(RootViewController root)
    {
        Stop();
        _root = root;
        Starting?.Invoke(this, EventArgs.Empty);
        _touch = new GameTouchInput(Router, PictureOf(root.GameView), RunLater);

        // The controllers connect first, so that the router has them when it turns on.
        _lease = Capture.Enable(forGame: true);
        Router.IsActive = true;
        root.TouchReporter.Observer = _touch;
        root.TouchReporter.DropsIndirectPointer = Capture.HasMouse;
        root.GameView.SizeChanged += OnViewSizeChanged;
        Capture.MouseConnectionChanged += OnMouseConnectionChanged;
        _lifecycle.Deactivated += OnDeactivated;
        Router.IsBlockedChanged += OnBlockedChanged;
        Router.Released += OnReleased;
        UpdatePointerLock();
    }

    public void Stop()
    {
        if (_root is not { } root)
        {
            return;
        }

        _root = null;
        Router.Released -= OnReleased;
        Router.IsBlockedChanged -= OnBlockedChanged;
        _lifecycle.Deactivated -= OnDeactivated;
        Capture.MouseConnectionChanged -= OnMouseConnectionChanged;
        root.GameView.SizeChanged -= OnViewSizeChanged;
        if (ReferenceEquals(root.TouchReporter.Observer, _touch))
        {
            root.TouchReporter.Observer = null;
        }

        root.TouchReporter.DropsIndirectPointer = false;
        _touch?.ReleaseAll();
        _touch = null;

        // The router lets go of everything that is held and sends its gamepads away.
        Router.IsActive = false;
        _lease?.Dispose();
        _lease = null;
        root.SetPointerLockWanted(false);
    }

    // Where the game's picture stands in the view, which a touch counts from. The display takes the layer
    // before the input starts, so the view knows the picture's shape.
    private static PadRect PictureOf(GameView view)
    {
        var picture = view.PictureFrame;
        return new PadRect((double)picture.X, (double)picture.Y, (double)picture.Width, (double)picture.Height);
    }

    private void OnViewSizeChanged(object? sender, EventArgs e)
    {
        if (_root is { } root)
        {
            _touch?.SetPicture(PictureOf(root.GameView));
        }
    }

    private void OnMouseConnectionChanged(object? sender, EventArgs e)
    {
        if (_root is { } root)
        {
            root.TouchReporter.DropsIndirectPointer = Capture.HasMouse;
            UpdatePointerLock();
        }
    }

    // A scene that goes inactive may not report the release of a key or a button, so everything that
    // is held is let go of (docs/design/input.md section 7).
    private void OnDeactivated(object? sender, EventArgs e) => Router.ReleaseAll();

    // The router let go of the button that a touch held, so the touches in flight are dropped too: when
    // the scene deactivates, when the menu opens and when the phone's keyboard opens.
    private void OnReleased(object? sender, EventArgs e) => _touch?.ReleaseAll();

    // The menu opened or closed. The pointer is free while it is open, since a locked one cannot
    // press its buttons.
    private void OnBlockedChanged(object? sender, EventArgs e)
    {
        _touch?.CheckBlocked();
        UpdatePointerLock();
    }

    private void UpdatePointerLock() => _root?.SetPointerLockWanted(Capture.HasMouse && !Router.IsBlocked);
}

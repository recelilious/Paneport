// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Threading;
using CoreGraphics;
using Paneport.Core.Input;

namespace Paneport.IOS;

// The device's side of the input stack (docs/design/input.md sections 1, 7 and 9): what runs while a
// game shows. Start turns the router on and the capture on, takes the game view's touches for
// touch-to-mouse, lets go of everything when the scene deactivates and asks for the pointer lock;
// Stop undoes all of it. Both run on the main thread, and Stop does nothing when Start did not run.
// Not yet verified on device.
internal sealed class DeviceGameInput
{
    private readonly AppLifecycle _lifecycle;
    private RootViewController? _root;
    private IDisposable? _lease;
    private GameTouchInput? _touch;

    public DeviceGameInput(GameInputRouter router, GameInputCapture capture, AppLifecycle lifecycle)
    {
        Router = router;
        Capture = capture;
        _lifecycle = lifecycle;
    }

    // Raised at each start, before this capture turns on, so that whoever reads GameController gives it
    // back first (DeviceInputCheck). IsStarted is true by then.
    public event EventHandler? Starting;

    // Raised when the app is no longer active while a game shows, after everything that was held is let go of.
    public event EventHandler? Deactivated;

    public GameInputRouter Router { get; }

    public GameInputCapture Capture { get; }

    // Whether a game's screen has the input now.
    public bool IsStarted => _root is not null;

    // Runs an action on the UI thread after a delay, for the menu chord and the touch gestures.
    public static IDisposable RunLater(TimeSpan delay, Action action) => DispatcherTimer.RunOnce(action, delay);

    // The way of the touches is the router's, which whoever shows the game has set.
    public void Start(RootViewController root)
    {
        Stop();
        _root = root;
        Starting?.Invoke(this, EventArgs.Empty);
        _touch = new GameTouchInput(
            Router, InPoints(root.GameView.Bounds), InPoints(root.GameView.PictureFrame), RunLater);

        // The controllers connect first, so that the router has them when it turns on.
        _lease = Capture.Enable(forGame: true);
        Router.IsActive = true;
        root.TouchReporter.Observer = _touch;
        root.TouchReporter.DropsIndirectPointer = Capture.HasMouse;
        root.GameView.PictureMoved += OnPictureMoved;
        root.GameView.SizeChanged += OnPictureMoved;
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
        root.GameView.SizeChanged -= OnPictureMoved;
        root.GameView.PictureMoved -= OnPictureMoved;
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

    private static PadRect InPoints(CGRect frame) =>
        new((double)frame.X, (double)frame.Y, (double)frame.Width, (double)frame.Height);

    // A touch counts from the game's picture, and what the picture leaves free of the view is a bar. The display takes
    // the layer before the input starts, so the view knows the picture's shape from the beginning.
    private void OnPictureMoved(object? sender, EventArgs e)
    {
        if (_root is { } root)
        {
            _touch?.SetPicture(InPoints(root.GameView.Bounds), InPoints(root.GameView.PictureFrame));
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
    private void OnDeactivated(object? sender, EventArgs e)
    {
        Router.ReleaseAll();
        Deactivated?.Invoke(this, EventArgs.Empty);
    }

    // The router let go of the button that a touch held, so the touches in flight are dropped too: when
    // the scene deactivates, when the menu opens and when the app's keyboard opens.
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

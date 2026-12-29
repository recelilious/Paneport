// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Foundation;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Interop;
using UIKit;

namespace Paneport.IOS;

// The app's side of the display path (docs/design/display-driver.md section 4): it shows the game view
// under an overlay, owns the view's layer for the time of a session and hands it to the host. The game
// screen and the console of the device test flavor both use it. Main thread only. Not yet verified on device.
//
// In the background. The layer belongs to the host only while the scene is active: it is detached when
// the scene deactivates, which waits for the driver's last command buffer, and attached again when the
// scene is active. The one exception is the time before the display driver has loaded, when nothing uses
// the layer and a session that found none would stay without a picture (LayerAttachment). The program
// is told that it lost the focus and has it again (WM_ACTIVATEAPP). One that goes on anyway runs at
// the pace that the driver gives it without a layer, and its frames go nowhere until iOS suspends
// the app. Whether iOS refuses the work that DXMT still submits in that time is for
// the device to show: DXMT logs "Device error at frame" and goes on.
internal sealed class GameDisplay
{
    // How often the app asks whether the driver has loaded, from the attach until it has.
    private const double DriverCheckSeconds = 0.25;

    // The refresh rate that the monitor of the game reports when the view is in no window and so has no
    // screen to ask: a plain display's. MonitorRefreshRate logs a line that names it.
    private const double UnknownScreenHertz = 60;

    private readonly Func<RootViewController?> _root;
    private readonly ILog _log;
    private readonly List<NSObject> _observers = [];
    private readonly LayerAttachment _layer;
    private GameGraphics _graphics = GameGraphics.Default;
    private RootViewController? _shownOn;
    private NSTimer? _driverCheck;
    private bool _tookLayer;
    private bool _warnedUnknownRate;

    public GameDisplay(Func<RootViewController?> root, ILog log)
    {
        _root = root;
        _log = log;
        _layer = new LayerAttachment(AttachLayer, HostDisplay.Detach, HostDisplay.DriverLoaded);
    }

    // Raised with a few words when the display could not be attached again, so that a run's record
    // says why its picture stopped.
    public event EventHandler<string>? Failed;

    // Raised with the sentence of the off-main layout counts each time the layer is detached.
    public event EventHandler<string>? OffMainLayoutsCounted;

    // The highest refresh rate of the screen that the game view is on, in Hz, as the screen says it
    // (MaximumFramesPerSecond: 120 on a ProMotion iPhone, 60 on the others), or 0 when the view is in no
    // window and there is no screen to ask. The game view's loop treats a view in no window as one that
    // there is nothing to pace for (game-view-and-overlay.md section 4), and the app does not make a rate
    // up for it either: a frame rate cap of an entry has to divide this rate, and none can be checked
    // against 0, so the session leaves the cap out and says why. The value is what the screen can do. The
    // display link asks for 80 to 120 Hz and takes what Low Power Mode, heat and accessibility settings
    // leave it (section 4), so a rate that the screen reaches only now and then is a device check
    // (session-flow.md section 9).
    public static double RefreshRateOf(RootViewController? root) =>
        root?.GameView.Window?.WindowScene?.Screen is { } screen ? (double)screen.MaximumFramesPerSecond : 0;

    // The size of the game view in the screen's own pixels, of which the monitor at a render scale of 1
    // has the picture's part (Size, PictureArea), or an unknown one when the view is in no window. The view
    // has the app's orientation at the time; DXMT turns the size when the monitor's orientation is the
    // other one (graphics-dxmt.md section 5).
    public static ScreenPixels PixelsOf(RootViewController? root)
    {
        if (root?.GameView is not { Window: not null } view)
        {
            return ScreenPixels.Unknown;
        }

        root.View?.LayoutIfNeeded();
        return ScreenPixels.Of((double)view.Bounds.Width, (double)view.Bounds.Height, (double)view.ContentScaleFactor);
    }

    // Shows the overlay over the game view, with what UIKit draws over it where that is given, and attaches the
    // layer. The graphics settings give the layer the shape and the size of the game's picture, and their render
    // scale makes the monitor that the game sees smaller than that picture (Size). It throws when that fails, and
    // the caller then calls Hide, as after a run.
    public void Show(Control overlay, GameGraphics graphics, UIView? overGame = null)
    {
        var root = _root();
        if (root is null || _shownOn is not null || !root.ShowOverlay(overlay, overGame))
        {
            throw new InvalidOperationException("There is no screen to show the game on.");
        }

        _graphics = graphics;
        _warnedUnknownRate = false;
        _shownOn = root;
        root.SetGameShown(true);

        // The view fills the screen already; this lays it out before its size is read.
        root.View?.LayoutIfNeeded();
        _ = root.GameView.TakeLayer(this, graphics.AspectRatio, graphics.Picture);
        _tookLayer = true;
        try
        {
            _layer.Attach();
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), "Attaching the display failed.", exception);
        }

        root.GameView.SizeChanged += OnSizeChanged;
        root.Replaced += OnReplaced;
        _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.WillDeactivateNotification, OnSceneInactive));
        _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.DidEnterBackgroundNotification, OnSceneInactive));
        _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.DidActivateNotification, OnSceneActive));
        StartDriverCheck();

        // The fork asks for the display once, at the program's first window, so a scene that is not
        // active now keeps the layer attached until the driver has loaded.
        if (root.View?.Window?.WindowScene is { } scene && scene.ActivationState != UISceneActivationState.ForegroundActive)
        {
            HoldForInactiveScene();
        }
    }

    // Detaches the layer and takes the overlay away. Does nothing when nothing is shown.
    public void Hide()
    {
        if (_shownOn is not { } root)
        {
            return;
        }

        Release(root);
        _shownOn = null;
        root.SetGameShown(false);
        root.HideOverlay();
    }

    // Ends every use of the view: the observers, the host's layer and the ownership of it.
    private void Release(RootViewController root)
    {
        root.GameView.SizeChanged -= OnSizeChanged;
        root.Replaced -= OnReplaced;
        foreach (var observer in _observers)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
        }

        _observers.Clear();
        Detach();

        // Another owner may hold the layer, in which case it was never taken here.
        if (_tookLayer)
        {
            _tookLayer = false;
            root.GameView.ReturnLayer(this);
        }
    }

    private void AttachLayer()
    {
        if (_shownOn is { } root)
        {
            var view = root.GameView;
            var layer = view.MetalLayer;

            // Guest threads change the layer (display-driver.md section 6). A delegate or a view's own
            // layer would send their Core Animation work into managed code on a thread of the guest.
            if (layer.Delegate is not null || layer.WeakDelegate is not null)
            {
                throw new InvalidOperationException("The game view's layer has a delegate, so the guest's threads would call managed code.");
            }

            if (layer.Handle == view.Layer.Handle)
            {
                throw new InvalidOperationException("The game view's layer is the view's own backing layer, so the guest's threads would call managed code.");
            }

            HostDisplay.Attach((nint)layer.Handle, Size(root));
        }
    }

    private void Detach()
    {
        StopDriverCheck();
        try
        {
            _layer.Detach();
        }
        catch (HostException exception)
        {
            _log.Write(LogLevel.Warning, nameof(GameDisplay), $"Detaching the display failed with {exception.Status}.");
        }

        ReportOffMainLayouts();
    }

    // Says how often UIKit laid the two views out off the main thread, each time the display is
    // detached (also when the layer was detached already), 0 included
    // (game-view-and-overlay.md section 3). Main thread only, where both counts are read; the counts
    // belong to the screen that holds the views.
    private void ReportOffMainLayouts()
    {
        if (_shownOn is { } root)
        {
            OffMainLayoutsCounted?.Invoke(this, OffMainLayoutLine(root.GameView.OffMainLayoutCount, root.OverlayOffMainLayoutCount));
        }
    }

    // The sentence of the line that the console shows (the console adds its own prefix and time).
    internal static string OffMainLayoutLine(int gameView, int overlay) =>
        FormattableString.Invariant($"The display was laid out off the main thread {gameView} times for the game view and {overlay} times for the overlay.");

    // The size that the host turns into the monitor of the game: the points of the picture at the start, at the
    // scale of the screen's pixels times the title's render scale. The layer stretches the smaller image over
    // the picture, and a touch maps by its place in the picture, so the scale touches neither
    // (display-driver.md section 3). The player may change the size of the picture while the game runs, but some
    // games fail when their resolution changes.
    private HostDisplaySize Size(RootViewController root)
    {
        var view = root.GameView;
        var picture = view.StartFrame;
        return new HostDisplaySize(
            (double)picture.Width,
            (double)picture.Height,
            _graphics.HostScale((double)view.ContentScaleFactor),
            MonitorRefreshRate(root));
    }

    // The rate that the monitor of the game reports: the screen's, or UnknownScreenHertz when the view is
    // in no window. The host takes a rate from 1 to 1000, so the monitor needs one, and the next resize
    // or attach that finds a window gives the real one. The line says what was reported, so that the
    // value is not taken for the screen's. The cap does not use it (RefreshRateOf).
    private double MonitorRefreshRate(RootViewController root)
    {
        var refreshRate = RefreshRateOf(root);
        if (GameGraphics.RateIsKnown(refreshRate))
        {
            return refreshRate;
        }

        // One line per session, not one per Size call.
        if (!_warnedUnknownRate)
        {
            _warnedUnknownRate = true;
            _log.Write(
                LogLevel.Warning,
                nameof(GameDisplay),
                "The game view is in no window, so the monitor of the game is reported at 60 Hz.");
        }

        return UnknownScreenHertz;
    }

    // A change while the layer is detached needs nothing: the next attach reads the size.
    private void OnSizeChanged(object? sender, EventArgs e)
    {
        if (!_layer.IsAttached || _shownOn is not { } root)
        {
            return;
        }

        try
        {
            HostDisplay.Resize(Size(root));
        }
        catch (HostException exception)
        {
            _log.Write(LogLevel.Warning, nameof(GameDisplay), $"Resizing the display failed with {exception.Status}.");
        }
    }

    private void OnSceneInactive(NSNotification notification)
    {
        if (IsOurScene(notification))
        {
            HoldForInactiveScene();
        }
    }

    // Takes the layer back, or keeps it while the driver is still to load; the check then takes it.
    private void HoldForInactiveScene()
    {
        UpdateInactive(_layer.SceneInactive);
        if (_layer.WaitsForDriver)
        {
            _log.Write(LogLevel.Information, nameof(GameDisplay), "The scene is inactive, and the display stays attached until its driver has loaded.");
        }
    }

    private void StartDriverCheck()
    {
        if (_layer.WaitsForDriver && _driverCheck is null)
        {
            _driverCheck = NSTimer.CreateRepeatingScheduledTimer(DriverCheckSeconds, _ =>
            {
                UpdateInactive(_layer.CheckDriver);
                if (!_layer.WaitsForDriver)
                {
                    StopDriverCheck();
                }
            });
        }
    }

    private void UpdateInactive(Action update)
    {
        var attached = _layer.IsAttached;
        try
        {
            update();
        }
        catch (HostException exception)
        {
            StopDriverCheck();
            _log.Write(LogLevel.Warning, nameof(GameDisplay), $"Following the display failed with {exception.Status}.");
        }

        if (attached && !_layer.IsAttached)
        {
            _log.Write(LogLevel.Information, nameof(GameDisplay), "The scene is inactive, so the display is detached.");
            ReportOffMainLayouts();
        }
    }

    private void StopDriverCheck()
    {
        _driverCheck?.Invalidate();
        _driverCheck = null;
    }

    private void OnSceneActive(NSNotification notification)
    {
        if (_shownOn is null || !IsOurScene(notification))
        {
            return;
        }

        var attached = _layer.IsAttached;
        try
        {
            _layer.SceneActive();
        }
        catch (HostException exception)
        {
            _log.Write(LogLevel.Error, nameof(GameDisplay), $"Attaching the display again failed with {exception.Status}.");
            Failed?.Invoke(this, $"attaching the display again failed with {exception.Status}");
            return;
        }

        if (!attached)
        {
            _log.Write(LogLevel.Information, nameof(GameDisplay), "The scene is active, so the display is attached again.");
        }
    }

    // UIKit made a new screen for the scene: the old view's layer goes back. The program goes on
    // without a picture, and Hide still ends the game's time on the old screen.
    private void OnReplaced(object? sender, EventArgs e)
    {
        if (_shownOn is { } root)
        {
            _log.Write(LogLevel.Warning, nameof(GameDisplay), "The screen was replaced, so the display is detached.");
            Release(root);
        }
    }

    private bool IsOurScene(NSNotification notification) =>
        notification.Object is { } scene && _shownOn?.View?.Window?.WindowScene is { } ours && scene.Handle == ours.Handle;
}

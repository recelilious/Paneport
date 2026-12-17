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
// goes on meanwhile, at the pace that the driver gives it without a layer, and its frames go nowhere
// until iOS suspends the app. Whether iOS refuses the work that DXMT still submits in that time is for
// the device to show: DXMT logs "Device error at frame" and goes on.
internal sealed class GameDisplay
{
    // How often the app asks whether the driver has loaded, from the attach until it has.
    private const double DriverCheckSeconds = 0.25;

    private readonly Func<RootViewController?> _root;
    private readonly ILog _log;
    private readonly List<NSObject> _observers = [];
    private readonly LayerAttachment _layer;
    private GameGraphics _graphics = GameGraphics.Default;
    private RootViewController? _shownOn;
    private NSTimer? _driverCheck;
    private bool _tookLayer;

    public GameDisplay(Func<RootViewController?> root, ILog log)
    {
        _root = root;
        _log = log;
        _layer = new LayerAttachment(AttachLayer, HostDisplay.Detach, HostDisplay.DriverLoaded);
    }

    // Raised with a few words when the display could not be attached again, so that a run's record
    // says why its picture stopped.
    public event EventHandler<string>? Failed;

    // The highest refresh rate of the screen that the game view is on, in Hz; 60 before the view has a
    // window. A frame rate cap of an entry has to divide it.
    public static double RefreshRateOf(RootViewController? root)
    {
        var refreshRate = root?.GameView.Window?.WindowScene?.Screen.MaximumFramesPerSecond ?? 60;
        return (double)refreshRate;
    }

    // Shows the overlay over the game view and attaches the layer. The render scale of the graphics
    // settings makes the monitor that the game sees smaller than the screen (Size). It throws when that
    // fails, and the caller then calls Hide, as after a run.
    public void Show(Control overlay, GameGraphics graphics)
    {
        var root = _root();
        if (root is null || _shownOn is not null || !root.ShowOverlay(overlay))
        {
            throw new InvalidOperationException("There is no screen to show the game on.");
        }

        _graphics = graphics;
        _shownOn = root;
        root.SetGameShown(true);

        // The view fills the screen already; this lays it out before its size is read.
        root.View?.LayoutIfNeeded();
        _ = root.GameView.TakeLayer(this);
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
            HostDisplay.Attach((nint)root.GameView.MetalLayer.Handle, Size(root));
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
    }

    // The size that the host turns into the monitor of the game: the view's points, at the scale of the
    // screen's pixels times the title's render scale. The layer stretches the smaller picture over the
    // view, and a touch maps by its place in the view, so the scale touches neither (display-driver.md
    // section 3).
    private HostDisplaySize Size(RootViewController root)
    {
        var view = root.GameView;
        var bounds = view.Bounds;
        return new HostDisplaySize(
            (double)bounds.Width,
            (double)bounds.Height,
            _graphics.HostScale((double)view.ContentScaleFactor),
            RefreshRateOf(root));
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

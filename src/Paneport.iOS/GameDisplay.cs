// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Foundation;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Interop;
using UIKit;

namespace Paneport.IOS;

// The app's side of the display path (docs/design/display-driver.md section 4): it shows the game view
// under an overlay, owns the view's layer for the time of a session and hands it to the host. The game
// screen and the console of the device test flavor both use it. Main thread only. Not yet verified on device.
//
// In the background. The layer belongs to the host only while the scene is active: it is detached when
// the scene deactivates and attached again when the scene is active, which waits for the driver's last
// command buffer. The program goes on meanwhile, at the pace that the driver gives it without a
// layer, and its frames go nowhere until iOS suspends the app. Whether iOS refuses the work that DXMT
// still submits in that time is for the device to show: DXMT logs "Device error at frame" and goes on.
internal sealed class GameDisplay
{
    private readonly Func<RootViewController?> _root;
    private readonly ILog _log;
    private readonly List<NSObject> _observers = [];
    private RootViewController? _shownOn;
    private bool _attached;
    private bool _tookLayer;

    public GameDisplay(Func<RootViewController?> root, ILog log)
    {
        _root = root;
        _log = log;
    }

    // Shows the overlay over the game view and attaches the layer. It throws when that fails, and the
    // caller then calls Hide, as after a run.
    public void Show(Control overlay)
    {
        var root = _root();
        if (root is null || _shownOn is not null || !root.ShowOverlay(overlay))
        {
            throw new InvalidOperationException("There is no screen to show the game on.");
        }

        _shownOn = root;
        root.SetGameShown(true);

        // The view fills the screen already; this lays it out before its size is read.
        root.View?.LayoutIfNeeded();
        var layer = root.GameView.TakeLayer(this);
        _tookLayer = true;
        try
        {
            HostDisplay.Attach((nint)layer.Handle, Size(root));
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), "Attaching the display failed.", exception);
        }

        _attached = true;
        root.GameView.SizeChanged += OnSizeChanged;
        root.Replaced += OnReplaced;
        _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.WillDeactivateNotification, OnSceneInactive));
        _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.DidEnterBackgroundNotification, OnSceneInactive));
        _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.DidActivateNotification, OnSceneActive));

        // A session takes the display driver only when a display was attached before it started, and the
        // host keeps the size after a detach, so a scene that is not active still attaches once.
        if (root.View?.Window?.WindowScene is { } scene && scene.ActivationState != UISceneActivationState.ForegroundActive)
        {
            Detach();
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

    private void Detach()
    {
        if (!_attached)
        {
            return;
        }

        _attached = false;
        try
        {
            HostDisplay.Detach();
        }
        catch (HostException exception)
        {
            _log.Write(LogLevel.Warning, nameof(GameDisplay), $"Detaching the display failed with {exception.Status}.");
        }
    }

    private static HostDisplaySize Size(RootViewController root)
    {
        var view = root.GameView;
        var bounds = view.Bounds;
        var refreshRate = view.Window?.WindowScene?.Screen.MaximumFramesPerSecond ?? 60;
        return new HostDisplaySize((double)bounds.Width, (double)bounds.Height, (double)view.ContentScaleFactor, (double)refreshRate);
    }

    // A change while the layer is detached needs nothing: the next attach reads the size.
    private void OnSizeChanged(object? sender, EventArgs e)
    {
        if (!_attached || _shownOn is not { } root)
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
        if (_attached && IsOurScene(notification))
        {
            Detach();
            _log.Write(LogLevel.Information, nameof(GameDisplay), "The scene is inactive, so the display is detached.");
        }
    }

    private void OnSceneActive(NSNotification notification)
    {
        if (_attached || _shownOn is not { } root || !IsOurScene(notification))
        {
            return;
        }

        try
        {
            HostDisplay.Attach((nint)root.GameView.MetalLayer.Handle, Size(root));
            _attached = true;
            _log.Write(LogLevel.Information, nameof(GameDisplay), "The scene is active, so the display is attached again.");
        }
        catch (HostException exception)
        {
            _log.Write(LogLevel.Error, nameof(GameDisplay), $"Attaching the display again failed with {exception.Status}.");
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

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Foundation;
using Paneport.Core.Display;
using Paneport.Core.Logging;
using Paneport.Core.Texts;
using Paneport.UI.Views;
using UIKit;

namespace Paneport.IOS;

// The root view controller (ios-app-head.md section 2, game-view-and-overlay.md section 2): a
// full-screen GameView, hidden while the shell shows, under one full-screen OverlayView whose
// content is a ScreenView with the shell or an overlay. Avalonia has no API for an app-supplied
// root view controller, and its maintainers advise hosting AvaloniaView in one's own
// (avalonia_ui_layer.md section 2.1). The shell's content keeps out of the safe area, which the
// controller tracks, while the views themselves fill the screen. When the native host did not
// start, or the shell's view cannot be built, a label shows the message instead of the shell, since
// a device without a Mac shows no console (D1).
internal sealed class RootViewController : UIViewController
{
    private readonly AppComposition _composition;
    private ScreenView? _screen;
    private OverlayView? _overlayView;
    private RenderLoop? _renderLoop;
    private bool _shellViewFailed;
    private bool _gameShown;
    private bool _landscapeOnly;
    private IDisposable? _gameAwake;
    private bool _pointerLockWanted;
    private NSObject? _pointerLockObserver;

    public RootViewController(AppComposition composition)
    {
        _composition = composition;
        GameView = new GameView { Reporter = TouchReporter };
    }

    // The game view, which a render loop draws into.
    public GameView GameView { get; }

    // One reporter for both views; a page sets its Observer.
    public TouchReporter TouchReporter { get; } = new();

    public FrameStatistics FrameStatistics { get; } = new();

    // The render loop of the game view, made on first use so that a launch creates no Metal object.
    public RenderLoop RenderLoop => _renderLoop ??= new RenderLoop(GameView, FrameStatistics, _composition.Log);

    // The layouts of the overlay view off the main thread, 0 while there is none (OverlayView).
    public int OverlayOffMainLayoutCount => _overlayView?.OffMainLayoutCount ?? 0;

    public bool IsOverlayShown => _screen?.IsOverlayShown ?? false;

    // The safe area in points, for overlays; the shell takes it as padding.
    public Thickness SafeAreaInsets { get; private set; }

    // True once a controller of a newer scene connection took over AppComposition.Screen.
    public bool IsReplaced { get; private set; }

    public event EventHandler? SafeAreaChanged;

    // Raised once when a newer controller replaces this one, so that a running gate page stops its
    // run on this screen. The render loop is already detached then.
    public event EventHandler? Replaced;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        if (View is not { } view)
        {
            return;
        }

        view.BackgroundColor = UIColor.Black;

        // The pointer lock is a request that iOS may withdraw, and it grants it to an active scene only,
        // so the controller asks again when the lock state changes and when the scene becomes active
        // (docs/design/input.md section 7).
        _pointerLockObserver = NSNotificationCenter.DefaultCenter.AddObserver(UIPointerLockState.DidChangeNotification, OnPointerLockChanged);
        _composition.Lifecycle.Activated += OnSceneActivated;

        GameView.Frame = view.Bounds;
        GameView.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        view.AddSubview(GameView);

        var previous = _composition.Screen;
        _composition.Screen = this;
        if (previous is not null && !ReferenceEquals(previous, this))
        {
            previous.MarkReplaced();
        }

        if (_composition.Shell is not { } shell)
        {
            AddFailureMessage(view, _composition.FailureMessage ?? StartTexts.CannotStart);
            return;
        }

        try
        {
            _screen = new ScreenView(new MainView { DataContext = shell });
            _overlayView = new OverlayView
            {
                Frame = view.Bounds,
                AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
                Content = _screen,
                Reporter = TouchReporter,
            };
            view.AddSubview(_overlayView);
            GameView.Hidden = true;
            UpdateSafeArea();
        }
        catch (Exception exception)
        {
            // Building the views is the first use of Avalonia's platform without its delegates. A
            // failure shows on screen, as a failed composition does, and nothing starts. Only the
            // type is logged; the message can hold a path.
            _overlayView?.RemoveFromSuperview();
            _overlayView = null;
            _screen = null;
            GameView.Hidden = false;
            _shellViewFailed = true;
            var type = exception.GetType().Name;
            _composition.Log.Write(LogLevel.Error, nameof(RootViewController), $"Building the shell's view failed with {type}.");
            AddFailureMessage(view, StartTexts.CouldNotStart(type));
        }
    }

    // The run starts once the shell's view is on screen, so that the first load runs on the UI
    // thread with Avalonia's synchronization context in place, and the memory timeline starts with
    // it. AppStart starts it once per process: a controller of a scene that iOS connected again
    // starts nothing.
    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        if (!_shellViewFailed)
        {
            _composition.Start?.TryStart();
        }
    }

    public override void ViewSafeAreaInsetsDidChange()
    {
        base.ViewSafeAreaInsetsDidChange();
        UpdateSafeArea();
    }

    // The shell fills the screen, as a game's view does.
    public override bool PrefersStatusBarHidden() => true;

    // Info.plist's orientations, and landscape only while a game is prepared and shows (SetLandscapeOnly).
    // The views are subviews of this controller's view, so UIKit asks no controller of Avalonia's.
    public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations() =>
        _landscapeOnly ? UIInterfaceOrientationMask.Landscape : UIInterfaceOrientationMask.AllButUpsideDown;

    // While a game shows, a first swipe from an edge goes to the game rather than to the system, the
    // home indicator hides, and the screen does not turn itself off (docs/design/session-flow.md
    // section 5).
    public override bool PrefersHomeIndicatorAutoHidden => _gameShown;

    public override UIRectEdge PreferredScreenEdgesDeferringSystemGestures => _gameShown ? UIRectEdge.All : UIRectEdge.None;

    // A game that shows with a mouse connected wants the pointer locked, so that the mouse turns the
    // view without reaching an edge; the input layer says when, and not while the menu is open
    // (docs/design/input.md section 7). iOS grants the lock only to a full-screen scene in front, and
    // motion reaches the game with or without it.
    public override bool PrefersPointerLocked => _gameShown && _pointerLockWanted;

    public void SetPointerLockWanted(bool wanted)
    {
        if (wanted == _pointerLockWanted)
        {
            return;
        }

        _pointerLockWanted = wanted;
        SetNeedsUpdateOfPrefersPointerLocked();
    }

    // Allows landscape only and asks iOS to turn the scene, or allows the orientations of Info.plist again
    // (docs/design/session-flow.md section 4.1). iOS chooses from the orientations that are both asked for
    // and supported, so it hears of the supported ones first. It may refuse, and says so in the handler, so
    // a repeated call for landscape makes the request again.
    public void SetLandscapeOnly(bool wanted)
    {
        if (wanted != _landscapeOnly)
        {
            _landscapeOnly = wanted;
            SetNeedsUpdateOfSupportedInterfaceOrientations();
        }

        if (wanted && View?.Window?.WindowScene is { } scene)
        {
            using var landscape = new UIWindowSceneGeometryPreferencesIOS(UIInterfaceOrientationMask.Landscape);
            scene.RequestGeometryUpdate(landscape, OnLandscapeRefused);
        }
    }

    public void SetGameShown(bool shown)
    {
        _gameShown = shown;
        SetNeedsUpdateOfPrefersPointerLocked();
        if (shown)
        {
            _gameAwake ??= ScreenAwake.Shared.Hold();
        }
        else
        {
            _gameAwake?.Dispose();
            _gameAwake = null;
        }

        SetNeedsUpdateOfHomeIndicatorAutoHidden();
        SetNeedsUpdateOfScreenEdgesDeferringSystemGestures();
    }

    // Shows an overlay over the game view, which becomes visible. The shell goes away until
    // HideOverlay. Returns false when there is no shell screen to host it.
    public bool ShowOverlay(Control overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        if (_screen is null)
        {
            return false;
        }

        _screen.Overlay = overlay;
        GameView.Hidden = false;
        return true;
    }

    // Removes the overlay and shows the shell, and hides the game view.
    public void HideOverlay()
    {
        if (_screen is null)
        {
            return;
        }

        _screen.Overlay = null;
        GameView.Hidden = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopFollowingThePointerLock();
        }

        base.Dispose(disposing);
    }

    // The observer and the subscription keep the controller alive, so a replaced one ends them too.
    private void StopFollowingThePointerLock()
    {
        if (_pointerLockObserver is { } observer)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
            _pointerLockObserver = null;
        }

        _composition.Lifecycle.Activated -= OnSceneActivated;
    }

    private void OnLandscapeRefused(NSError error) => _composition.Log.Write(
        LogLevel.Warning, nameof(RootViewController), $"iOS refused to turn to landscape ({error.Domain} {error.Code}).");

    private void OnPointerLockChanged(NSNotification notification) => AskForPointerLock();

    private void OnSceneActivated(object? sender, EventArgs e) => AskForPointerLock();

    private void AskForPointerLock()
    {
        if (_gameShown && _pointerLockWanted && !IsReplaced)
        {
            SetNeedsUpdateOfPrefersPointerLocked();
        }
    }

    private void MarkReplaced()
    {
        if (IsReplaced)
        {
            return;
        }

        IsReplaced = true;
        StopFollowingThePointerLock();
        try
        {
            _renderLoop?.Detach();
        }
        catch (Exception exception)
        {
            _composition.Log.Write(LogLevel.Error, nameof(RootViewController), $"Detaching the render loop failed with {exception.GetType().Name}.");
        }

        Replaced?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateSafeArea()
    {
        if (View is not { } view)
        {
            return;
        }

        var insets = view.SafeAreaInsets;
        var thickness = new Thickness(insets.Left, insets.Top, insets.Right, insets.Bottom);
        if (thickness == SafeAreaInsets)
        {
            return;
        }

        SafeAreaInsets = thickness;
        if (_screen is not null)
        {
            _screen.SafeArea = thickness;
        }

        SafeAreaChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void AddFailureMessage(UIView view, string message)
    {
        var label = new UILabel
        {
            Text = message,
            TextColor = UIColor.White,
            Lines = 0,
            TextAlignment = UITextAlignment.Center,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        view.AddSubview(label);
        NSLayoutConstraint.ActivateConstraints(
        [
            label.CenterYAnchor.ConstraintEqualTo(view.CenterYAnchor),
            label.LeadingAnchor.ConstraintEqualTo(view.SafeAreaLayoutGuide.LeadingAnchor, 24),
            label.TrailingAnchor.ConstraintEqualTo(view.SafeAreaLayoutGuide.TrailingAnchor, -24),
        ]);
    }
}

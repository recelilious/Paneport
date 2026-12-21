// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using Foundation;
using UIKit;

namespace Paneport.IOS;

// The game view: a full-screen view under the Avalonia view of the shell, which holds one stock
// CAMetalLayer as a sublayer of its own plain backing layer (game-view-and-overlay.md sections 2, 3
// and 7). Nothing draws into it until an owner takes the layer. The view owns its side: the frame, the
// scale and the events for a changed size; it never touches the layer's drawables. The hosted layer has
// no delegate and is not the view's backing layer: the Wine fork's display driver changes it from
// guest threads, and a managed delegate or a managed view behind it would attach those threads to
// the app's runtime (C-0005 section 4).
internal sealed class GameView : UIView
{
    private readonly CAMetalLayer _hosted = new();
    private object? _owner;
    private int _offMainLayouts;
    private (int Width, int Height) _reportedSize;

    public GameView()
    {
        Opaque = true;
        BackgroundColor = UIColor.Black;
        Layer.Opaque = true;

        // A stock layer with no delegate. UIKit makes a view the delegate of its backing layer, and a
        // managed view is a registered type that a thread from the guest would attach to the runtime.
        _hosted.Opaque = true;
        Layer.AddSublayer(_hosted);
        MultipleTouchEnabled = true;
    }

    // Raised when the size in pixels changes: layout, rotation, a new scale.
    public event EventHandler? SizeChanged;

    // Raised when Hidden changes or the view moves to or from a window.
    public event EventHandler? VisibilityChanged;

    // Where the touches go (game-view-and-overlay.md section 7); null reports nothing.
    public TouchReporter? Reporter { get; set; }

    public override bool Hidden
    {
        get => base.Hidden;
        set
        {
            var changed = base.Hidden != value;
            base.Hidden = value;
            if (changed)
            {
                VisibilityChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    // The layer that the owners draw into: a sublayer of the backing layer, without a delegate.
    public CAMetalLayer MetalLayer => _hosted;

    // How many times UIKit laid this view out on a thread that is not the main thread. The simulator
    // walk requires 0 (tests/device/HostedLayerCheck.cs).
    public int OffMainLayoutCount => Volatile.Read(ref _offMainLayouts);

    // The size in whole pixels: the bounds times the scale.
    public (int Width, int Height) PixelSize
    {
        get
        {
            var scale = (double)ContentScaleFactor;
            var bounds = Bounds;
            return ((int)Math.Round((double)bounds.Width * scale), (int)Math.Round((double)bounds.Height * scale));
        }
    }

    // Gives the layer to one owner at a time (section 3). Taking it again as the same owner is
    // allowed. Runs on the main thread.
    public CAMetalLayer TakeLayer(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (_owner is not null && !ReferenceEquals(_owner, owner))
        {
            throw new InvalidOperationException("The game view's layer has another owner.");
        }

        _owner = owner;
        return MetalLayer;
    }

    public void ReturnLayer(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (!ReferenceEquals(_owner, owner))
        {
            throw new InvalidOperationException("The layer does not belong to this owner.");
        }

        _owner = null;
    }

    public override void MovedToWindow()
    {
        base.MovedToWindow();

        // An explicit scale from the screen of the window's scene, so that the pixel size does not
        // depend on a default; the trait collection is the fallback.
        double scale = 0;
        if (Window?.WindowScene?.Screen is { } screen)
        {
            scale = screen.Scale;
        }

        if (scale <= 0)
        {
            scale = TraitCollection.DisplayScale;
        }

        if (scale > 0)
        {
            ContentScaleFactor = (nfloat)scale;
        }

        SyncLayer();
        VisibilityChanged?.Invoke(this, EventArgs.Empty);
        ReportSize();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (!NSThread.IsMain)
        {
            _ = Interlocked.Increment(ref _offMainLayouts);
            return;
        }

        SyncLayer();
        ReportSize();
    }

    // The overrides report and call no base implementation, which would forward the touch up the
    // responder chain (section 7).
    public override void TouchesBegan(NSSet touches, UIEvent? evt) => Report(touches, evt);

    public override void TouchesMoved(NSSet touches, UIEvent? evt) => Report(touches, evt);

    public override void TouchesEnded(NSSet touches, UIEvent? evt) => Report(touches, evt);

    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => Report(touches, evt);

    private void Report(NSSet touches, UIEvent? evt) =>
        Reporter?.Report(touches, evt, Core.Input.TouchOwner.GameView, Superview ?? this, null);

    // Keeps the hosted layer over the whole view, at the view's scale, without an animation. Main thread.
    private void SyncLayer()
    {
        var bounds = Bounds;
        var scale = (double)ContentScaleFactor;
        if (_hosted.Frame.Equals(bounds) && _hosted.ContentsScale == scale)
        {
            return;
        }

        CATransaction.Begin();
        CATransaction.DisableActions = true;
        _hosted.Frame = bounds;
        _hosted.ContentsScale = (nfloat)scale;
        CATransaction.Commit();
    }

    private void ReportSize()
    {
        var size = PixelSize;
        if (size != _reportedSize)
        {
            _reportedSize = size;
            SizeChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

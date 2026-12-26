// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Compat;
using Paneport.Core.Sessions;
using UIKit;

namespace Paneport.IOS;

// The game view: a full-screen view under the Avalonia view of the overlay, which holds one stock
// CAMetalLayer as a sublayer of its own plain backing layer (game-view-and-overlay.md sections 2, 3
// and 7). Nothing draws into it until an owner takes the layer. The view owns its side: the frame, the
// scale and the events for a changed size; it never touches the layer's drawables. The frame is the
// whole view or, for a game whose picture has another shape, the picture in the middle of it, with the
// view's black beside it. The hosted layer has no delegate and is not the view's backing layer: the Wine
// fork's display driver changes it from guest threads, and a managed delegate or a managed view behind
// it would attach those threads to Mono (C-0005 section 4).
internal sealed class GameView : UIView
{
    private readonly CAMetalLayer _hosted = new();
    private object? _owner;
    private AspectRatio _shape;
    private int _offMainLayouts;
    private (int Width, int Height) _reportedSize;

    public GameView()
    {
        Opaque = true;
        BackgroundColor = UIColor.Black;
        Layer.Opaque = true;

        // A stock layer with no delegate. UIKit makes a view the delegate of its backing layer, and a
        // managed view is a registered type that a thread from the guest would attach to Mono.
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

    // Where the picture of the owner's shape stands in the view, in points: the whole view for the shape
    // of the screen. The layer lies there, a touch counts from there, and the monitor of the game has its
    // size.
    public CGRect PictureFrame
    {
        get
        {
            var bounds = Bounds;
            if (_shape == AspectRatio.Screen)
            {
                return bounds;
            }

            // Cut in whole pixels, as MetalFX's target is (PictureArea), so that neither is scaled again.
            var scale = (double)ContentScaleFactor;
            var pixels = ScreenPixels.Of((double)bounds.Width, (double)bounds.Height, scale);
            if (!pixels.IsKnown)
            {
                return bounds;
            }

            var area = PictureArea.Fit(pixels, _shape);
            return new CGRect(
                (nfloat)((double)bounds.X + (area.X / scale)),
                (nfloat)((double)bounds.Y + (area.Y / scale)),
                (nfloat)(area.Width / scale),
                (nfloat)(area.Height / scale));
        }
    }

    // Whether two frames are the same on the screen. A third of a point does not survive the layer's own
    // arithmetic to the last bit, so they may differ by a small part of a pixel.
    public static bool SameFrame(CGRect one, CGRect other, double scale)
    {
        var slack = 0.01 / scale;
        return Math.Abs((double)(one.X - other.X)) <= slack
            && Math.Abs((double)(one.Y - other.Y)) <= slack
            && Math.Abs((double)(one.Width - other.Width)) <= slack
            && Math.Abs((double)(one.Height - other.Height)) <= slack;
    }

    // Gives the layer to one owner at a time (section 3). Taking it again as the same owner is
    // allowed. A game's display names the shape of its picture; every other owner draws over the whole
    // view. Runs on the main thread.
    public CAMetalLayer TakeLayer(object owner, AspectRatio shape = AspectRatio.Screen)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (_owner is not null && !ReferenceEquals(_owner, owner))
        {
            throw new InvalidOperationException("The game view's layer has another owner.");
        }

        _owner = owner;
        _shape = shape;
        SyncLayer();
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
        _shape = AspectRatio.Screen;
        SyncLayer();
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

    // Keeps the hosted layer over the picture, at the view's scale, without an animation. Main thread.
    private void SyncLayer()
    {
        var frame = PictureFrame;
        var scale = (double)ContentScaleFactor;
        if (SameFrame(_hosted.Frame, frame, scale) && _hosted.ContentsScale == scale)
        {
            return;
        }

        CATransaction.Begin();
        CATransaction.DisableActions = true;
        _hosted.Frame = frame;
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

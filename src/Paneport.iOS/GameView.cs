// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Paneport.IOS;

// The game view: a full-screen view backed by a CAMetalLayer, under the Avalonia view of the shell
// (game-view-and-overlay.md sections 2, 3 and 7). Nothing draws into it until an owner takes the
// layer. The view owns its side: the frame, the scale and the events for a changed size; it never
// touches the layer's drawables.
internal sealed class GameView : UIView
{
    private object? _owner;
    private (int Width, int Height) _reportedSize;

    public GameView()
    {
        Opaque = true;
        BackgroundColor = UIColor.Black;
        Layer.Opaque = true;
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

    // UIKit asks the class for its layer's class, so the view's layer is a CAMetalLayer.
    [Export("layerClass")]
    public static Class LayerClass() => new(typeof(CAMetalLayer));

    public CAMetalLayer MetalLayer => (CAMetalLayer)Layer;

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

        VisibilityChanged?.Invoke(this, EventArgs.Empty);
        ReportSize();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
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

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.iOS;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Input;
using Paneport.UI.Input;
using UIKit;

namespace Paneport.IOS;

// The transparent Avalonia view over the game view (game-view-and-overlay.md sections 4, 6 and 7).
// It claims a touch only where the pass-through rule says so, and reports every touch it gets.
internal sealed class OverlayView : AvaloniaView
{
    private readonly Func<CGPoint, bool> _belongsToGameView;
    private int _offMainLayouts;

    public OverlayView()
    {
        MultipleTouchEnabled = true;
        _belongsToGameView = point => !Keeps(ToOwn(point));

        // Avalonia leaves the color space of its layer unset; the game view's layer is sRGB, so both
        // are converted alike.
        if (Layer is CAMetalLayer metal && DisplayColorSpace.Srgb is { } srgb)
        {
            metal.ColorSpace = srgb;
        }
    }

    public TouchReporter? Reporter { get; set; }

    // How many times UIKit laid this view out on a thread that is not the main thread: the witness
    // that GameView has too. A flagged layout on a guest thread would reach this view's managed
    // layout, so the console line of the display reports it (GameDisplay.OffMainLayoutLine).
    public int OffMainLayoutCount => Volatile.Read(ref _offMainLayouts);

    // A layout pass off the main thread is counted and goes no further: base is Avalonia's managed
    // layout, which must not run on a thread of the guest (C-0005 section 4). The main thread's pass
    // is the one that Avalonia does as before, and a skipped pass is asked for again there.
    public override void LayoutSubviews()
    {
        if (!NSThread.IsMain)
        {
            _ = Interlocked.Increment(ref _offMainLayouts);

            // The skipped pass is asked for again on the main thread, so that no layout is lost.
            NSOperationQueue.MainQueue.AddOperation(SetNeedsLayout);
            return;
        }

        base.LayoutSubviews();
    }

    public override bool PointInside(CGPoint point, UIEvent? uievent) =>
        Keeps(point) && base.PointInside(point, uievent);

    public override UIView? HitTest(CGPoint point, UIEvent? uievent) =>
        Keeps(point) ? base.HitTest(point, uievent) : null;

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        Report(touches, evt);
        base.TouchesBegan(touches, evt);
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        Report(touches, evt);
        base.TouchesMoved(touches, evt);
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        Report(touches, evt);
        base.TouchesEnded(touches, evt);
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        Report(touches, evt);
        base.TouchesCancelled(touches, evt);
    }

    // Before the content has a TopLevel the overlay keeps nothing.
    private bool Keeps(CGPoint point) =>
        TopLevel.GetTopLevel(Content) is { } root && TouchPassThrough.Keeps(root, new Point((double)point.X, (double)point.Y));

    // The reported point is in the root view's coordinates; the overlay fills it from the origin.
    private CGPoint ToOwn(CGPoint point) => Superview is { } root ? ConvertPointFromView(point, root) : point;

    private void Report(NSSet touches, UIEvent? evt) =>
        Reporter?.Report(touches, evt, TouchOwner.Overlay, Superview ?? this, _belongsToGameView);
}

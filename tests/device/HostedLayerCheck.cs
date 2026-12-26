// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;
using Paneport.Core.Compat;
using Paneport.IOS;
using UIKit;

namespace Paneport.DeviceTest;

// The simulator walk's check of the game view's hosted layer (game-view-and-overlay.md section 3). The
// Wine fork's display driver changed that layer from the guest's threads until 2026-12-19, and changes
// it only on the main thread since (display-driver.md section 6). The layer keeps the rule as a second
// guard: it must have no managed delegate, and no managed view may sit behind it. Core Animation would
// otherwise call the managed view on a thread that Mono does not know, if a guest thread ever commits
// again, and attaching it aborts on the guest's stack (L4 step 8, C-0005 section 4). The check runs
// on the main thread, costs well under a second and fails with the name of the check and its numbers.
// Two lines are information only: whether a commit from another thread lays out an unrelated view
// that needs layout, and whether it lays out the game view through its own backing layer. The first
// is a risk that this layer cannot remove, since Core Animation decides it; the second shows the path
// that the hosted layer closes.
internal static class HostedLayerCheck
{
    private static readonly TimeSpan s_replayLimit = TimeSpan.FromSeconds(3);

    // The failure, or null. The line for the walk's output goes to print.
    public static string? Run(RootViewController root, Action<string> print)
    {
        if (!NSThread.IsMain)
        {
            return "the check must run on the main thread";
        }

        var view = root.GameView;
        view.SetNeedsLayout();
        view.LayoutIfNeeded();
        var hosted = view.MetalLayer;

        if (hosted.Delegate is not null || hosted.WeakDelegate is not null)
        {
            return $"delegate: the hosted layer has a delegate (Delegate set: {hosted.Delegate is not null}, WeakDelegate set: {hosted.WeakDelegate is not null})";
        }

        if (hosted.SuperLayer is not { } superLayer || superLayer.Handle != view.Layer.Handle)
        {
            return "superlayer: the hosted layer is not a sublayer of the game view's backing layer";
        }

        if (view.Layer is CAMetalLayer)
        {
            return "backing layer: the game view's own layer is a CAMetalLayer, which the guest's threads would change";
        }

        var scale = (double)view.ContentScaleFactor;
        if (!GameView.SameFrame(hosted.Frame, view.Bounds, scale))
        {
            return $"frame: the hosted layer's frame {hosted.Frame} differs from the view's bounds {view.Bounds}";
        }

        var layerScale = (double)hosted.ContentsScale;
        if (layerScale != scale)
        {
            return $"scale: the hosted layer's contents scale {layerScale} differs from the view's scale {scale}";
        }

        // Nothing in the window may need layout when the other thread commits, or the replay would lay
        // out views (Avalonia's among them) off the main thread for reasons of its own.
        SettleLayout(root, view);
        if (ReplayOffMain(hosted, view) is { } replay)
        {
            return $"off-main replay on the hosted layer: {replay}";
        }

        if (view.OffMainLayoutCount != 0)
        {
            return $"off-main layout: the game view was laid out {view.OffMainLayoutCount} times off the main thread by the replay on the hosted layer";
        }

        if (RunUnrelatedViewCase(root, hosted, view, print) is { } unrelated)
        {
            return unrelated;
        }

        if (RunShapedPictureCase(root, hosted, view) is { } shaped)
        {
            return shaped;
        }

        // Informational: the same sequence on the backing layer, whose delegate is the game view. It shows
        // in the CI log whether layout does follow a commit from another thread.
        SettleLayout(root, view);
        var before = view.OffMainLayoutCount;
        var backing = ReplayOffMain(view.Layer, view);
        view.LayoutIfNeeded();
        print($"hosted layer: informational: a replay on the backing layer laid the game view out {view.OffMainLayoutCount - before} times off the main thread{(backing is null ? string.Empty : $" (replay: {backing})")}");
        print($"hosted layer: ok, no delegate, sublayer of a plain layer, frame {hosted.Frame}, scale {scale}, no off-main layout");
        return null;
    }

    // A view that needs layout, then the sequence that the driver ran before 2026-12-19 on another thread
    // while the main thread does not turn the run loop. The game view must not be laid out on the other
    // thread. Whether the unrelated view is laid out there is Core Animation's choice, not the hosted
    // layer's, so that count is printed as information: a count above 0 means that a commit on a guest
    // thread can reach any managed view that needs layout at that moment, which is why the driver's
    // transactions moved to the main thread.
    private static string? RunUnrelatedViewCase(RootViewController root, CAMetalLayer hosted, GameView view, Action<string> print)
    {
        if (root.View is not { } host)
        {
            return "unrelated view: the root view controller has no view";
        }

        var probe = new LayoutProbe { Frame = new CGRect(0, 0, 1, 1) };
        host.AddSubview(probe);
        try
        {
            SettleLayout(root, view);
            probe.Reset();
            probe.SetNeedsLayout();
            var before = view.OffMainLayoutCount;
            if (ReplayOffMain(hosted, view) is { } replay)
            {
                return $"unrelated view: the replay failed: {replay}";
            }

            var offMain = probe.OffMainLayouts;
            if (view.OffMainLayoutCount != before)
            {
                return $"unrelated view: the game view was laid out {view.OffMainLayoutCount - before} times off the main thread (the probe {offMain} times)";
            }

            print($"hosted layer: informational: a commit from another thread laid out an unrelated view that needed layout {offMain} times off the main thread");
            probe.LayoutIfNeeded();
            return null;
        }
        finally
        {
            probe.RemoveFromSuperview();
        }
    }

    // A game whose picture has another shape (S8.4.7): the layer lies over a 16:9 picture in the middle
    // of the view, on whole pixels and at the view's scale, a commit from another thread still lays out
    // nothing, and the returned layer covers the view again. The simulator's screen may be upright, which
    // puts the bars above and below.
    private static string? RunShapedPictureCase(RootViewController root, CAMetalLayer hosted, GameView view)
    {
        var scale = (double)view.ContentScaleFactor;
        var owner = new object();
        _ = view.TakeLayer(owner, AspectRatio.Ratio16x9);
        try
        {
            SettleLayout(root, view);
            var frame = hosted.Frame;
            var bounds = view.Bounds;
            var left = (double)(frame.X - bounds.X) * scale;
            var top = (double)(frame.Y - bounds.Y) * scale;
            var width = (double)frame.Width * scale;
            var height = (double)frame.Height * scale;
            var right = ((double)bounds.Width * scale) - left - width;
            var bottom = ((double)bounds.Height * scale) - top - height;

            // The bars of the two sides differ by one pixel at most, and the shape is off by less than a
            // pixel of the shortened side.
            if (!GameView.SameFrame(frame, view.PictureFrame, scale)
                || new[] { left, top, width, height }.Any(value => Math.Abs(value - Math.Round(value)) > 0.01)
                || Math.Abs(left - right) > 1.01
                || Math.Abs(top - bottom) > 1.01
                || Math.Abs((width * 9) - (height * 16)) > 16.5
                || (double)hosted.ContentsScale != scale)
            {
                return $"16:9 picture: the hosted layer's frame {frame} at scale {hosted.ContentsScale} is not a picture of that shape in the middle of the view's bounds {bounds}";
            }

            var before = view.OffMainLayoutCount;
            if (ReplayOffMain(hosted, view) is { } replay)
            {
                return $"16:9 picture: the replay failed: {replay}";
            }

            if (view.OffMainLayoutCount != before)
            {
                return $"16:9 picture: the game view was laid out {view.OffMainLayoutCount - before} times off the main thread";
            }
        }
        finally
        {
            view.ReturnLayer(owner);
        }

        return GameView.SameFrame(hosted.Frame, view.Bounds, scale)
            ? null
            : $"16:9 picture: after the layer was returned its frame {hosted.Frame} differs from the view's bounds {view.Bounds}";
    }

    // Lays out everything in the window that needs it, on the main thread.
    private static void SettleLayout(RootViewController root, GameView view)
    {
        if (view.Window is { } window)
        {
            window.LayoutIfNeeded();
        }
        else
        {
            root.View?.LayoutIfNeeded();
        }

        view.LayoutIfNeeded();
    }

    // The driver's sequence of calls from before 2026-12-19 on a thread of its own: a transaction with
    // actions off that adds a layer, one that sets the properties of a metal layer, the next drawable,
    // and the layer's removal.
    // The main thread waits and runs nothing meanwhile. Returns the failure, or null.
    private static string? ReplayOffMain(CALayer layer, GameView view)
    {
        var size = view.PixelSize;
        var drawableSize = new CGSize(Math.Max(1, size.Width), Math.Max(1, size.Height));
        var framebufferOnly = layer is CAMetalLayer metalBefore ? metalBefore.FramebufferOnly : true;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var pool = new NSAutoreleasePool();
                var extra = new CALayer();
                CATransaction.Begin();
                CATransaction.DisableActions = true;
                layer.AddSublayer(extra);
                CATransaction.Commit();

                if (layer is CAMetalLayer metal)
                {
                    var device = MTLDevice.SystemDefault;
                    CATransaction.Begin();
                    CATransaction.DisableActions = true;
                    if (device is not null)
                    {
                        metal.Device = device;
                    }

                    metal.PixelFormat = MTLPixelFormat.BGRA8Unorm;
                    if (DisplayColorSpace.Srgb is { } srgb)
                    {
                        metal.ColorSpace = srgb;
                    }

                    metal.FramebufferOnly = true;
                    metal.Opaque = true;
                    metal.DrawableSize = drawableSize;
                    CATransaction.Commit();

                    // No drawable is fine (a simulator without a Metal device gives none); the call is
                    // what the driver makes. The pool has three drawables, so the wrapper goes now and
                    // not with the collector.
                    (metal.NextDrawable() as IDisposable)?.Dispose();
                }

                // In a transaction of its own as well, so that the thread leaves no implicit transaction
                // to be committed when it ends, after the main thread has stopped waiting.
                CATransaction.Begin();
                CATransaction.DisableActions = true;
                extra.RemoveFromSuperLayer();
                CATransaction.Commit();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        })
        {
            IsBackground = true,
            Name = "hosted-layer-replay",
        };

        thread.Start();
        var finished = thread.Join(s_replayLimit);
        if (layer is CAMetalLayer metalAfter)
        {
            metalAfter.FramebufferOnly = framebufferOnly;
        }

        if (!finished)
        {
            return $"the replay did not finish within {s_replayLimit.TotalSeconds:0} s";
        }

        return error is null ? null : $"the replay threw {error.GetType().Name}";
    }

    // An unrelated view that counts the layout passes that do not run on the main thread.
    private sealed class LayoutProbe : UIView
    {
        private int _offMain;

        public int OffMainLayouts => Volatile.Read(ref _offMain);

        public void Reset() => Volatile.Write(ref _offMain, 0);

        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            if (!NSThread.IsMain)
            {
                _ = Interlocked.Increment(ref _offMain);
            }
        }
    }
}

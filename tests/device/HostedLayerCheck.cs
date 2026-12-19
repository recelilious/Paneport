// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;
using Paneport.IOS;
using UIKit;

namespace Paneport.DeviceTest;

// The simulator walk's check of the game view's hosted layer (game-view-and-overlay.md section 3). The
// Wine fork's display driver changes that layer from the guest's threads, so it must have no managed
// delegate, and no managed view may sit behind it: Core Animation would otherwise call the managed
// view on a thread that Mono does not know, and attaching it aborts on the guest's stack (L4 step 8,
// C-0005 section 4). The check runs on the main thread, costs well under a second and fails with the
// name of the check and its numbers.
internal static class HostedLayerCheck
{
    private static readonly TimeSpan s_replayLimit = TimeSpan.FromSeconds(10);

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

        if (!hosted.Frame.Equals(view.Bounds))
        {
            return $"frame: the hosted layer's frame {hosted.Frame} differs from the view's bounds {view.Bounds}";
        }

        var scale = (double)view.ContentScaleFactor;
        var layerScale = (double)hosted.ContentsScale;
        if (layerScale != scale)
        {
            return $"scale: the hosted layer's contents scale {layerScale} differs from the view's scale {scale}";
        }

        if (ReplayOffMain(hosted, view) is { } replay)
        {
            return $"off-main replay on the hosted layer: {replay}";
        }

        if (view.OffMainLayoutCount != 0)
        {
            return $"off-main layout: the game view was laid out {view.OffMainLayoutCount} times off the main thread by the replay on the hosted layer";
        }

        if (RunUnrelatedViewCase(root, hosted, view) is { } unrelated)
        {
            return unrelated;
        }

        // Informational: the same sequence on the backing layer, whose delegate is the game view. It shows
        // in the CI log whether layout does follow a commit from another thread.
        var before = view.OffMainLayoutCount;
        var backing = ReplayOffMain(view.Layer, view);
        view.LayoutIfNeeded();
        print($"hosted layer: informational: a replay on the backing layer laid the game view out {view.OffMainLayoutCount - before} times off the main thread{(backing is null ? string.Empty : $" (replay: {backing})")}");
        print($"hosted layer: ok, no delegate, sublayer of a plain layer, frame {hosted.Frame}, scale {scale}, no off-main layout");
        return null;
    }

    // A view that needs layout, then the driver's sequence on another thread while the main thread does
    // not turn the run loop: that view's layout must not run on the other thread.
    private static string? RunUnrelatedViewCase(RootViewController root, CAMetalLayer hosted, GameView view)
    {
        if (root.View is not { } host)
        {
            return "unrelated view: the root view controller has no view";
        }

        var probe = new LayoutProbe { Frame = new CGRect(0, 0, 1, 1) };
        host.AddSubview(probe);
        try
        {
            probe.LayoutIfNeeded();
            probe.Reset();
            probe.SetNeedsLayout();
            var before = view.OffMainLayoutCount;
            if (ReplayOffMain(hosted, view) is { } replay)
            {
                return $"unrelated view: the replay failed: {replay}";
            }

            if (probe.OffMainLayouts != 0 || view.OffMainLayoutCount != before)
            {
                return $"unrelated view: layout ran off the main thread (probe {probe.OffMainLayouts} times, game view {view.OffMainLayoutCount - before} times)";
            }

            probe.LayoutIfNeeded();
            return null;
        }
        finally
        {
            probe.RemoveFromSuperview();
        }
    }

    // The driver's sequence of calls on a thread of its own: a transaction with actions off that adds a
    // layer, one that sets the properties of a metal layer, the next drawable, and the layer's removal.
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
                    // what the driver makes.
                    _ = metal.NextDrawable();
                }

                extra.RemoveFromSuperLayer();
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

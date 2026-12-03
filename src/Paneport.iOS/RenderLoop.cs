// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;
using ObjCRuntime;
using Paneport.Core.Display;
using Paneport.Core.Logging;
using UIKit;

namespace Paneport.IOS;

// Drives an IGameRenderer from a display link and presents its frames on the game view's layer
// (game-view-and-overlay.md section 4). Everything runs on the main thread, except the presented
// handler, which Metal calls on a thread of its own.
internal sealed class RenderLoop
{
    // NextDrawable can block the main thread for up to a second each time, so a layer that never
    // gives a drawable must not be asked for long.
    private const int MaximumMissedDrawables = 5;

    private readonly GameView _view;
    private readonly FrameStatistics _statistics;
    private readonly ILog _log;
    private readonly List<NSObject> _observers = [];
    private IMTLDevice? _device;
    private IMTLCommandQueue? _queue;
    private IGameRenderer? _renderer;
    private CAMetalLayer? _layer;
    private CADisplayLink? _link;
    private object? _lastBuffer;
    private bool _framebufferOnly;
    private bool _sceneActive;
    private bool _presentedUnavailable;
    private (int Width, int Height) _size;
    private int _generation;
    private int _missedDrawables;

    public RenderLoop(GameView view, FrameStatistics statistics, ILog log)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(statistics);
        ArgumentNullException.ThrowIfNull(log);
        _view = view;
        _statistics = statistics;
        _log = log;
    }

    // Raised after a frame failed and the loop detached itself. FailureType names the exception.
    public event EventHandler? Failed;

    public bool IsAttached => _renderer is not null;

    public string? FailureType { get; private set; }

    // False when a device did not offer presented handlers (a simulator): the loop runs without
    // frame statistics then.
    public bool StatisticsAvailable => !_presentedUnavailable;

    // Attaches a renderer. Returns null on success, or a short message that names the missing part,
    // with the layer left untaken: a runner without a Metal device must not crash a page. The
    // device and the queue are made here, never at launch.
    public string? Attach(IGameRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        if (_renderer is not null)
        {
            return "The render loop already has a renderer.";
        }

        try
        {
            _device ??= MTLDevice.SystemDefault;
            if (_device is null)
            {
                return "No Metal device.";
            }

            _queue ??= _device.CreateCommandQueue();
            if (_queue is null)
            {
                return "No Metal command queue.";
            }
        }
        catch (Exception exception)
        {
            return $"Metal is unavailable ({exception.GetType().Name}).";
        }

        CAMetalLayer layer;
        try
        {
            layer = _view.TakeLayer(this);
        }
        catch (InvalidOperationException)
        {
            return "The game view's layer has another owner.";
        }

        _layer = layer;
        _framebufferOnly = layer.FramebufferOnly;
        _renderer = renderer;
        _size = (0, 0);
        _presentedUnavailable = false;
        _missedDrawables = 0;
        FailureType = null;
        try
        {
            layer.Device = _device;
            layer.PixelFormat = MTLPixelFormat.BGRA8Unorm;

            // The pattern is blitted into the drawable, which a framebuffer-only texture forbids.
            layer.FramebufferOnly = false;
            if (DisplayColorSpace.Srgb is { } srgb)
            {
                layer.ColorSpace = srgb;
            }

            _sceneActive = IsSceneActive();
            _view.SizeChanged += OnSizeChanged;
            _view.VisibilityChanged += OnVisibilityChanged;
            _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.WillDeactivateNotification, OnSceneInactive));
            _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.DidEnterBackgroundNotification, OnSceneInactive));
            _observers.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIScene.DidActivateNotification, OnSceneActive));

            _link = CADisplayLink.Create(OnFrame);
            _link.PreferredFrameRateRange = CAFrameRateRange.Create(80, 120, 120);
            _link.Paused = true;
            _link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
            ApplySize();
            UpdateRunning();
            return null;
        }
        catch (Exception exception)
        {
            var type = exception.GetType().Name;
            _log.Write(LogLevel.Error, nameof(RenderLoop), $"Attaching the renderer failed with {type}.");
            try
            {
                Detach();
            }
            catch (Exception)
            {
                // The layer was returned by Detach's finally block; nothing more to do.
            }

            return $"The render loop could not start ({type}).";
        }
    }

    // Stops the loop: invalidates the link, waits for the GPU, frees the renderer's buffers, restores
    // the layer and returns it. Does nothing when nothing is attached.
    public void Detach()
    {
        if (_renderer is not { } renderer)
        {
            return;
        }

        var layer = _layer;
        _renderer = null;
        _layer = null;
        _view.SizeChanged -= OnSizeChanged;
        _view.VisibilityChanged -= OnVisibilityChanged;
        foreach (var observer in _observers)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
        }

        _observers.Clear();

        // A display link keeps its target alive, so only Invalidate lets this loop go.
        if (_link is { } link)
        {
            _link = null;
            link.Invalidate();
            link.Dispose();
        }

        Interlocked.Increment(ref _generation);
        _statistics.Pause();
        try
        {
            WaitUntilCompleted();
            (_lastBuffer as IDisposable)?.Dispose();
            _lastBuffer = null;
            renderer.Detach();
        }
        finally
        {
            if (layer is not null)
            {
                layer.FramebufferOnly = _framebufferOnly;
            }

            _view.ReturnLayer(this);
        }
    }

    private void OnSizeChanged(object? sender, EventArgs e)
    {
        try
        {
            ApplySize();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private void OnVisibilityChanged(object? sender, EventArgs e)
    {
        _sceneActive = IsSceneActive();
        UpdateRunning();
    }

    private void OnSceneInactive(NSNotification notification)
    {
        if (!IsOurScene(notification))
        {
            return;
        }

        _sceneActive = false;
        UpdateRunning();

        // iOS ends an app that submits GPU work in the background, so the last buffer must be
        // scheduled before the app goes on.
        try
        {
            (_lastBuffer as IMTLCommandBuffer)?.WaitUntilScheduled();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private void OnSceneActive(NSNotification notification)
    {
        if (IsOurScene(notification))
        {
            _sceneActive = true;
            UpdateRunning();
        }
    }

    private bool IsOurScene(NSNotification notification) =>
        notification.Object is { } scene && _view.Window?.WindowScene is { } ours && scene.Handle == ours.Handle;

    private bool IsSceneActive() =>
        _view.Window?.WindowScene is { } scene && scene.ActivationState == UISceneActivationState.ForegroundActive;

    private void UpdateRunning()
    {
        if (_link is not { } link)
        {
            return;
        }

        var run = _renderer is not null && _sceneActive && !_view.Hidden && _view.Window is not null;
        if (run == !link.Paused)
        {
            return;
        }

        link.Paused = !run;
        if (!run)
        {
            _missedDrawables = 0;

            // A pause ends the sequence of frame times; a handler that arrives later is stale.
            Interlocked.Increment(ref _generation);
            _statistics.Pause();
        }
    }

    // Applies the view's pixel size to the layer and the renderer. The GPU may still read the
    // renderer's buffers, so it is waited for first.
    private void ApplySize()
    {
        if (_renderer is not { } renderer || _layer is not { } layer || _device is not { } device)
        {
            return;
        }

        var size = _view.PixelSize;
        if (size == _size)
        {
            return;
        }

        _size = size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        WaitUntilCompleted();
        layer.DrawableSize = new CGSize(size.Width, size.Height);
        renderer.Resize(device, size.Width, size.Height, (double)_view.ContentScaleFactor);
    }

    private void WaitUntilCompleted() => (_lastBuffer as IMTLCommandBuffer)?.WaitUntilCompleted();

    private void OnFrame()
    {
        if (_renderer is not { } renderer || _layer is not { } layer || _queue is not { } queue || _link is not { } link)
        {
            return;
        }

        if (link.Paused || _size.Width <= 0 || _size.Height <= 0)
        {
            return;
        }

        try
        {
            Frame(renderer, layer, queue, link.TargetTimestamp);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private void Frame(IGameRenderer renderer, CAMetalLayer layer, IMTLCommandQueue queue, double targetTime)
    {
        // NextDrawable can wait for up to a second and return nothing: the frame is skipped, and
        // several in a row end the loop through Fail.
        var drawable = layer.NextDrawable();
        if (drawable is null)
        {
            _missedDrawables++;
            if (_missedDrawables >= MaximumMissedDrawables)
            {
                throw new TimeoutException("The layer gave no drawable.");
            }

            return;
        }

        _missedDrawables = 0;

        IMTLCommandBuffer? buffer = null;
        IMTLTexture? texture = null;
        try
        {
            buffer = queue.CommandBuffer();
            if (buffer is null)
            {
                return;
            }

            texture = drawable.Texture;
            renderer.Encode(buffer, texture, targetTime);
            AddPresentedHandler(drawable);
            buffer.PresentDrawable(drawable);
            buffer.Commit();

            // Only the last committed buffer is kept, for WaitUntilScheduled and WaitUntilCompleted.
            var previous = _lastBuffer;
            _lastBuffer = buffer;
            buffer = null;
            (previous as IDisposable)?.Dispose();
        }
        finally
        {
            // The pool has three drawables, so the wrappers go now and not with the collector.
            (texture as IDisposable)?.Dispose();
            (buffer as IDisposable)?.Dispose();
            (drawable as IDisposable)?.Dispose();
        }
    }

    private void AddPresentedHandler(ICAMetalDrawable drawable)
    {
        if (_presentedUnavailable)
        {
            return;
        }

        var generation = Volatile.Read(ref _generation);
        try
        {
            drawable.AddPresentedHandler(presented =>
            {
                // A handler of a frame from before a pause is stale and dropped.
                if (generation == Volatile.Read(ref _generation))
                {
                    _statistics.Add(presented.PresentedTime);
                }

                (presented as IDisposable)?.Dispose();
            });
        }
        catch (ObjCException)
        {
            // A device that lacks the selector, as a simulator may: the loop goes on without
            // statistics.
            _presentedUnavailable = true;
            _log.Write(LogLevel.Warning, nameof(RenderLoop), "Presented handlers are unavailable; no frame statistics.");
        }
    }

    private void Fail(Exception exception)
    {
        FailureType = exception.GetType().Name;
        _log.Write(LogLevel.Error, nameof(RenderLoop), $"A frame failed with {FailureType}.");
        try
        {
            Detach();
        }
        catch (Exception inner)
        {
            _log.Write(LogLevel.Error, nameof(RenderLoop), $"Detaching failed with {inner.GetType().Name}.");
        }

        Failed?.Invoke(this, EventArgs.Empty);
    }
}

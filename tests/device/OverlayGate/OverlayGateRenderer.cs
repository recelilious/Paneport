// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Metal;
using Paneport.IOS;

namespace Paneport.DeviceTest;

// The gate's pattern in the game view (game-view-and-overlay.md section 8). It uses no shaders:
// its pixels are computed on the CPU, kept in Metal buffers and copied into the drawable with one
// blit encoder a frame. A moving source offset into a periodic gradient makes the motion, the
// checkerboard and the probe board are copied where the layout puts them, and the trail's dots and
// markers are copied last. Every copy is clipped to the texture, because Metal rejects a blit that
// reaches beyond it. All members run on the main thread.
internal sealed class OverlayGateRenderer : IGameRenderer
{
    // The gradient moves by these many pixels a second, in each direction.
    private const double SpeedX = 160;
    private const double SpeedY = 100;

    // A dot fades out after this many seconds.
    private const double DotSeconds = 1.5;

    // The dots are squares cut from blocks of this side, one block for each age bucket.
    private const int DotBlockSide = 8;
    private const int BytesPerPixel = 4;

    private readonly TouchTrail _trail;
    private readonly TrailDot[] _dots = new TrailDot[TouchTrail.DotCapacity];
    private readonly TrailDot[] _markers = new TrailDot[TouchTrail.MarkerCapacity];
    private IMTLDevice? _device;
    private IMTLBuffer? _gradient;
    private IMTLBuffer? _checker;
    private IMTLBuffer? _board;
    private IMTLBuffer? _palette;
    private IMTLBuffer? _disc;
    private OverlayGateLayout? _layout;
    private (int, int)? _checkerBuilt;
    private int _boardBuilt;
    private (int Width, int Height) _size;
    private double _scale = 1;
    private int _dotSide = 3;
    private int _discDiameter;
    private IReadOnlyList<DotRun> _discRuns = [];

    public OverlayGateRenderer(TouchTrail trail)
    {
        ArgumentNullException.ThrowIfNull(trail);
        _trail = trail;
    }

    // The layout that the overlay view computed. The buffers that depend on it are made at the next
    // frame.
    public OverlayGateLayout? Layout
    {
        get => _layout;
        set => _layout = value;
    }

    public void Resize(IMTLDevice device, int pixelWidth, int pixelHeight, double scale)
    {
        ArgumentNullException.ThrowIfNull(device);
        FreeBuffers();
        _device = device;
        _size = (pixelWidth, pixelHeight);
        _scale = scale > 0 ? scale : 1;
        _dotSide = Math.Clamp((int)Math.Round(2.5 * _scale), 3, DotBlockSide);
        _discDiameter = Math.Max(8, (int)Math.Round(10 * _scale));
        _discRuns = OverlayGatePattern.DotRuns(_discDiameter);

        // One image of the screen, plus a period on each side, which dominates the memory.
        _gradient = device.CreateBuffer(OverlayGatePattern.Gradient(pixelWidth, pixelHeight), MTLResourceOptions.StorageModeShared);
        _palette = device.CreateBuffer(
            OverlayGatePattern.SolidBlocks(DotBlockSide, OverlayGatePattern.TrailColors),
            MTLResourceOptions.StorageModeShared);
        _disc = device.CreateBuffer(
            OverlayGatePattern.Dot(_discDiameter, OverlayGatePattern.MarkerColor),
            MTLResourceOptions.StorageModeShared);
    }

    public void Encode(IMTLCommandBuffer buffer, IMTLTexture target, double targetTime)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(target);
        EnsureLayoutBuffers();
        IMTLBlitCommandEncoder? encoder = buffer.BlitCommandEncoder;
        if (encoder is null)
        {
            return;
        }

        try
        {
            var width = (int)target.Width;
            var height = (int)target.Height;

            // The window of the gradient moves with the time and wraps at the period.
            if (_gradient is not null)
            {
                var offsetX = (int)(Math.Abs(targetTime * SpeedX) % OverlayGatePattern.Period);
                var offsetY = (int)(Math.Abs(targetTime * SpeedY) % OverlayGatePattern.Period);
                var rowBytes = (_size.Width + OverlayGatePattern.Period) * BytesPerPixel;
                Copy(encoder, target, _gradient, (offsetY * rowBytes) + (offsetX * BytesPerPixel), rowBytes, Math.Min(width, _size.Width), Math.Min(height, _size.Height), 0, 0);
            }

            if (_layout is { } layout)
            {
                if (_checker is not null && !layout.Checker.IsEmpty)
                {
                    Copy(encoder, target, _checker, 0, layout.Checker.Width * BytesPerPixel, layout.Checker.Width, layout.Checker.Height, layout.Checker.X, layout.Checker.Y);
                }

                if (_board is not null)
                {
                    var boardWidth = OverlayBoard.Columns * layout.ModulePixels;
                    var boardHeight = OverlayBoard.Rows * layout.ModulePixels;
                    Copy(encoder, target, _board, 0, boardWidth * BytesPerPixel, boardWidth, boardHeight, layout.Board.X, layout.Board.Y);
                }
            }

            EncodeTrail(encoder, target);
        }
        finally
        {
            encoder.EndEncoding();
            (encoder as IDisposable)?.Dispose();
        }
    }

    public void Detach()
    {
        FreeBuffers();
        _device = null;
        _size = (0, 0);
    }

    private static void Copy(
        IMTLBlitCommandEncoder encoder,
        IMTLTexture target,
        IMTLBuffer source,
        int sourceOffset,
        int sourceBytesPerRow,
        int blockWidth,
        int blockHeight,
        int destinationX,
        int destinationY)
    {
        if (!BlitClip.TryClip(destinationX, destinationY, blockWidth, blockHeight, (int)target.Width, (int)target.Height, out var region))
        {
            return;
        }

        // The offset and the row length are multiples of the pixel size, as a copy into a texture
        // needs; the length of an image is 0 for a 2D texture.
        var offset = sourceOffset + (region.SourceY * sourceBytesPerRow) + (region.SourceX * BytesPerPixel);
        encoder.CopyFromBuffer(
            source,
            (nuint)offset,
            (nuint)sourceBytesPerRow,
            0,
            new MTLSize(region.Width, region.Height, 1),
            target,
            0,
            0,
            new MTLOrigin(region.DestinationX, region.DestinationY, 0));
    }

    private void EncodeTrail(IMTLBlitCommandEncoder encoder, IMTLTexture target)
    {
        var now = OverlayGateClock.Seconds;
        if (_palette is not null)
        {
            var count = _trail.CopyDots(now, DotSeconds, _dots);
            var buckets = OverlayGatePattern.TrailColors.Count;
            var blockBytes = DotBlockSide * DotBlockSide * BytesPerPixel;
            for (var i = 0; i < count; i++)
            {
                var dot = _dots[i];
                var bucket = TouchTrail.AgeBucket(now - dot.TimeSeconds, DotSeconds, buckets);
                Copy(
                    encoder,
                    target,
                    _palette,
                    bucket * blockBytes,
                    DotBlockSide * BytesPerPixel,
                    _dotSide,
                    _dotSide,
                    dot.X - (_dotSide / 2),
                    dot.Y - (_dotSide / 2));
            }
        }

        if (_disc is not null)
        {
            var count = _trail.CopyMarkers(_markers);
            var rowBytes = _discDiameter * BytesPerPixel;
            for (var i = 0; i < count; i++)
            {
                var left = _markers[i].X - (_discDiameter / 2);
                var top = _markers[i].Y - (_discDiameter / 2);

                // A blit cannot blend, so the round shape is copied as the spans of its rows.
                foreach (var run in _discRuns)
                {
                    Copy(
                        encoder,
                        target,
                        _disc,
                        (run.FirstRow * rowBytes) + (run.Start * BytesPerPixel),
                        rowBytes,
                        run.Length,
                        run.Rows,
                        left + run.Start,
                        top + run.FirstRow);
                }
            }
        }
    }

    // Makes the buffers that depend on the layout when it changed: the board for the module's size
    // and the checkerboard for its band.
    private void EnsureLayoutBuffers()
    {
        if (_device is not { } device || _layout is not { } layout)
        {
            return;
        }

        if (_boardBuilt != layout.ModulePixels)
        {
            Free(ref _board);
            _boardBuilt = layout.ModulePixels;
            _board = device.CreateBuffer(OverlayBoard.DrawBase(layout.ModulePixels), MTLResourceOptions.StorageModeShared);
        }

        var band = layout.Checker.IsEmpty ? ((int, int)?)null : (layout.Checker.Width, layout.Checker.Height);
        if (_checkerBuilt != band)
        {
            Free(ref _checker);
            _checkerBuilt = band;
            if (band is { } size)
            {
                _checker = device.CreateBuffer(OverlayGatePattern.Checkerboard(size.Item1, size.Item2), MTLResourceOptions.StorageModeShared);
            }
        }
    }

    private void FreeBuffers()
    {
        Free(ref _gradient);
        Free(ref _checker);
        Free(ref _board);
        Free(ref _palette);
        Free(ref _disc);
        _checkerBuilt = null;
        _boardBuilt = 0;
    }

    private static void Free(ref IMTLBuffer? buffer)
    {
        (buffer as IDisposable)?.Dispose();
        buffer = null;
    }
}

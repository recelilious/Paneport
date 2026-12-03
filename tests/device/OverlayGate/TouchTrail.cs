// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// One dot of the trail: a position in pixels of the game view's target and the time it was added.
internal readonly record struct TrailDot(int X, int Y, double TimeSeconds);

// What the game view draws for the touches it owns: a ring of dots that fade with their age, one
// for each reported position of a drag, and a smaller ring of markers for the places where a touch
// began, which stay until the ring wraps. Pure: positions are pixels and the times are the
// caller's. Positions outside the target are dropped when added and again when copied out, after a
// resize. Used from one thread, the main thread.
internal sealed class TouchTrail
{
    public const int DotCapacity = 600;
    public const int MarkerCapacity = 16;

    private readonly Ring _dots = new(DotCapacity);
    private readonly Ring _markers = new(MarkerCapacity);
    private int _width;
    private int _height;

    public TouchTrail(int targetWidth, int targetHeight) => Resize(targetWidth, targetHeight);

    public int DotCount => _dots.Count;

    public int MarkerCount => _markers.Count;

    public void Resize(int targetWidth, int targetHeight)
    {
        _width = Math.Max(0, targetWidth);
        _height = Math.Max(0, targetHeight);
    }

    // Adds a dot. Returns false for a position outside the target, which is not kept.
    public bool AddDot(double xPixels, double yPixels, double timeSeconds) => Add(_dots, xPixels, yPixels, timeSeconds);

    public bool AddMarker(double xPixels, double yPixels, double timeSeconds) => Add(_markers, xPixels, yPixels, timeSeconds);

    public void Clear()
    {
        _dots.Clear();
        _markers.Clear();
    }

    // Copies the dots that are inside the target and younger than the age, oldest first, as many
    // as fit. Returns the count.
    public int CopyDots(double nowSeconds, double maximumAgeSeconds, Span<TrailDot> destination) =>
        Copy(_dots, nowSeconds, maximumAgeSeconds, destination);

    // Copies the markers that are inside the target, oldest first.
    public int CopyMarkers(Span<TrailDot> destination) =>
        Copy(_markers, 0, double.PositiveInfinity, destination);

    // The bucket of an age: 0 for a new dot up to buckets - 1 for one about to vanish.
    public static int AgeBucket(double ageSeconds, double maximumAgeSeconds, int buckets)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(buckets, 1);
        if (ageSeconds <= 0 || maximumAgeSeconds <= 0)
        {
            return 0;
        }

        var bucket = (int)(ageSeconds / maximumAgeSeconds * buckets);
        return Math.Clamp(bucket, 0, buckets - 1);
    }

    private bool Add(Ring ring, double x, double y, double time)
    {
        var px = (int)Math.Floor(x);
        var py = (int)Math.Floor(y);
        if (!double.IsFinite(x) || !double.IsFinite(y) || px < 0 || py < 0 || px >= _width || py >= _height)
        {
            return false;
        }

        ring.Add(new TrailDot(px, py, time));
        return true;
    }

    private int Copy(Ring ring, double now, double maximumAge, Span<TrailDot> destination)
    {
        var count = 0;
        for (var i = 0; i < ring.Count && count < destination.Length; i++)
        {
            var dot = ring[i];
            if (dot.X < 0 || dot.Y < 0 || dot.X >= _width || dot.Y >= _height || now - dot.TimeSeconds > maximumAge)
            {
                continue;
            }

            destination[count++] = dot;
        }

        return count;
    }

    // A ring of a fixed size: the oldest entry goes when it is full.
    private sealed class Ring(int capacity)
    {
        private readonly TrailDot[] _items = new TrailDot[capacity];
        private int _next;

        public int Count { get; private set; }

        // Index 0 is the oldest.
        public TrailDot this[int index] => _items[(_next - Count + index + _items.Length) % _items.Length];

        public void Add(TrailDot dot)
        {
            _items[_next] = dot;
            _next = (_next + 1) % _items.Length;
            if (Count < _items.Length)
            {
                Count++;
            }
        }

        public void Clear()
        {
            _next = 0;
            Count = 0;
        }
    }
}

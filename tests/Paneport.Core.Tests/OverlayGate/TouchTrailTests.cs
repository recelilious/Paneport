// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests.OverlayGate;

// docs/design/game-view-and-overlay.md section 8: the trail of dots and the markers that the game
// view draws for its touches.
public sealed class TouchTrailTests
{
    [Fact]
    public void DotsOutsideTheTargetAreDropped()
    {
        var trail = new TouchTrail(100, 50);

        Assert.True(trail.AddDot(0, 0, 1));
        Assert.True(trail.AddDot(99.9, 49.9, 1));
        Assert.False(trail.AddDot(-0.1, 10, 1));
        Assert.False(trail.AddDot(100, 10, 1));
        Assert.False(trail.AddDot(10, 50, 1));
        Assert.False(trail.AddDot(double.NaN, 10, 1));
        Assert.False(trail.AddMarker(500, 500, 1));

        Assert.Equal(2, trail.DotCount);
        Assert.Equal(0, trail.MarkerCount);
    }

    [Fact]
    public void TheRingKeepsTheNewestDotsOldestFirst()
    {
        var trail = new TouchTrail(10000, 10000);
        for (var i = 0; i < TouchTrail.DotCapacity + 50; i++)
        {
            trail.AddDot(i, 5, i);
        }

        Assert.Equal(TouchTrail.DotCapacity, trail.DotCount);
        var copy = new TrailDot[TouchTrail.DotCapacity + 50];
        var count = trail.CopyDots(10000, double.PositiveInfinity, copy);

        Assert.Equal(TouchTrail.DotCapacity, count);
        Assert.Equal(50, copy[0].X);
        Assert.Equal(TouchTrail.DotCapacity + 49, copy[count - 1].X);
        for (var i = 1; i < count; i++)
        {
            Assert.Equal(copy[i - 1].X + 1, copy[i].X);
        }
    }

    [Fact]
    public void OldDotsAreLeftOutAndTheCopyStopsAtTheDestination()
    {
        var trail = new TouchTrail(100, 100);
        trail.AddDot(1, 1, 0);
        trail.AddDot(2, 2, 9);
        trail.AddDot(3, 3, 10);

        var copy = new TrailDot[4];
        Assert.Equal(2, trail.CopyDots(10.5, 2, copy));
        Assert.Equal(2, copy[0].X);

        Assert.Equal(1, trail.CopyDots(10.5, 2, copy.AsSpan(0, 1)));
    }

    [Fact]
    public void AResizeClipsTheDotsAlreadyKept()
    {
        var trail = new TouchTrail(100, 100);
        trail.AddDot(80, 80, 0);
        trail.AddDot(10, 10, 0);
        trail.AddMarker(90, 5, 0);

        trail.Resize(50, 50);

        var copy = new TrailDot[4];
        Assert.Equal(1, trail.CopyDots(0, 1, copy));
        Assert.Equal(10, copy[0].X);
        Assert.Equal(0, trail.CopyMarkers(copy));
    }

    [Fact]
    public void MarkersStayAndTheirRingWraps()
    {
        var trail = new TouchTrail(1000, 1000);
        for (var i = 0; i < TouchTrail.MarkerCapacity + 3; i++)
        {
            trail.AddMarker(i, 1, i);
        }

        var copy = new TrailDot[TouchTrail.MarkerCapacity];
        var count = trail.CopyMarkers(copy);

        Assert.Equal(TouchTrail.MarkerCapacity, count);
        Assert.Equal(3, copy[0].X);

        trail.Clear();
        Assert.Equal(0, trail.MarkerCount);
        Assert.Equal(0, trail.DotCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.1, 0)]
    [InlineData(0.5, 3)]
    [InlineData(0.3, 1)]
    [InlineData(0.99, 5)]
    [InlineData(5, 5)]
    [InlineData(-1, 0)]
    public void TheAgeBucketGoesFromNewToOld(double age, int bucket)
    {
        Assert.Equal(bucket, TouchTrail.AgeBucket(age, 1, 6));
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The frame group of version 1.12 against the host test library. The ring belongs to the process,
// so each test reads from the total it found.
public sealed class FrameBindingTests(HostFixture host)
{
    [Fact]
    public void RecordedPresentsAreReadFromACursor()
    {
        Assert.NotNull(host);
        Span<ulong> times = stackalloc ulong[8];
        var start = NativeHost.ReadFrames(ulong.MaxValue, times).Total;
        for (ulong time = 1; time <= 3; time++)
        {
            HostTestExports.RecordPresent(1000 + time);
        }

        var read = NativeHost.ReadFrames(start, times);

        Assert.Equal(3, read.Count);
        Assert.Equal(start, read.First);
        Assert.Equal(start + 3, read.Total);
        Assert.Equal([1001UL, 1002UL, 1003UL], times[..3].ToArray());
        Assert.Equal(0, NativeHost.ReadFrames(read.Next, times).Count);
    }

    // The cap of version 1.19: the host takes one up to 1000 and none, and refuses more. The session's own
    // cap paces whatever the heat is, and without it only the heat cap is left, which another test may have
    // set.
    [Fact]
    public void TheCapIsTakenAndRefused()
    {
        Assert.NotNull(host);
        try
        {
            NativeHost.SetFrameRateCap(10);
            Assert.Equal(10, NativeHost.ReadFrameRateCap().Effective);
            NativeHost.SetFrameRateCap(1000);
            Assert.Throws<HostException>(() => NativeHost.SetFrameRateCap(1001));
            Assert.Throws<ArgumentOutOfRangeException>(() => NativeHost.SetFrameRateCap(-1));
        }
        finally
        {
            NativeHost.SetFrameRateCap(0);
        }

        var (effective, thermal) = NativeHost.ReadFrameRateCap();
        Assert.Equal(thermal, effective);
    }

    // The heat caps of version 1.25: taken when no hotter state has a higher one, refused otherwise. The
    // cap of the state now is told, which may be any of the four, since the tests share one host.
    [Fact]
    public void TheHeatCapsAreTakenAndRefused()
    {
        Assert.NotNull(host);
        try
        {
            NativeHost.SetHeatCaps(12, 12, 12, 12);
            Assert.Equal(12, NativeHost.ReadFrameRateCap().Thermal);
            Assert.Throws<HostException>(() => NativeHost.SetHeatCaps(12, 12, 12, 13));
            Assert.Throws<HostException>(() => NativeHost.SetHeatCaps(1001, 12, 12, 12));
            Assert.Throws<ArgumentOutOfRangeException>(() => NativeHost.SetHeatCaps(12, 12, 12, -1));
            Assert.Equal(12, NativeHost.ReadFrameRateCap().Thermal);
        }
        finally
        {
            NativeHost.SetHeatCaps(0, 0, 40, 30);
        }
    }
}

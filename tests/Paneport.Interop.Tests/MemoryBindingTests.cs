// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Xunit;

namespace Paneport.Interop.Tests;

// The memory group of version 1.10 against the host test library, whose memory and thermal stubs
// stand for the system. The governor's readings and levels belong to the process, which the
// other tests share, so each test starts from a headroom that is far from the limit.
public sealed class MemoryBindingTests(HostFixture host)
{
    private const ulong Mebibyte = 1024 * 1024;
    private const int WaitMilliseconds = 30_000;

    [Fact]
    public void TheStatusReportsTheReading()
    {
        HostTestExports.SetMemoryStub(5000 * Mebibyte, 1144 * Mebibyte);

        var status = NativeHost.GetMemoryStatus();

        Assert.Equal(6144 * Mebibyte, status.LimitBytes);
        Assert.Equal(5000 * Mebibyte, status.AvailableBytes);
        Assert.Equal(1144 * Mebibyte, status.FootprintBytes);
        Assert.True(status.PeakFootprintBytes >= status.FootprintBytes);
        Assert.True(status.HighestLimitBytes >= status.LimitBytes);
        Assert.False(status.GameModeLevelReached);
        Assert.Equal(HostMemoryPressure.Normal, status.Pressure);
        Assert.Equal(HostThermalState.Nominal, status.Thermal);
        Assert.Equal(2000U, status.SampleIntervalMilliseconds);
        Assert.True(status.SampleCount > 0);
    }

    [Fact]
    public void TheTimelineHoldsTheReadings()
    {
        HostTestExports.SetMemoryStub(5000 * Mebibyte, 1144 * Mebibyte);
        _ = NativeHost.GetMemoryStatus();

        var timeline = NativeHost.GetMemoryTimeline();

        Assert.NotEmpty(timeline);
        Assert.Equal(6144 * Mebibyte, timeline[^1].LimitBytes);
        for (var index = 1; index < timeline.Count; index++)
        {
            Assert.True(timeline[index].ElapsedMilliseconds > timeline[index - 1].ElapsedMilliseconds);
        }
    }

    [Fact]
    public void PressureAndThermalChangesRaiseEvents()
    {
        using var received = new BlockingCollection<HostEvent>();
        HostTestExports.SetMemoryStub(5000 * Mebibyte, 1144 * Mebibyte);
        _ = NativeHost.GetMemoryStatus();
        host.Main.Run(() => NativeHost.SetEventHandler(hostEvent =>
        {
            if (hostEvent.Kind is HostMemory.PressureEvent or HostMemory.ThermalStateEvent)
            {
                received.Add(hostEvent);
            }
        }));
        try
        {
            HostTestExports.SetThermalStub(HostThermalState.Serious);
            Assert.Equal(HostThermalState.Serious, NativeHost.GetMemoryStatus().Thermal);
            AssertNext(received, HostMemory.ThermalStateEvent, (long)HostThermalState.Serious);

            HostTestExports.ReportSystemPressure(HostMemoryPressure.Warning);
            AssertNext(received, HostMemory.PressureEvent, (long)HostMemoryPressure.Warning);

            HostTestExports.ReportSystemPressure(HostMemoryPressure.Normal);
            AssertNext(received, HostMemory.PressureEvent, (long)HostMemoryPressure.Normal);

            HostTestExports.SetThermalStub(HostThermalState.Nominal);
            _ = NativeHost.GetMemoryStatus();
            AssertNext(received, HostMemory.ThermalStateEvent, (long)HostThermalState.Nominal);
        }
        finally
        {
            HostTestExports.ReportSystemPressure(HostMemoryPressure.Normal);
            HostTestExports.SetThermalStub(HostThermalState.Nominal);
            host.Main.Run(() => NativeHost.SetEventHandler(null));
        }
    }

    // The tier's canary of version 1.11 writes through the tier and gives everything back; on
    // macOS only the read-back and the release are checked, since the footprint is the device's
    // question.
    [Fact]
    public void TheTierCanaryReadsBackAndGivesBack()
    {
        var folder = Directory.CreateTempSubdirectory("paneport-tier-");
        try
        {
            var result = HostTestExports.RunMemoryTierCanary(folder.FullName, 4 * Mebibyte);

            Assert.Equal(1U, result.Commits);
            Assert.Equal(4 * Mebibyte, result.Bytes);
            Assert.Equal(0UL, result.MismatchedPages);
            Assert.Equal(0UL, result.MappedAfterBytes);
            Assert.True(result.FootprintBeforeBytes > 0);
            Assert.Empty(Directory.EnumerateFileSystemEntries(folder.FullName));

            var refusal = Assert.Throws<HostException>(() => HostTestExports.RunMemoryTierCanary(folder.FullName, Mebibyte + 1));
            Assert.Equal(HostStatus.InvalidArgument, refusal.Status);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheTierCanaryPassesOnlyASmallGrowth()
    {
        var passed = new TierCanaryResult(8, 512 * Mebibyte, 0, 900 * Mebibyte, 950 * Mebibyte, 900 * Mebibyte, 512 * Mebibyte, 0);

        Assert.Equal(50 * Mebibyte, passed.FootprintGrowthBytes);
        Assert.True(passed.Passed);
        Assert.False((passed with { FootprintFilledBytes = 964 * Mebibyte }).Passed);
        Assert.False((passed with { MismatchedPages = 1 }).Passed);
        Assert.False((passed with { MappedAfterBytes = Mebibyte }).Passed);
        Assert.False((passed with { Bytes = 0 }).Passed);
        Assert.False((passed with { FootprintFilledBytes = 0 }).Passed);
        Assert.False((passed with { FootprintBeforeBytes = 0, FootprintFilledBytes = 0 }).Passed);
        Assert.Equal(0UL, (passed with { FootprintFilledBytes = 800 * Mebibyte }).FootprintGrowthBytes);
    }

    private static void AssertNext(BlockingCollection<HostEvent> received, uint kind, long code)
    {
        Assert.True(received.TryTake(out var next, WaitMilliseconds, TestContext.Current.CancellationToken));
        Assert.Equal(new HostEvent(kind, code, 0, 0), next);
    }
}

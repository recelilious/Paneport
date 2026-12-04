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

    private static void AssertNext(BlockingCollection<HostEvent> received, uint kind, long code)
    {
        Assert.True(received.TryTake(out var next, WaitMilliseconds, TestContext.Current.CancellationToken));
        Assert.Equal(new HostEvent(kind, code, 0, 0), next);
    }
}

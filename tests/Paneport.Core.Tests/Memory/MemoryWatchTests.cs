// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Memory;

// S6.3.5: the host's pressure and thermal events become the HUD's memory and thermal readouts,
// and a rising pressure asks the owners of caches to release them.
public sealed class MemoryWatchTests
{
    private const ulong Megabyte = FakeRuntimeHost.BytesPerMegabyte;

    private readonly FakeRuntimeHost _host = new();
    private readonly RecordingLog _log = new();
    private readonly List<MemoryPressure> _releases = [];
    private int _changes;

    [Fact]
    public void AReadingBecomesTheHudsData()
    {
        var watch = Watch();
        Assert.Null(watch.Status);
        _host.JitPoolBytes = 512 * Megabyte;

        Assert.True(watch.Refresh());

        var status = watch.Status!.Value;
        Assert.Equal(_host.Budget, status.Budget);
        Assert.Equal(512 * Megabyte, status.JitPoolBytes);
        Assert.Equal(MemoryPressure.Normal, watch.Pressure);
        Assert.Equal(ThermalState.Nominal, watch.Thermal);
        Assert.Equal(1, _changes);
        Assert.Empty(_releases);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public void PressureEventsBecomeTheReadoutAndARiseReleasesCaches()
    {
        var watch = Watch();
        _host.Budget = new MemoryBudget(6_144 * Megabyte, 900 * Megabyte, 5_244 * Megabyte, false);

        Raise(MemoryEvents.PressureChanged, 1);

        Assert.Equal(MemoryPressure.Warning, watch.Pressure);
        Assert.Equal(MemoryPressure.Warning, watch.Status!.Value.Pressure);
        Assert.Equal(900 * Megabyte, watch.Status!.Value.Budget.AvailableBytes);
        Assert.Equal([MemoryPressure.Warning], _releases);
        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("Memory pressure is now warning, with 900 MB of headroom.", line.Message);

        Raise(MemoryEvents.PressureChanged, 2);
        Raise(MemoryEvents.PressureChanged, 1);
        Raise(MemoryEvents.PressureChanged, 0);

        Assert.Equal(MemoryPressure.Normal, watch.Pressure);
        Assert.Equal([MemoryPressure.Warning, MemoryPressure.Critical], _releases);
        Assert.Equal(4, _changes);
        Assert.Equal(LogLevel.Information, _log.Lines[^1].Level);
    }

    [Fact]
    public void ThermalEventsBecomeTheReadout()
    {
        var watch = Watch();

        Raise(MemoryEvents.ThermalStateChanged, 2);

        Assert.Equal(ThermalState.Serious, watch.Thermal);
        Assert.Equal(ThermalState.Serious, watch.Status!.Value.Thermal);
        Assert.Empty(_releases);
        Assert.Equal("The thermal state is now serious.", Assert.Single(_log.Lines).Message);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void OtherEventsAndUnknownValuesChangeNothing()
    {
        var watch = Watch();

        Raise(1, 2);
        Raise(MemoryEvents.PressureChanged, 3);
        Raise(MemoryEvents.ThermalStateChanged, -1);

        Assert.Null(watch.Status);
        Assert.Equal(0, _changes);
        Assert.Equal(0, _host.StatusReads);
    }

    [Fact]
    public void AnEventCountsWhenTheReadingFails()
    {
        var watch = Watch();
        _host.FailReads = true;

        Assert.False(watch.Refresh());
        Raise(MemoryEvents.PressureChanged, 2);

        Assert.Equal(MemoryPressure.Critical, watch.Pressure);
        Assert.Null(watch.Status);
        Assert.Equal([MemoryPressure.Critical], _releases);
        Assert.Single(_log.Lines, line => line.Message.Contains("failed", StringComparison.Ordinal));
    }

    // The host posts no event again for a change that came before the app listened.
    [Fact]
    public void ARefreshPicksUpAnEarlierChange()
    {
        _host.Pressure = MemoryPressure.Critical;
        _host.Thermal = ThermalState.Fair;
        var watch = Watch();

        watch.Refresh();

        Assert.Equal(MemoryPressure.Critical, watch.Pressure);
        Assert.Equal(ThermalState.Fair, watch.Thermal);
        Assert.Equal([MemoryPressure.Critical], _releases);
    }

    // The host's level can be ahead of events that are still queued. A refresh that took it would
    // step back at the next event and ask for the release twice.
    [Fact]
    public void ALaterRefreshLeavesTheLevelsToTheEvents()
    {
        var watch = Watch();
        watch.Refresh();
        _host.Pressure = MemoryPressure.Critical;
        _host.Thermal = ThermalState.Serious;
        _host.JitPoolBytes = 256 * Megabyte;

        Assert.True(watch.Refresh());

        Assert.Equal(MemoryPressure.Normal, watch.Pressure);
        Assert.Equal(ThermalState.Nominal, watch.Thermal);
        Assert.Equal(MemoryPressure.Normal, watch.Status!.Value.Pressure);
        Assert.Equal(ThermalState.Nominal, watch.Status!.Value.Thermal);
        Assert.Equal(256 * Megabyte, watch.Status!.Value.JitPoolBytes);
        Assert.Empty(_releases);

        Raise(MemoryEvents.PressureChanged, 1);
        watch.Refresh();
        Raise(MemoryEvents.PressureChanged, 2);

        Assert.Equal(MemoryPressure.Critical, watch.Pressure);
        Assert.Equal([MemoryPressure.Warning, MemoryPressure.Critical], _releases);
    }

    private MemoryWatch Watch()
    {
        var watch = new MemoryWatch(_host, _log);
        watch.ReleaseRequested += (_, level) => _releases.Add(level);
        watch.Changed += (_, _) => _changes++;
        return watch;
    }

    private void Raise(uint kind, long code) => _host.Raise(new HostEventInfo(kind, code, 0, 0));
}

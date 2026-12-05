// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Gates;

/// <summary>
/// The memory budget and the thermal state of one gate run (S2.0.2): the highest footprint, the
/// lowest and highest memory limit, whether the limit reached the Game Mode level, and the thermal
/// state over time (C-0011 section 1, C-0005 section 2). Its samples are those of
/// <see cref="MemoryMonitor"/>, which the app takes once a second.
/// </summary>
/// <remarks>
/// The times of the thermal state count from the first sample that was added. Every member runs on
/// the UI thread, where the monitor samples.
/// </remarks>
public sealed class GateRunMetrics
{
    /// <summary>The thermal state changes that the run lists; later ones are only counted, except the last one.</summary>
    public const int MaxThermalChanges = 100;

    private readonly List<(TimeSpan After, ThermalState State)> _changes = [];
    private (TimeSpan After, ThermalState State) _last;
    private TimeSpan _firstElapsed;
    private int _laterChanges;

    /// <summary>Gets how many samples the run took.</summary>
    public int SampleCount { get; private set; }

    /// <summary>Gets the time from the first sample that was added to the latest one.</summary>
    public TimeSpan Span { get; private set; }

    /// <summary>Gets the highest footprint of the run, in bytes.</summary>
    public ulong PeakFootprintBytes { get; private set; }

    /// <summary>Gets the lowest memory limit of the run, in bytes.</summary>
    public ulong LowestLimitBytes { get; private set; }

    /// <summary>Gets the highest memory limit of the run, in bytes.</summary>
    public ulong HighestLimitBytes { get; private set; }

    /// <summary>Gets a value indicating whether the memory limit reached the Game Mode level in any sample.</summary>
    public bool GameModeLevelReached { get; private set; }

    /// <summary>Gets the highest thermal state of the run.</summary>
    public ThermalState HighestThermalState { get; private set; }

    /// <summary>Adds a sample that was taken after those added before.</summary>
    /// <param name="sample">The sample.</param>
    public void Add(MemorySample sample)
    {
        var budget = sample.Budget;
        if (SampleCount == 0)
        {
            _firstElapsed = sample.Elapsed;
            LowestLimitBytes = budget.LimitBytes;
        }

        Span = sample.Elapsed - _firstElapsed;
        PeakFootprintBytes = Math.Max(PeakFootprintBytes, budget.FootprintBytes);
        LowestLimitBytes = Math.Min(LowestLimitBytes, budget.LimitBytes);
        HighestLimitBytes = Math.Max(HighestLimitBytes, budget.LimitBytes);
        GameModeLevelReached |= budget.GameModeLevelReached;
        if (sample.ThermalState > HighestThermalState)
        {
            HighestThermalState = sample.ThermalState;
        }

        if (SampleCount == 0 || sample.ThermalState != _last.State)
        {
            _last = (sample.Elapsed - _firstElapsed, sample.ThermalState);
            if (_changes.Count < MaxThermalChanges)
            {
                _changes.Add(_last);
            }
            else
            {
                _laterChanges++;
            }
        }

        SampleCount++;
    }

    /// <summary>
    /// Follows the monitor from now on: adds its latest sample, if it has one, and every sample that
    /// it takes until the returned value is disposed.
    /// </summary>
    /// <param name="memory">The monitor.</param>
    /// <returns>What ends the following.</returns>
    public IDisposable Follow(MemoryMonitor memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        return new Following(this, memory);
    }

    /// <summary>Gives the run's memory and thermal lines, as a summary holds them.</summary>
    /// <returns>The lines.</returns>
    public IReadOnlyList<string> Lines()
    {
        if (SampleCount == 0)
        {
            return ["Memory and thermal state: no sample"];
        }

        return
        [
            $"Memory limit: lowest {Megabytes(LowestLimitBytes)}, highest {Megabytes(HighestLimitBytes)}",
            $"Game Mode level reached: {(GameModeLevelReached ? "yes" : "no")}",
            $"Peak memory footprint: {Megabytes(PeakFootprintBytes)}",
            $"Highest thermal state: {SteamGateTexts.Thermal(HighestThermalState)}",
            $"Thermal state over time: {Timeline()}",
        ];
    }

    // Whole megabytes, rounded down, as the Diagnostics page shows them.
    private static string Megabytes(ulong bytes) =>
        string.Create(CultureInfo.InvariantCulture, $"{bytes / MemoryLimitCheck.BytesPerMegabyte:N0} MB");

    private static string At((TimeSpan After, ThermalState State) change) =>
        $"{SteamGateTexts.Thermal(change.State)} at {SignalGate.Clock(change.After)}";

    private string Timeline()
    {
        var listed = string.Join(", ", _changes.Select(At));
        return _laterChanges switch
        {
            0 => listed,
            1 => $"{listed}, {At(_last)}",
            _ => string.Create(CultureInfo.InvariantCulture, $"{listed}, {_laterChanges - 1:N0} more, {At(_last)}"),
        };
    }

    private sealed class Following : IDisposable
    {
        private readonly GateRunMetrics _metrics;
        private MemoryMonitor? _memory;

        public Following(GateRunMetrics metrics, MemoryMonitor memory)
        {
            _metrics = metrics;
            _memory = memory;
            if (memory.Latest is { } latest)
            {
                metrics.Add(latest);
            }

            memory.Sampled += OnSampled;
        }

        public void Dispose()
        {
            if (_memory is { } memory)
            {
                memory.Sampled -= OnSampled;
                _memory = null;
            }
        }

        private void OnSampled(object? sender, EventArgs e)
        {
            if (_memory?.Latest is { } latest)
            {
                _metrics.Add(latest);
            }
        }
    }
}

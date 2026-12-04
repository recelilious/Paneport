// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;

namespace Paneport.Core.Memory;

/// <summary>
/// The shell's side of the memory governor: it follows the host's pressure and thermal events,
/// keeps the readout that the performance HUD shows, and asks the owners of caches to release them
/// when the pressure rises (docs/design/memory.md section 7).
/// </summary>
/// <remarks>
/// The app head creates one for the life of the app and calls <see cref="Refresh"/> once, which
/// picks up what changed before the host's events had a handler. From the first reading on, the
/// level and the thermal state follow the events only. Every member runs on the UI
/// thread, on which the host's events arrive. <see cref="MemoryMonitor"/> is not part of it: that
/// is the Diagnostics page's own timeline.
/// </remarks>
public sealed class MemoryWatch
{
    private const string LogSource = nameof(MemoryWatch);

    private readonly IRuntimeHost _host;
    private readonly ILog _log;
    private bool _failureLogged;

    /// <summary>Creates a watch that follows the host's events from now on.</summary>
    /// <param name="host">The host.</param>
    /// <param name="log">The log, which gets a line for each change of the level or the thermal state.</param>
    public MemoryWatch(IRuntimeHost host, ILog log)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(log);
        _host = host;
        _log = log;
        _host.EventReceived += OnHostEvent;
    }

    /// <summary>Raised after <see cref="Status"/>, <see cref="Pressure"/> or <see cref="Thermal"/> may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Raised when the pressure rose, with the new level: whoever owns a cache that can be rebuilt
    /// releases it, and at <see cref="MemoryPressure.Critical"/> everything that it can.
    /// </summary>
    public event EventHandler<MemoryPressure>? ReleaseRequested;

    /// <summary>Gets the memory pressure level.</summary>
    public MemoryPressure Pressure { get; private set; }

    /// <summary>Gets the thermal state.</summary>
    public ThermalState Thermal { get; private set; }

    /// <summary>
    /// Gets the latest reading, with the level and the thermal state of <see cref="Pressure"/> and
    /// <see cref="Thermal"/>; null while no reading succeeded.
    /// </summary>
    public MemoryStatus? Status { get; private set; }

    /// <summary>
    /// Reads the host's status now. The HUD calls it as often as it redraws its numbers. The first
    /// reading also gives the level and the thermal state; a later one gives the numbers only,
    /// because events that are still queued would otherwise take the level back.
    /// </summary>
    /// <returns>True when the host gave a reading.</returns>
    public bool Refresh()
    {
        if (Read() is not { } status)
        {
            return false;
        }

        var first = Status is null;
        Apply(status, first ? status.Pressure : Pressure, first ? status.Thermal : Thermal);
        return true;
    }

    private void OnHostEvent(object? sender, HostEventInfo hostEvent)
    {
        var pressure = Pressure;
        var thermal = Thermal;
        switch (hostEvent.Kind)
        {
            case MemoryEvents.PressureChanged when Enum.IsDefined((MemoryPressure)hostEvent.Code):
                pressure = (MemoryPressure)hostEvent.Code;
                break;
            case MemoryEvents.ThermalStateChanged when Enum.IsDefined((ThermalState)hostEvent.Code):
                thermal = (ThermalState)hostEvent.Code;
                break;
            default:
                return;
        }

        // The event says what changed; the reading gives the numbers that go with it. The events
        // arrive in order, so a reading that is already further is not taken for the level.
        Apply(Read(), pressure, thermal);
    }

    private MemoryStatus? Read()
    {
        try
        {
            return _host.GetMemoryStatus();
        }
        catch (NativeHostException exception)
        {
            if (!_failureLogged)
            {
                _failureLogged = true;
                _log.Write(LogLevel.Warning, LogSource, $"Reading the memory status failed with the status {exception.Status}.");
            }

            return null;
        }
    }

    private void Apply(MemoryStatus? reading, MemoryPressure pressure, ThermalState thermal)
    {
        var rose = pressure > Pressure;
        var pressureChanged = pressure != Pressure;
        var thermalChanged = thermal != Thermal;
        Pressure = pressure;
        Thermal = thermal;
        if ((reading ?? Status) is { } status)
        {
            Status = status with { Pressure = pressure, Thermal = thermal };
        }

        if (pressureChanged)
        {
            var headroom = Status is { } latest
                ? string.Create(CultureInfo.InvariantCulture, $", with {latest.Budget.AvailableBytes / MemoryLimitCheck.BytesPerMegabyte} MB of headroom")
                : string.Empty;
            _log.Write(
                pressure == MemoryPressure.Normal ? LogLevel.Information : LogLevel.Warning,
                LogSource,
                $"Memory pressure is now {Name(pressure)}{headroom}.");
        }

        if (thermalChanged)
        {
            _log.Write(LogLevel.Information, LogSource, $"The thermal state is now {Name(thermal)}.");
        }

        if (rose)
        {
            ReleaseRequested?.Invoke(this, pressure);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string Name(MemoryPressure pressure) => pressure switch
    {
        MemoryPressure.Normal => "normal",
        MemoryPressure.Warning => "warning",
        _ => "critical",
    };

    private static string Name(ThermalState thermal) => thermal switch
    {
        ThermalState.Nominal => "nominal",
        ThermalState.Fair => "fair",
        ThermalState.Serious => "serious",
        _ => "critical",
    };
}

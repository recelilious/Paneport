// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// What <c>pp_memory_get_status</c> reports of the app's memory and heat, from a reading taken
/// at the call. Sizes are in bytes. Version 1.10 of the interface added it.
/// </summary>
/// <param name="GameModeLevelReached">Whether the limit has reached the Game Mode level.</param>
/// <param name="Pressure">The memory pressure level.</param>
/// <param name="Thermal">The thermal state.</param>
/// <param name="SampleIntervalMilliseconds">How often the governor reads now.</param>
/// <param name="SampleCount">How many readings were recorded since the process started.</param>
/// <param name="LimitBytes">The memory limit now.</param>
/// <param name="AvailableBytes">The memory still available to the app.</param>
/// <param name="FootprintBytes">The app's footprint now.</param>
/// <param name="PeakFootprintBytes">The largest footprint that any reading saw.</param>
/// <param name="HighestLimitBytes">The highest limit that any reading saw.</param>
/// <param name="JitPoolBytes">The size of the authorized JIT code pool, or 0.</param>
/// <param name="PhysicalMemoryBytes">The physical memory size that the session reports to Windows, or 0 before a session started or with an unknown limit.</param>
public readonly record struct HostMemoryStatus(
    bool GameModeLevelReached,
    HostMemoryPressure Pressure,
    HostThermalState Thermal,
    uint SampleIntervalMilliseconds,
    uint SampleCount,
    ulong LimitBytes,
    ulong AvailableBytes,
    ulong FootprintBytes,
    ulong PeakFootprintBytes,
    ulong HighestLimitBytes,
    ulong JitPoolBytes,
    ulong PhysicalMemoryBytes);

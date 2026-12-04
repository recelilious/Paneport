// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// One entry of the governor's timeline (<c>pp_memory_sample_t</c>), which covers the readings
/// of 2 seconds: the largest footprint, the smallest available memory and the highest level and
/// state of them. Version 1.10 of the interface added it.
/// </summary>
/// <param name="ElapsedMilliseconds">When the entry's first reading was taken, after the first reading of all.</param>
/// <param name="LimitBytes">The limit of the entry's last reading.</param>
/// <param name="AvailableBytes">The smallest available memory.</param>
/// <param name="FootprintBytes">The largest footprint.</param>
/// <param name="Pressure">The highest memory pressure level.</param>
/// <param name="Thermal">The highest thermal state.</param>
/// <param name="GameModeLevelReached">Whether a reading of the entry had reached the Game Mode level.</param>
public readonly record struct HostMemorySample(
    ulong ElapsedMilliseconds,
    ulong LimitBytes,
    ulong AvailableBytes,
    ulong FootprintBytes,
    HostMemoryPressure Pressure,
    HostThermalState Thermal,
    bool GameModeLevelReached);

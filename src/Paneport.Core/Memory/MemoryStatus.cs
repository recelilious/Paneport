// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;

namespace Paneport.Core.Memory;

/// <summary>
/// What the host's governor knows of the app's memory and heat (<c>pp_memory_get_status</c>), from
/// a reading taken at the call: the data that the performance HUD shows. All sizes are in bytes.
/// </summary>
/// <param name="Budget">The memory limit, the memory still available, the footprint and the Game Mode flag.</param>
/// <param name="PeakFootprintBytes">The largest footprint that any reading saw.</param>
/// <param name="HighestLimitBytes">The highest limit that any reading saw.</param>
/// <param name="JitPoolBytes">The size of the authorized JIT code pool, which the footprint holds, or 0.</param>
/// <param name="PhysicalMemoryBytes">The physical memory size that the session reports to Windows, or 0 before a session started.</param>
/// <param name="Pressure">The memory pressure level.</param>
/// <param name="Thermal">The thermal state.</param>
public readonly record struct MemoryStatus(
    MemoryBudget Budget,
    ulong PeakFootprintBytes,
    ulong HighestLimitBytes,
    ulong JitPoolBytes,
    ulong PhysicalMemoryBytes,
    MemoryPressure Pressure,
    ThermalState Thermal)
{
    /// <summary>The version of the host interface that added <c>pp_memory_get_status</c>.</summary>
    public static HostAbiVersion AddedIn { get; } = new(1, 10);
}

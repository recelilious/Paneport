// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Memory;

/// <summary>
/// The kinds of the host's events that the memory group reports (<c>paneport/memory.h</c>,
/// C-0005 section 2). The values are those of <c>HostMemory</c> in Paneport.Interop.
/// </summary>
public static class MemoryEvents
{
    /// <summary>The memory pressure level changed; the code is the new <see cref="MemoryPressure"/>.</summary>
    public const uint PressureChanged = 5;

    /// <summary>The thermal state changed; the code is the new <see cref="Hosting.ThermalState"/>.</summary>
    public const uint ThermalStateChanged = 6;
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>The constants of the memory group of the host interface (<c>paneport/memory.h</c>).</summary>
public static class HostMemory
{
    /// <summary>
    /// The kind of the event that reports a change of the memory pressure level
    /// (<c>PP_EVENT_MEMORY_PRESSURE</c>); its code holds the new <see cref="HostMemoryPressure"/>.
    /// Version 1.10 added it.
    /// </summary>
    public const uint PressureEvent = 5;

    /// <summary>
    /// The kind of the event that reports a change of the thermal state
    /// (<c>PP_EVENT_THERMAL_STATE_CHANGED</c>); its code holds the new
    /// <see cref="HostThermalState"/>. Version 1.10 added it.
    /// </summary>
    public const uint ThermalStateEvent = 6;
}

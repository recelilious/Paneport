// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The memory pressure levels of the host's governor (<c>PP_MEMORY_PRESSURE_</c> values of
/// <c>paneport/memory.h</c>), which version 1.10 of the interface added.
/// </summary>
public enum HostMemoryPressure
{
    /// <summary>Enough headroom, and no report of pressure.</summary>
    Normal = 0,

    /// <summary>Little headroom is left, or the system reports pressure.</summary>
    Warning = 1,

    /// <summary>The app is close to its limit.</summary>
    Critical = 2,
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Memory;

/// <summary>
/// The memory pressure levels of the host's governor (C-0005 section 2), with the values of
/// <c>HostMemoryPressure</c> in Paneport.Interop.
/// </summary>
public enum MemoryPressure
{
    /// <summary>Enough headroom between the footprint and the limit.</summary>
    Normal,

    /// <summary>Little headroom is left: release what can be rebuilt.</summary>
    Warning,

    /// <summary>The app is close to its limit: release everything that can be.</summary>
    Critical,
}

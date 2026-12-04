// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The thermal states (<c>PP_THERMAL_STATE_</c> values of <c>paneport/memory.h</c>), with the
/// values of ProcessInfo's thermalState. Version 1.10 of the interface added them.
/// </summary>
public enum HostThermalState
{
    /// <summary>Within the normal range.</summary>
    Nominal = 0,

    /// <summary>Slightly warm.</summary>
    Fair = 1,

    /// <summary>Hot: iOS reduces performance.</summary>
    Serious = 2,

    /// <summary>Very hot: the device must cool down.</summary>
    Critical = 3,
}

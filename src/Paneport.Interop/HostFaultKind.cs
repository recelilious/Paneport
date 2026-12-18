// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The faults that <see cref="HostTestExports.PlantFault"/> plants on the calling thread
/// (<c>PP_TEST_FAULT_</c> values of <c>paneport/testing.h</c>). Version 1.18 of the interface added them.
/// </summary>
public enum HostFaultKind : uint
{
    /// <summary>A read inside the stress harness's guest reservation, which the harness's handler takes.</summary>
    InReservation = 1,

    /// <summary>A read of a page that nothing registered: no route takes it, and it ends the app.</summary>
    Unregistered = 2,

    /// <summary>A call of <c>abort()</c>, which ends the app.</summary>
    Abort = 3,
}

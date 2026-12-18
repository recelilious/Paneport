// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Gates;

/// <summary>
/// The .NET runtime that a signal gate run happened on, as the host decided it at start
/// (the <c>PP_TEST_FACT_CORECLR</c> start-up fact). The verdict differs between them
/// (docs/design/coreclr-signals.md section 14).
/// </summary>
public enum SignalGateRuntime
{
    /// <summary>Mono, the runtime of .NET for iOS 10 and earlier. The default, as in every run before L10.</summary>
    Mono,

    /// <summary>CoreCLR, the runtime of .NET for iOS 11, which resolves managed faults through its own exception port.</summary>
    CoreClr,
}

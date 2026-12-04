// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

/// <summary>
/// The first fault of a crash record of version 2: the fault that a guest or probe fault handler
/// was called for when the fault that the record describes came inside that handler.
/// </summary>
/// <param name="Signal">The first fault's signal number.</param>
/// <param name="SignalCode">The first fault's signal code (<c>si_code</c>).</param>
/// <param name="FaultAddress">The first fault's address (<c>si_addr</c>).</param>
/// <param name="ProgramCounter">The first fault's program counter.</param>
public sealed record CrashFirstFault(int Signal, int SignalCode, ulong FaultAddress, ulong ProgramCounter)
{
    /// <summary>Gets the signal's name on Darwin, such as <c>SIGSEGV</c>, or its number.</summary>
    public string SignalName => CrashSignalNames.Name(Signal);
}

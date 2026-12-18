// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The facts of the start-up check that C-0005 section 4 asks the device test to show
/// (<c>PP_TEST_FACT_</c> values of <c>paneport/testing.h</c>, read with
/// <see cref="HostTestExports.ReadStartupFacts"/>). Version 1.17 of the interface added them.
/// </summary>
[Flags]
public enum HostStartupFacts : uint
{
    /// <summary>No fact.</summary>
    None = 0,

    /// <summary>The host's constructor installed the last-resort handler for SIGSEGV when the library was loaded.</summary>
    LastResortSegv = 1U << 0,

    /// <summary>The same for SIGBUS.</summary>
    LastResortBus = 1U << 1,

    /// <summary>The same for SIGILL.</summary>
    LastResortIll = 1U << 2,

    /// <summary>The same for SIGFPE.</summary>
    LastResortFpe = 1U << 3,

    /// <summary>The same for SIGTRAP.</summary>
    LastResortTrap = 1U << 4,

    /// <summary>The same for SIGABRT.</summary>
    LastResortAbort = 1U << 5,

    /// <summary>The host decided that the .NET runtime is CoreCLR when <c>pp_init</c> ran.</summary>
    CoreClr = 1U << 8,

    /// <summary>The thread that called <c>pp_init</c> had an exception port for bad access then.</summary>
    ThreadBadAccessPort = 1U << 9,

    /// <summary>SIGUSR1 had a handler other than the dispatcher's when <c>pp_init</c> ran.</summary>
    Sigusr1Handler = 1U << 10,
}

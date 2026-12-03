// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Jit;

/// <summary>
/// Why the JIT provider's state is <see cref="JitState.Failed"/>, as the host reports it. The
/// values are those of the host's enum and of <c>HostJitFailure</c> in Paneport.Interop.
/// </summary>
public enum JitFailure
{
    /// <summary>No failure.</summary>
    None = 0,

    /// <summary>The memory limit allows less than the minimum pool.</summary>
    MemoryLimit = 1,

    /// <summary>The pool was not complete within 60 seconds of the request.</summary>
    PoolTimeout = 2,

    /// <summary>The debugger had not detached within 30 seconds of the detach command.</summary>
    DetachTimeout = 3,

    /// <summary>The debugger returned no region, or one that is not readable and executable only.</summary>
    RegionRefused = 4,

    /// <summary>A region's writable alias could not be made.</summary>
    Mapping = 5,

    /// <summary>The debugger left before the detach command.</summary>
    DebuggerLost = 6,

    /// <summary>The probe found a fault.</summary>
    Verification = 7,

    /// <summary>A thread, a reading of the flags or the memory limit, or a range failed in the system.</summary>
    SystemFailure = 8,
}

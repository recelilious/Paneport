// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Jit;

/// <summary>
/// The state of the host's JIT provider (<c>pp_jit_state_t</c>, C-0006 section 5). The values are
/// those of the host's enum and of <c>HostJitState</c> in Paneport.Interop.
/// </summary>
public enum JitState
{
    /// <summary>No debugger is attached, or only a foreign one is (<c>not_debugged</c>).</summary>
    NotDebugged = 0,

    /// <summary>The broker that this launch asked for is attached; no pool has been requested (<c>debugger_attached</c>).</summary>
    DebuggerAttached = 1,

    /// <summary>The pool is being requested (<c>requesting</c>).</summary>
    Requesting = 2,

    /// <summary>The pool is mapped; the debugger is detaching (<c>waiting_detach</c>).</summary>
    WaitingDetach = 3,

    /// <summary>The probe is running with no debugger attached (<c>verifying</c>).</summary>
    Verifying = 4,

    /// <summary>The pool is authorized and verified (<c>ready</c>).</summary>
    Ready = 5,

    /// <summary>A request, the detach, the probe or a timeout failed (<c>failed</c>). Leaving it needs a relaunch.</summary>
    Failed = 6,
}

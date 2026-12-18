// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Jit;

namespace Paneport.Core.ViewModels;

// The words of the JIT setup screen and of the Settings page's JIT block, in one place so that the
// two never disagree. The state names are those of C-0006 section 5, in the user's words first.
internal static class JitTexts
{
    public const string Unreadable = "Unknown (cannot be read)";

    // The contract's name of a state, as pp_jit_state_t's documentation spells it.
    public static string Name(JitState state) => state switch
    {
        JitState.NotDebugged => "not_debugged",
        JitState.DebuggerAttached => "debugger_attached",
        JitState.Requesting => "requesting",
        JitState.WaitingDetach => "waiting_detach",
        JitState.Verifying => "verifying",
        JitState.Ready => "ready",
        JitState.Failed => "failed",
        _ => "unknown",
    };

    public static string State(JitStatus? status) => status is not { } read
        ? Unreadable
        : read.State switch
        {
            JitState.NotDebugged => $"Not enabled ({Name(read.State)})",
            JitState.DebuggerAttached => $"StikDebug is attached ({Name(read.State)})",
            JitState.Requesting => $"Getting memory ({Name(read.State)})",
            JitState.WaitingDetach => $"Waiting for StikDebug to let go ({Name(read.State)})",
            JitState.Verifying => $"Checking the memory ({Name(read.State)})",
            JitState.Ready => $"Ready ({Name(read.State)})",
            JitState.Failed => $"Failed ({Name(read.State)})",
            _ => Unreadable,
        };

    public static string Message(JitStatus? status) => status is not { } read
        ? "Paneport cannot read the JIT state. The desktop head has no JIT, and a device host older than interface 1.3 cannot report it."
        : read.State switch
        {
            JitState.NotDebugged => "JIT is not enabled. Follow the steps above, then tap Enable JIT.",
            JitState.DebuggerAttached => "StikDebug is attached. Paneport is about to ask for memory that can run code.",
            JitState.Requesting => "Paneport is asking for memory that can run code. This takes a few seconds.",
            JitState.WaitingDetach => "The memory is mapped. Waiting for StikDebug to let go of Paneport.",
            JitState.Verifying => "Checking that the memory runs code. This takes a moment.",
            JitState.Ready => "JIT is ready until Paneport is closed.",
            JitState.Failed => "JIT could not be set up.",
            _ => "Paneport does not know this JIT state.",
        };

    // One plain sentence for the reason of a failure.
    public static string FailureReason(JitFailure failure) => failure switch
    {
        JitFailure.MemoryLimit => "iOS gives Paneport too little memory for the JIT pool, which needs at least 256 MiB and at most one eighth of the memory limit.",
        JitFailure.PoolTimeout => "StikDebug did not hand over all the memory within 60 seconds.",
        JitFailure.DetachTimeout => "StikDebug did not let go of Paneport within 30 seconds.",
        JitFailure.RegionRefused => "StikDebug handed over memory that Paneport cannot use.",
        JitFailure.Mapping => "Paneport could not map the memory that StikDebug handed over.",
        JitFailure.DebuggerLost => "StikDebug left before it had handed over the memory.",
        JitFailure.Verification => "The memory did not run code when Paneport tested it.",
        JitFailure.SystemFailure => "iOS refused a call that JIT setup needs.",
        _ => "JIT setup failed, and the host gave no reason.",
    };

    public const string FailureAdvice =
        "Close Paneport in the app switcher, open it again and tap Enable JIT again. If that does not help, close LocalDevVPN, StikDebug and Paneport, wait a moment, then turn LocalDevVPN on, open Paneport and tap Enable JIT.";
}

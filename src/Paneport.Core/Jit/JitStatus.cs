// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;

namespace Paneport.Core.Jit;

/// <summary>
/// What the host's JIT provider reports (<c>pp_jit_status_t</c>, C-0005 section 2): the state, the
/// reason of a failure, the two debugger flags and the figures of the request. The members are
/// those of <c>HostJitStatus</c> in Paneport.Interop, with the durations in milliseconds.
/// </summary>
/// <param name="State">The state.</param>
/// <param name="Failure">The reason of the failure; <see cref="JitFailure.None"/> unless the state is <see cref="JitState.Failed"/>.</param>
/// <param name="DebuggedSinceLaunch">Whether <c>CS_DEBUGGED</c> is set, which never clears.</param>
/// <param name="AttachedNow">Whether <c>P_TRACED</c> is set now.</param>
/// <param name="EnablerOpened">Whether this launch opened the enabler's URL.</param>
/// <param name="ForeignDebugger">Whether an attached debugger is not the broker that this launch asked for, such as Xcode's.</param>
/// <param name="RequestedMiB">The pool size that was asked for, in MiB; 0 before the request.</param>
/// <param name="PoolMiB">The pool size that was granted, in MiB.</param>
/// <param name="RegionsPlanned">The number of regions that the request plans.</param>
/// <param name="RegionsMapped">The number of regions that are mapped so far.</param>
/// <param name="InStateMilliseconds">The time in the current state.</param>
/// <param name="DebuggerAttachedMilliseconds">The time spent in <see cref="JitState.DebuggerAttached"/>.</param>
/// <param name="RequestingMilliseconds">The time spent in <see cref="JitState.Requesting"/>.</param>
/// <param name="WaitingDetachMilliseconds">The time spent in <see cref="JitState.WaitingDetach"/>.</param>
/// <param name="VerifyingMilliseconds">The time spent in <see cref="JitState.Verifying"/>.</param>
/// <param name="AuthorizationMilliseconds">The time from the request to <see cref="JitState.Ready"/>; 0 until then.</param>
public readonly record struct JitStatus(
    JitState State,
    JitFailure Failure,
    bool DebuggedSinceLaunch,
    bool AttachedNow,
    bool EnablerOpened,
    bool ForeignDebugger,
    uint RequestedMiB,
    uint PoolMiB,
    uint RegionsPlanned,
    uint RegionsMapped,
    ulong InStateMilliseconds,
    ulong DebuggerAttachedMilliseconds,
    ulong RequestingMilliseconds,
    ulong WaitingDetachMilliseconds,
    ulong VerifyingMilliseconds,
    ulong AuthorizationMilliseconds)
{
    /// <summary>Gets the version of the host interface that added the JIT group.</summary>
    public static HostAbiVersion AddedIn { get; } = new(1, 3);
}

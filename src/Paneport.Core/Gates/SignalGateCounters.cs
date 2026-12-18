// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Gates;

/// <summary>
/// What a run of the signal gate counted (L2 steps 12 and 13, docs/design/signals.md section 9).
/// </summary>
public sealed record SignalGateCounters
{
    /// <summary>
    /// Gets the runtime that the run happened on, as the host decided it. It decides which criteria the
    /// verdict applies: Mono passes managed faults to the runtime's handler through the dispatcher, and
    /// CoreCLR resolves them through its own exception port (docs/design/coreclr-signals.md section 14).
    /// </summary>
    public SignalGateRuntime Runtime { get; init; }

    /// <summary>Gets how long the run lasted.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Gets a value indicating whether the app stayed in the foreground for the whole run.</summary>
    public bool StayedInForeground { get; init; }

    /// <summary>Gets the managed null-reference exceptions that the loop threw.</summary>
    public ulong ExceptionsThrown { get; init; }

    /// <summary>Gets the managed null-reference exceptions that the loop caught.</summary>
    public ulong ExceptionsCaught { get; init; }

    /// <summary>
    /// Gets the reads through a null pointer, one for each exception that the loop threw. Each read
    /// is a managed fault that the dispatcher passes to the runtime.
    /// </summary>
    public ulong NullPointerReads { get; init; }

    /// <summary>Gets the null-reference exceptions that those reads raised and the run caught.</summary>
    public ulong NullPointerReadsCaught { get; init; }

    /// <summary>Gets the guest faults that the marked threads planted.</summary>
    public ulong GuestFaultsRaisedByMark { get; init; }

    /// <summary>Gets the guest faults that the guest path handled by the thread's mark.</summary>
    public ulong GuestFaultsHandledByMark { get; init; }

    /// <summary>
    /// Gets the guest faults planted in the reservation: those of the unmarked native threads and those of
    /// the managed threads (<see cref="ManagedReservationFaults"/>).
    /// </summary>
    public ulong GuestFaultsRaisedByAddress { get; init; }

    /// <summary>Gets the guest faults that the guest path handled by their address.</summary>
    public ulong GuestFaultsHandledByAddress { get; init; }

    /// <summary>Gets the faults that took a route they were not planted for.</summary>
    public ulong UnexpectedFaults { get; init; }

    /// <summary>Gets the faults that the dispatcher passed to the runtime's handler.</summary>
    public ulong RuntimeFaults { get; init; }

    /// <summary>
    /// Gets the garbage collections during the run. On Mono, the nursery collections, which generation 0
    /// counts, and the full collections, which generation 1, its highest, counts. On CoreCLR, which has
    /// three generations, every collection counts in generation 0, so that count alone is the total.
    /// </summary>
    public long GarbageCollections { get; init; }

    /// <summary>Gets the longest time between two heartbeats, the current gap included.</summary>
    public TimeSpan LongestHeartbeatGap { get; init; }

    /// <summary>Gets a value indicating whether the dispatcher still had all six signals at the end.</summary>
    public bool DispatcherInstalled { get; init; }

    /// <summary>Gets the faults that managed threads planted in the reservation through a host call; each makes a round trip through the runtime's port on CoreCLR.</summary>
    public ulong ManagedReservationFaults { get; init; }

    /// <summary>Gets how long each of those host calls took, from the call to the handler's return.</summary>
    public TimingSummary ReservationRoundTrips { get; init; } = TimingSummary.None;

    /// <summary>Gets the rounds that the thread control loop finished over its suspended threads.</summary>
    public ulong ThreadControlRounds { get; init; }

    /// <summary>Gets the thread control calls that failed, or that read back other registers than were written.</summary>
    public ulong ThreadControlFailures { get; init; }

    /// <summary>Gets how much the loop's worker threads counted during the run, which they can only do while they run.</summary>
    public ulong ThreadControlProgress { get; init; }

    /// <summary>Gets the ownership checks of the run (docs/design/signals.md section 15).</summary>
    public ulong OwnershipChecks { get; init; }

    /// <summary>Gets the ownership checks that failed.</summary>
    public ulong OwnershipFailures { get; init; }

    /// <summary>Gets what the first failed check named, such as a signal; empty when none failed.</summary>
    public string OwnershipFirstFailure { get; init; } = string.Empty;

    /// <summary>Gets the pause of each collection that the run forced on CoreCLR, from the runtime's total pause time.</summary>
    public TimingSummary CollectionPauses { get; init; } = TimingSummary.None;

    /// <summary>
    /// Gets the suspension time of each of those collections: the time of the call less the pause, which
    /// includes the restart after it (open question 8 of docs/design/coreclr-signals.md).
    /// </summary>
    public TimingSummary CollectionSuspensions { get; init; } = TimingSummary.None;
}

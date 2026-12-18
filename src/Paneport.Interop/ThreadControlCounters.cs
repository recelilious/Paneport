// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The counters of the thread control loop, as <c>pp_test_thread_control_loop_read</c> reports
/// them (version 1.18).
/// </summary>
/// <param name="Rounds">Rounds over all workers that the suspending thread finished.</param>
/// <param name="Failures">Calls that failed, or that read back other registers than they wrote.</param>
/// <param name="Progress">The sum of the workers' counts, which grows while they run.</param>
public readonly record struct ThreadControlCounters(ulong Rounds, ulong Failures, ulong Progress);

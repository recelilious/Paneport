// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>One scan of a run, or one that failed.</summary>
/// <param name="Time">When it ended, in UTC.</param>
/// <param name="SinceDetach">The time since the debugger detached, or null before that.</param>
/// <param name="Reason">Why it ran, such as <c>timer</c>, <c>JIT state Ready</c> or <c>entered the background</c>.</param>
/// <param name="Scan">What it found, or null when it failed.</param>
/// <param name="Failure">Why it failed, or null.</param>
public sealed record ScanEntry(DateTimeOffset Time, TimeSpan? SinceDetach, string Reason, RegionScan? Scan, string? Failure);

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Jit;

/// <summary>One change of the JIT state that the app observed, for the evidence record (C-0012 section 4).</summary>
/// <param name="Time">When the app observed it, in UTC.</param>
/// <param name="State">The state that it observed.</param>
public readonly record struct JitTimelineEntry(DateTimeOffset Time, JitState State);

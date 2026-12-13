// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>A change of the app's life cycle, or another moment worth a line.</summary>
/// <param name="Time">When it happened, in UTC.</param>
/// <param name="SinceDetach">The time since the debugger detached, or null before that.</param>
/// <param name="Text">What happened, in a few words.</param>
public sealed record MomentEntry(DateTimeOffset Time, TimeSpan? SinceDetach, string Text);

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// The kinds of the host's events that the session group reports (<c>pp_event_kind_t</c> in
/// <c>session.h</c>, C-0005 section 2).
/// </summary>
public static class SessionEvents
{
    /// <summary>The session ended, once, after its last thread; the code is 0 or the negative status that ended it.</summary>
    public const uint SessionEnded = 2;

    /// <summary>A process started; the handle names it.</summary>
    public const uint ProcessStarted = 3;

    /// <summary>A process ended or failed to start; the handle names it and the code is its exit code.</summary>
    public const uint ProcessExited = 4;
}

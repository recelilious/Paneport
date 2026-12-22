// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>What became of the cleanup of Valve's cached login state after a session (C-0007 section 3).</summary>
public enum SessionCleanupState
{
    /// <summary>
    /// None ran: no session ended yet, or the session could not be stopped, so that the next launch of the
    /// app cleans the prefix.
    /// </summary>
    NotRun,

    /// <summary>The cleaner failed with an exception, so what it deleted is not known.</summary>
    Threw,

    /// <summary>The cleaner ran to its end and gave its counts.</summary>
    Ran,
}

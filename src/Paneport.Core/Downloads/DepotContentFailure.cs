// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>Why depot content could not be had.</summary>
public enum DepotContentFailure
{
    /// <summary>There is no session with Steam, and the request needs one.</summary>
    Offline,

    /// <summary>No content server gave the content.</summary>
    ServersFailed,

    /// <summary>
    /// Every content server that was asked refuses the content (404, or 401 and 403 also with a
    /// fresh token), so that asking again soon gives the same answer.
    /// </summary>
    Refused,

    /// <summary>Steam grants the account no key or request code for the content.</summary>
    NotGranted,

    /// <summary>The content arrived damaged.</summary>
    Rejected,
}

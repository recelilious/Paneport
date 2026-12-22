// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What the check of a client folder before a Dock session gave.</summary>
/// <param name="Refusal">Null when the session may start, and else why it may not.</param>
/// <param name="Checked">The number of listed program files that were compared.</param>
/// <param name="Repaired">The number of them that were changed or missing and were unpacked again.</param>
/// <param name="Deleted">The number of program files that the list does not name and that were deleted.</param>
/// <param name="LinksSkipped">The number of links that were found and left alone.</param>
/// <param name="Reason">A plain sentence that says what happened; it holds no local path.</param>
public sealed record ClientCheckResult(
    ClientInstallRefusal? Refusal,
    int Checked,
    int Repaired,
    int Deleted,
    int LinksSkipped,
    string Reason)
{
    /// <summary>Gets a value that says whether a Dock session may start with this client folder.</summary>
    public bool MayStart => Refusal is null;
}

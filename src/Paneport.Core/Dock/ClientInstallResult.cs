// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What unpacking a client build into a prefix gave, or asking whether it is there.</summary>
/// <param name="Refusal">Null when the build is ready in the prefix, and else why it is not.</param>
/// <param name="Unpacked">True when the build was unpacked now, and false when it was ready already.</param>
/// <param name="Files">The number of files unpacked now.</param>
/// <param name="LeftOut">The number of package entries left out: the programs that never run, and what lies under the client's own data folders.</param>
/// <param name="Observed">What the build put into the prefix, when it is ready there, and else null.</param>
/// <param name="Reason">A plain sentence that says what happened; it holds no local path.</param>
public sealed record ClientInstallResult(
    ClientInstallRefusal? Refusal, bool Unpacked, int Files, int LeftOut, ClientInstallObservation? Observed, string Reason)
{
    /// <summary>Gets a value that says whether the build is ready in the prefix.</summary>
    public bool IsReady => Refusal is null;
}

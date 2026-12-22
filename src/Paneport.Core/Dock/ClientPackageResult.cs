// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What fetching one package gave.</summary>
/// <param name="Refusal">Null when the package is on storage and verified, and else why it is not.</param>
/// <param name="Fetched">True when the package was downloaded now, and false when a verified file was already there.</param>
/// <param name="Reason">A plain sentence that says what happened; it holds no local path.</param>
public sealed record ClientPackageResult(ClientPackageRefusal? Refusal, bool Fetched, string Reason)
{
    /// <summary>Gets a value that says whether the package is on storage and verified.</summary>
    public bool IsAccepted => Refusal is null;
}

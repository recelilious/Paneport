// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// Decides whether a package may be accepted. It accepts a package only when its build is pinned,
/// the file is pinned in that build, and both its size and its SHA-256 match (C-0007 section 6).
/// </summary>
/// <param name="table">The pin table.</param>
public sealed class ClientPackageVerifier(ClientPinTable table)
{
    /// <summary>Checks a package that was read in full.</summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="file">The served file name.</param>
    /// <param name="size">The size in bytes of the file as it was read.</param>
    /// <param name="sha256">The SHA-256 of those bytes, as hex digits in either case.</param>
    /// <returns>Null when the package is accepted, and else the reason it is refused.</returns>
    public ClientPackageRefusal? Check(string buildId, string file, long size, string sha256)
    {
        ArgumentNullException.ThrowIfNull(sha256);
        if (table.Find(buildId, file, out var pin) is { } refusal)
        {
            return refusal;
        }

        if (size != pin!.Size)
        {
            return ClientPackageRefusal.SizeMismatch;
        }

        return string.Equals(sha256, pin.Sha256, StringComparison.OrdinalIgnoreCase)
            ? null
            : ClientPackageRefusal.HashMismatch;
    }
}

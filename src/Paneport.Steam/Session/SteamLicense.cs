// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam.Session;

// One license of the account as Steam sent it: the package, the token that PICS asks for the
// package's information with, who owns it and what its flags say. The access token and the owner
// are never logged.
internal sealed record SteamLicense(uint PackageId, ulong AccessToken, uint OwnerAccountId, SteamLicenseFlags Flags)
{
    // Whether the license gives the account its content: nobody else owns it (an owner of 0 means
    // none is named), and its flags are neither unusable nor borrowed (library-and-downloads.md
    // section 3).
    public bool Counts(uint ownAccountId) =>
        Flags == SteamLicenseFlags.None && (OwnerAccountId == 0 || OwnerAccountId == ownAccountId);
}

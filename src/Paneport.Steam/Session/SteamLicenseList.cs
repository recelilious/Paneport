// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam.Session;

// The license list that Steam sent, with the account ID of the session that got it, which decides
// whose a license is. It lives in memory only and is forgotten at logoff.
internal sealed record SteamLicenseList(uint OwnAccountId, IReadOnlyList<SteamLicense> Licenses)
{
    public int Count => Licenses.Count;

    // The licenses that count, in the order that Steam sent them.
    public IEnumerable<SteamLicense> Counting() => Licenses.Where(license => license.Counts(OwnAccountId));
}

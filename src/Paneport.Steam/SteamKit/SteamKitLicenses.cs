// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Steam.Session;
using SteamKit2;

namespace Paneport.Steam.SteamKit;

// Turns SteamKit2's licenses into the service's own, which is the only place that knows
// ELicenseFlags (library-and-downloads.md section 3). The decision is a pure function so that the
// tests reach every flag.
internal static class SteamKitLicenses
{
    // The flags that say a license no longer, or not yet, gives its content. RegionRestrictionExpired
    // is none of them: it says that a restriction to a region has ended, not that the license has.
    private const ELicenseFlags UnusableMask =
        ELicenseFlags.RenewalFailed
        | ELicenseFlags.Pending
        | ELicenseFlags.Expired
        | ELicenseFlags.CancelledByUser
        | ELicenseFlags.CancelledByAdmin
        | ELicenseFlags.CancelledByFriendlyFraudLock
        | ELicenseFlags.NotActivated
        | ELicenseFlags.PendingRefund
        | ELicenseFlags.CancelledByPartner;

    public static SteamLicenseFlags Map(ELicenseFlags flags)
    {
        var result = SteamLicenseFlags.None;
        if ((flags & UnusableMask) != 0)
        {
            result |= SteamLicenseFlags.Unusable;
        }

        if ((flags & ELicenseFlags.Borrowed) != 0)
        {
            result |= SteamLicenseFlags.Borrowed;
        }

        return result;
    }

    // What the log says about a license list: how many licenses count, and why the others do not. It
    // holds numbers and the names of flags only, no package and no account.
    public static string Summarize(IEnumerable<(ELicenseFlags Flags, uint Owner)> licenses, uint ownAccountId)
    {
        ArgumentNullException.ThrowIfNull(licenses);
        var total = 0;
        var others = 0;
        var ruledOut = 0;
        var flagCounts = new SortedDictionary<uint, int>();
        foreach (var (flags, owner) in licenses)
        {
            total++;
            if (owner != 0 && owner != ownAccountId)
            {
                others++;
                continue;
            }

            if (Map(flags) != SteamLicenseFlags.None)
            {
                ruledOut++;
            }

            for (var bits = (uint)flags; bits != 0; bits &= bits - 1)
            {
                var bit = bits & (~bits + 1);
                flagCounts[bit] = flagCounts.GetValueOrDefault(bit) + 1;
            }
        }

        var names = flagCounts.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{NameOf(entry.Key)} {entry.Value}"));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Of {total} licenses {total - others - ruledOut} count, {others} belong to another account, and {ruledOut} of the account's own are ruled out by a flag. Flags of its own: {(flagCounts.Count == 0 ? "none" : string.Join(", ", names))}.");
    }

    public static SteamLicense Copy(SteamApps.LicenseListCallback.License license)
    {
        ArgumentNullException.ThrowIfNull(license);
        return new SteamLicense(license.PackageID, license.AccessToken, license.OwnerAccountID, Map(license.LicenseFlags));
    }

    // The name of one flag, or its value when this SteamKit2 has no name for it.
    private static string NameOf(uint bit) =>
        Enum.GetName((ELicenseFlags)bit) ?? string.Create(CultureInfo.InvariantCulture, $"0x{bit:X}");
}

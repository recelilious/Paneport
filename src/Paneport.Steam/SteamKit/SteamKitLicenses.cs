// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Steam.Session;
using SteamKit2;

namespace Paneport.Steam.SteamKit;

// Turns SteamKit2's licenses into the service's own, which is the only place that knows
// ELicenseFlags (library-and-downloads.md section 3). The decision is a pure function so that the
// tests reach every flag.
internal static class SteamKitLicenses
{
    // The flags that say a license no longer, or not yet, gives its content.
    private const ELicenseFlags UnusableMask =
        ELicenseFlags.RenewalFailed
        | ELicenseFlags.Pending
        | ELicenseFlags.Expired
        | ELicenseFlags.CancelledByUser
        | ELicenseFlags.CancelledByAdmin
        | ELicenseFlags.RegionRestrictionExpired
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

    public static SteamLicense Copy(SteamApps.LicenseListCallback.License license)
    {
        ArgumentNullException.ThrowIfNull(license);
        return new SteamLicense(license.PackageID, license.AccessToken, license.OwnerAccountID, Map(license.LicenseFlags));
    }
}

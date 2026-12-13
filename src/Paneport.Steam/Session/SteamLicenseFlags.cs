// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam.Session;

// What a license's flags say about whether it gives its owner the content. The SteamKit2 adapter
// maps SteamKit2's ELicenseFlags to these two, so that the rest of the service needs no SteamKit2
// type (library-and-downloads.md section 3).
[Flags]
internal enum SteamLicenseFlags
{
    None = 0,

    // The license is renewal-failed, pending, expired, cancelled, region-expired, fraud-locked, not
    // activated, pending a refund or cancelled by a partner.
    Unusable = 1,

    // Family sharing lends the license; it belongs to another account (C-0007 section 7).
    Borrowed = 2,
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>Why a Dock title does not start, found before anything is changed (<c>docs/design/dock-host.md</c> section 4.1).</summary>
public enum DockRefusal
{
    /// <summary>A 32-bit title that uses the Steam API, which C-0007 section 6 does not support yet.</summary>
    ThirtyBitSteam,

    /// <summary>Another 32-bit title.</summary>
    ThirtyBit,

    /// <summary>The pin table of this app version holds no build of Valve's client.</summary>
    NoSupportedBuild,

    /// <summary>No sign-in is saved.</summary>
    NotSignedIn,

    /// <summary>Packages of the supported build are not on storage; the title page offers to download them.</summary>
    PackagesMissing,

    /// <summary>The saved sign-in or the packages could not be read.</summary>
    CheckFailed,
}

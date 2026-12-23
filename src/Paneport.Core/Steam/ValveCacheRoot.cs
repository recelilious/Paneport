// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>Where a <see cref="ValveCacheEntry"/> lies: what its folder is relative to.</summary>
public enum ValveCacheRoot
{
    /// <summary>The folder of Valve's client inside the prefix.</summary>
    ClientFolder,

    /// <summary>Each Wine user folder, <c>drive_c/users/&lt;name&gt;</c>.</summary>
    WineUserFolder,
}

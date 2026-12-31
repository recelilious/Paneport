// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>Whether Steam's app information holds a key.</summary>
public enum SteamKeyState
{
    /// <summary>
    /// The information was not read whole, so nothing says that the key is not there. It is the
    /// first value, so that an answer that nobody set says the least.
    /// </summary>
    NotRead,

    /// <summary>The information was read whole and does not hold the key.</summary>
    NotFound,

    /// <summary>The information holds the key.</summary>
    Found,
}

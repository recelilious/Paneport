// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Security;

/// <summary>What a read of the saved sign-in's account name found.</summary>
public enum SavedAccountNameState
{
    /// <summary>No sign-in is saved.</summary>
    NothingSaved,

    /// <summary>The name was read.</summary>
    Known,

    /// <summary>Something may be saved, and its name could not be read.</summary>
    Unreadable,
}

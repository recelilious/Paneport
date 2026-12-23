// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>How handing the saved Steam token to the Dock host's channel ended.</summary>
public enum DockTokenHandover
{
    /// <summary>The channel keeps the token for the Dock host.</summary>
    HandedOver,

    /// <summary>No sign-in is saved, so the user has to sign in first.</summary>
    NothingSaved,

    /// <summary>This build has no Dock host to give a token to.</summary>
    NoChannel,

    /// <summary>The saved sign-in could not be read or is not whole, or the channel refused the token; the log has the kind of failure.</summary>
    Failed,
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>How <see cref="IDockSteamHandoff.HandTokenOverAsync"/> ended.</summary>
public enum DockTokenHandover
{
    /// <summary>The host keeps the token for the Dock host.</summary>
    HandedOver,

    /// <summary>No sign-in is saved.</summary>
    NothingSaved,

    /// <summary>This build has no Dock host to give a token to.</summary>
    NoChannel,

    /// <summary>The saved sign-in could not be read, or the host refused the token.</summary>
    Failed,
}

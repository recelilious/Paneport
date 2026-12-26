// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// The memory that Metal has allocated for the app. The iOS head implements it over the system's
/// graphics device.
/// </summary>
public interface IGraphicsMemory
{
    /// <summary>Reads how much is allocated now.</summary>
    /// <returns>
    /// The bytes of all the resources that Metal has allocated for the app, or null when the system
    /// has no graphics device.
    /// </returns>
    ulong? Read();
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

/// <summary>Finds the install folder and content of an installed Steam title.</summary>
public interface ISteamInstalls
{
    /// <summary>Finds an installed title.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The install, or null when the title has no readable app manifest.</returns>
    Task<SteamInstall?> FindAsync(uint appId, CancellationToken cancellationToken);
}

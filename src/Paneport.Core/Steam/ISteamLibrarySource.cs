// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// The account's library as Steam knows it, through Paneport.Steam
/// (<c>docs/design/library-and-downloads.md</c> section 3).
/// </summary>
public interface ISteamLibrarySource
{
    /// <summary>
    /// Raised on any thread when the account's licenses changed during a logon. The list that Steam
    /// sends after each logon raises nothing, because a read waits for it.
    /// </summary>
    event EventHandler? LicensesChanged;

    /// <summary>Reads the licenses, the packages and the apps.</summary>
    /// <param name="cancellationToken">Cancels the sync.</param>
    /// <returns>The apps that the account owns itself and that have Windows depots.</returns>
    /// <exception cref="SteamStepException">Steam could not be asked; the message says why.</exception>
    Task<SteamLibrarySnapshot> GetLibraryAsync(CancellationToken cancellationToken);

    /// <summary>Reads one app of the library again, so that an install or an update starts from current manifests.</summary>
    /// <param name="appId">The app's ID.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The app, or null when the account does not own it or it has no Windows depot.</returns>
    /// <exception cref="SteamStepException">Steam could not be asked; the message says why.</exception>
    Task<SteamOwnedApp?> GetAppAsync(uint appId, CancellationToken cancellationToken);
}

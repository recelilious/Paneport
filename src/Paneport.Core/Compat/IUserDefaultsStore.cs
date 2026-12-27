// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Compat;

/// <summary>
/// Keeps the user's defaults (C-0008 section 1), which never leave the device.
/// </summary>
/// <remarks>
/// The iOS head keeps them in <c>defaults.json</c> in the settings folder of C-0004 section 4
/// (<see cref="FileUserDefaultsStore"/>).
/// </remarks>
public interface IUserDefaultsStore
{
    /// <summary>Loads the defaults.</summary>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>
    /// The saved defaults, or <see cref="UserDefaults.Empty"/> when none were saved or they cannot be read.
    /// </returns>
    Task<UserDefaults> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads the saved defaults, applies a change and saves the result, with no other load or save in
    /// between. It fails, and changes nothing, when the file cannot be read.
    /// </summary>
    /// <param name="change">Gives the defaults to save from the saved ones. It runs on any thread.</param>
    /// <param name="cancellationToken">Cancels the update before it replaces the saved defaults.</param>
    /// <returns>A task that completes when the defaults are saved.</returns>
    Task UpdateAsync(Func<UserDefaults, UserDefaults> change, CancellationToken cancellationToken);
}

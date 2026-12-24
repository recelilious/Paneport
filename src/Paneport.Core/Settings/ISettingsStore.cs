// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Settings;

/// <summary>
/// Keeps the app settings.
/// </summary>
/// <remarks>
/// The iOS head keeps them in a file in the settings folder of C-0004 section 4
/// (<see cref="FileSettingsStore"/>); the desktop head keeps them in memory for one run.
/// </remarks>
public interface ISettingsStore
{
    /// <summary>Loads the settings.</summary>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The saved settings, or <see cref="AppSettings.Default"/> when none were saved.</returns>
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Saves the settings, replacing the saved ones.</summary>
    /// <param name="settings">The settings to save.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes when the settings are saved.</returns>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the saved settings, applies a change and saves the result, with no other load or save in
    /// between, so that a page writes only its own settings. It fails, and changes nothing, when the
    /// file cannot be read. A file whose content is not valid counts as the defaults, as it does at a
    /// load, and is replaced.
    /// </summary>
    /// <param name="change">Gives the settings to save from the saved ones. It runs on any thread.</param>
    /// <param name="cancellationToken">Cancels the update before it replaces the saved settings.</param>
    /// <returns>A task that completes when the settings are saved.</returns>
    Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken);
}

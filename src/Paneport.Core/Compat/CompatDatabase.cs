// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Compat;

/// <summary>
/// The compatibility database (C-0008): the bundled snapshot, the user's defaults and the device
/// layer, merged under the precedence rules of C-0008 section 1, and for a Steam title what the
/// phone works out of what Steam said of it (C-0007 section 5).
/// </summary>
/// <remarks>Each app head creates it over its own folders.</remarks>
public sealed class CompatDatabase
{
    /// <summary>Creates the database over its layers.</summary>
    /// <param name="bundled">The bundled snapshot.</param>
    /// <param name="device">The device layer, which the caller owns and disposes.</param>
    /// <param name="userDefaults">The user's defaults, or null where nothing can set any.</param>
    /// <param name="steamFacts">
    /// What Steam said of the installed titles, or null where there is no Steam library. Without it
    /// only a bundled entry gives a Steam title a program and another CEG value than unknown.
    /// </param>
    public CompatDatabase(
        BundledSnapshot bundled,
        DeviceLayerStore device,
        IUserDefaultsStore? userDefaults = null,
        InstalledSteamFactsSource? steamFacts = null)
    {
        ArgumentNullException.ThrowIfNull(bundled);
        ArgumentNullException.ThrowIfNull(device);
        Bundled = bundled;
        Device = device;
        UserDefaults = userDefaults;
        SteamFacts = steamFacts;
    }

    /// <summary>Gets the bundled snapshot.</summary>
    public BundledSnapshot Bundled { get; }

    /// <summary>Gets the device layer, which also saves entries.</summary>
    public DeviceLayerStore Device { get; }

    /// <summary>Gets the store of the user's defaults, or null where there is none.</summary>
    public IUserDefaultsStore? UserDefaults { get; }

    private InstalledSteamFactsSource? SteamFacts { get; }

    /// <summary>Reads the user's defaults alone, for what belongs to no title.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The defaults; nothing is set where there is no store.</returns>
    public Task<UserDefaults> LoadUserDefaultsAsync(CancellationToken cancellationToken) =>
        UserDefaults?.LoadAsync(cancellationToken) ?? Task.FromResult(Compat.UserDefaults.Empty);

    /// <summary>Reads the layers of a title and merges them.</summary>
    /// <param name="id">The title's identity.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>
    /// Both files and the effective settings. A title with no entry runs with the schema defaults and
    /// shows as untested (C-0008 section 1).
    /// </returns>
    /// <exception cref="IOException">
    /// A file cannot be read. Its message can hold a local path, so a caller logs only its type.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    /// A file cannot be opened, such as when a folder has its name. Its message can hold a local path,
    /// so a caller logs only its type.
    /// </exception>
    public async Task<CompatTitle> LoadAsync(TitleId id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        var bundledLoad = Bundled.LoadAsync(id, cancellationToken);
        var deviceLoad = Device.LoadAsync(id, cancellationToken);
        var defaultsLoad = LoadUserDefaultsAsync(cancellationToken);
        var factsLoad = id.SteamAppId is { } appId && SteamFacts is { } source
            ? source.ReadAsync(appId, cancellationToken)
            : Task.FromResult<InstalledSteamFacts?>(null);
        await Task.WhenAll(bundledLoad, deviceLoad, defaultsLoad, factsLoad).ConfigureAwait(false);
        var bundled = await bundledLoad.ConfigureAwait(false);
        var device = await deviceLoad.ConfigureAwait(false);
        var defaults = await defaultsLoad.ConfigureAwait(false);
        var steam = await factsLoad.ConfigureAwait(false) is { } facts ? SteamFactsLayer.Of(facts) : null;

        // Where the bundle holds an entry for the title, that entry alone names the program, also
        // when this build cannot read it (C-0008 section 5).
        if (bundled.Status != TitleEntryStatus.Missing && steam is not null)
        {
            steam = steam with { Program = null };
        }

        return new CompatTitle(bundled, device, CompatPrecedence.MergeWithSteamFacts(id, bundled.Entry, device.Entry, defaults, steam))
        {
            Defaults = defaults,
            SteamFacts = steam,
        };
    }
}

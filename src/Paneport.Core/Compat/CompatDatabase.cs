// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Settings;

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
    /// <param name="phoneLanguage">
    /// The phone's first language, such as <c>ja-JP</c> or <c>zh-Hans-AU</c>, or null where it is not known.
    /// It gives <see cref="AutomaticLocale"/>.
    /// </param>
    public CompatDatabase(
        BundledSnapshot bundled,
        DeviceLayerStore device,
        IUserDefaultsStore? userDefaults = null,
        InstalledSteamFactsSource? steamFacts = null,
        string? phoneLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(bundled);
        ArgumentNullException.ThrowIfNull(device);
        Bundled = bundled;
        Device = device;
        UserDefaults = userDefaults;
        SteamFacts = steamFacts;
        AutomaticLocale = LocaleOption.ForPhone(phoneLanguage)?.Tag ?? AppSettings.Default.Locale;
    }

    /// <summary>
    /// Gets the language of the programs where the user, the reviewed entry and the title's own settings
    /// name none: the phone's first language where the app offers it, else <c>en-US</c>. Old programs read
    /// their texts by the code page of the language, and show broken letters in another one.
    /// </summary>
    public string AutomaticLocale { get; }

    /// <summary>Gets the bundled snapshot.</summary>
    public BundledSnapshot Bundled { get; }

    /// <summary>Gets the device layer, which also saves entries.</summary>
    public DeviceLayerStore Device { get; }

    /// <summary>Gets the store of the user's defaults, or null where there is none.</summary>
    public IUserDefaultsStore? UserDefaults { get; }

    private InstalledSteamFactsSource? SteamFacts { get; }

    // The language in force by a title's effective settings, or by the user's defaults where no title is
    // meant.
    internal string LocaleOf(PlaySettings? play) => play?.Locale ?? AutomaticLocale;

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

    /// <summary>
    /// Keeps whether the user chose to start a Steam title without Steam (C-0008 section 5), in the
    /// title's device entry. Everything else in the entry stays; a title without one gets one when
    /// the choice is made.
    /// </summary>
    /// <param name="id">A Steam title's identity.</param>
    /// <param name="chosen">True to choose it; false to take the choice back.</param>
    /// <param name="cancellationToken">Cancels the change before the file is replaced.</param>
    /// <returns>
    /// False when the title's device entry is one that this build cannot read, such as one that a
    /// newer build wrote. It stays as it is, because a new one would lose what it holds.
    /// </returns>
    /// <exception cref="ArgumentException">The title is not from Steam.</exception>
    /// <exception cref="IOException">
    /// A file cannot be read or replaced; the old one stays. Its message can hold a local path,
    /// so a caller logs only its type.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    /// A file cannot be read or replaced; the old one stays. Its message can hold a local path,
    /// so a caller logs only its type.
    /// </exception>
    public async Task<bool> ChooseWithoutSteamAsync(TitleId id, bool chosen, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (id.Source != TitleSource.Steam)
        {
            throw new ArgumentException("Only a Steam title can be started without Steam.", nameof(id));
        }

        var slug = (await Bundled.LoadAsync(id, cancellationToken).ConfigureAwait(false)).Entry?.Id.Slug;
        var readable = true;
        await Device.ChangeReadAsync(
            id,
            loaded =>
            {
                readable = loaded.Status != TitleEntryStatus.Rejected;

                // Taking the choice back makes no entry where there is none.
                var written = readable && (chosen || loaded.Entry is not null);
                return written && OwnEntry.For(id, loaded.Entry, slug) is { } entry
                    ? entry with { WithoutSteam = chosen ? true : null }
                    : null;
            },
            cancellationToken).ConfigureAwait(false);
        return readable;
    }

    /// <summary>
    /// Keeps the program that the user chose for a Steam title (C-0008 section 5), as the
    /// <c>executable</c> of the title's device entry: the path alone. The title's own program, the
    /// bundled entry's or without one Steam's, is kept as no choice. A change drops the stored
    /// markers and architecture, which are those of the other program.
    /// </summary>
    /// <param name="id">A Steam title's identity.</param>
    /// <param name="program">
    /// The program, relative to the install folder, or null to take the choice back.
    /// </param>
    /// <param name="cancellationToken">Cancels the change before the file is replaced.</param>
    /// <returns>
    /// False when the title's device entry is one that this build cannot read. It stays as it is.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// The title is not from Steam, or the program is not a relative path.
    /// </exception>
    /// <exception cref="IOException">
    /// A file cannot be read or replaced; the old one stays. Its message can hold a local path,
    /// so a caller logs only its type.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    /// A file cannot be read or replaced; the old one stays. Its message can hold a local path,
    /// so a caller logs only its type.
    /// </exception>
    public async Task<bool> ChooseProgramAsync(TitleId id, string? program, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (id.Source != TitleSource.Steam)
        {
            throw new ArgumentException("Only a Steam title's program is chosen this way.", nameof(id));
        }

        if (program is not null && !TitleEntryRules.IsRelativePath(program))
        {
            throw new ArgumentException("The program is not a path in the title's folder.", nameof(program));
        }

        var title = await LoadAsync(id, cancellationToken).ConfigureAwait(false);
        var chosen = program is null || program == title.OwnProgram ? null : new ExecutableSpec { Path = program };
        var slug = title.Bundled.Entry?.Id.Slug;
        var readable = true;
        await Device.ChangeReadAsync(
            id,
            loaded =>
            {
                readable = loaded.Status != TitleEntryStatus.Rejected;

                // Taking the choice back makes no entry where there is none.
                var written = readable && (chosen is not null || loaded.Entry is not null);
                return written && OwnEntry.For(id, loaded.Entry, slug) is { } entry && entry.Executable != chosen
                    ? entry with { Executable = chosen, Drm = null, Architecture = null }
                    : null;
            },
            cancellationToken).ConfigureAwait(false);
        return readable;
    }
}

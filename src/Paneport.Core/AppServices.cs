// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Diagnostics;
using Paneport.Core.Files;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Saves;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core;

/// <summary>
/// The services that an app head provides to the shell. Each head creates them in its
/// composition root: the desktop head with fakes, the iOS head with the device implementations.
/// </summary>
public sealed class AppServices
{
    /// <summary>Collects the services.</summary>
    /// <param name="host">The native runtime host.</param>
    /// <param name="library">The library of titles.</param>
    /// <param name="steam">The Steam service.</param>
    /// <param name="settings">The settings store.</param>
    /// <param name="userDefaults">The user's defaults, the one store that the compatibility database reads too.</param>
    /// <param name="tokens">The token store.</param>
    /// <param name="log">The log.</param>
    /// <param name="diagnostics">What the Diagnostics page reads besides the host.</param>
    /// <param name="jit">The JIT flow, which the head creates once for the life of the app.</param>
    public AppServices(
        IRuntimeHost host,
        ILibraryService library,
        ISteamService steam,
        ISettingsStore settings,
        IUserDefaultsStore userDefaults,
        ITokenStore tokens,
        ILog log,
        DiagnosticsSources diagnostics,
        JitFlow jit)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(userDefaults);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(jit);
        Host = host;
        Library = library;
        Steam = steam;
        Settings = settings;
        UserDefaults = userDefaults;
        Tokens = tokens;
        Log = log;
        Diagnostics = diagnostics;
        Jit = jit;
    }

    /// <summary>Gets the native runtime host.</summary>
    public IRuntimeHost Host { get; }

    /// <summary>Gets the library of titles.</summary>
    public ILibraryService Library { get; }

    /// <summary>Gets the Steam service.</summary>
    public ISteamService Steam { get; }

    /// <summary>Gets the settings store.</summary>
    public ISettingsStore Settings { get; }

    /// <summary>Gets the store of the user's defaults for all titles.</summary>
    public IUserDefaultsStore UserDefaults { get; }

    /// <summary>
    /// Gets the token store. No page uses it yet; Steam sign-in is its first user (M2.3).
    /// </summary>
    public ITokenStore Tokens { get; }

    /// <summary>Gets the log.</summary>
    public ILog Log { get; }

    /// <summary>Gets what the Diagnostics page reads besides the host.</summary>
    public DiagnosticsSources Diagnostics { get; }

    /// <summary>Gets the JIT flow, which the JIT setup page and the Settings page follow.</summary>
    public JitFlow Jit { get; }

    /// <summary>
    /// Gets what imports and runs games, or null in a head or a test that has none.
    /// </summary>
    public GameServices? Games { get; init; }

    // The language of the programs where the user chose none, which the compatibility database holds, for
    // the pages that do not get the database. Without games there is no database that the phone's language
    // reached.
    internal string AutomaticLocale => Games?.Compat.AutomaticLocale ?? AppSettings.Default.Locale;

    /// <summary>
    /// Gets what says whether the app is in front, or null where nothing says it, which counts as always
    /// active.
    /// </summary>
    public IAppPresence? Presence { get; init; }

    /// <summary>
    /// Gets when each title was last used, by which the native shelf orders them, or null in a head or
    /// a test that keeps none.
    /// </summary>
    public ILastUsedStore? LastUsed { get; init; }

    private PlayedPrefixNotes? _prefixNotes;

    /// <summary>
    /// Gets what notes the Windows files of titles that were played before a start noted them, or null in a
    /// head or a test that has no games or keeps no times of use.
    /// </summary>
    public PlayedPrefixNotes? PrefixNotes =>
        _prefixNotes ??= Games is { } games && LastUsed is { } used
            ? new PlayedPrefixNotes(games.Compat, used, Settings, games.Importer.HasOwnWindowsFiles, Log)
            : null;

    /// <summary>
    /// Gets what puts a text in the phone's clipboard, or null in a head or a test that has none.
    /// </summary>
    public ITextClipboard? TextClipboard { get; init; }

    private PresetPages? _presetPages;

    // What the pages of the control presets are made of, or null in a head or a test that keeps no presets. The
    // copied preset is one for the app, so this is made once.
    internal PresetPages? PresetPages =>
        _presetPages ??= Games is { Importer.Presets: { } presets } games
            ? new PresetPages(
                new ControlPresetLibrary(games.Compat, presets, Log), new ControlPresetDesk(), TextClipboard)
            : null;

    /// <summary>
    /// Gets what the pages need to show the Steam library, or null in a head or a test that has none.
    /// </summary>
    public SteamLibraryServices? SteamLibrary { get; init; }

    /// <summary>
    /// Gets what signs the Steam session off before the Dock host signs in and logs on again after
    /// the game session (C-0007 section 4), for the launch wiring of the Dock host; by default
    /// <see cref="NoDockSteamHandoff"/>.
    /// </summary>
    public IDockSteamHandoff DockSteam { get; init; } = new NoDockSteamHandoff();

    /// <summary>
    /// Gets what deletes the login state that Valve's client may cache inside the prefixes (C-0007
    /// section 3): at the app's launch, after a session and at sign-out. By default
    /// <see cref="NoValveClientCacheCleaner"/>.
    /// </summary>
    public IValveClientCacheCleaner ValveCache { get; init; } = new NoValveClientCacheCleaner();

    /// <summary>
    /// Gets what the About section and the open-source licenses screen read; by default a version
    /// that is not known and no notices.
    /// </summary>
    public AboutSources About { get; init; } = AboutSources.None;

    /// <summary>
    /// Gets what exports the games' save files to the Saves folder, which the Game saves section of
    /// Settings uses, or null in a head or a test that has no prefixes.
    /// </summary>
    public ISaveExporter? SaveExporter { get; init; }

    private SavesSection? _saves;

    /// <summary>
    /// Gets the export of the saves, one for the app, so that a page that was left finds its export again.
    /// </summary>
    public SavesSection Saves => _saves ??= CreateSaves();

    private SavesSection CreateSaves()
    {
        var saves = new SavesSection(SaveExporter, Log);
        if (Games is { Controller: var controller })
        {
            controller.Started += (_, _) => saves.Forget();
            controller.Finished += (_, _) => saves.Forget();
        }

        return saves;
    }

    /// <summary>
    /// Gets what works on files for the Files tab, or null in a head or a test that has no file manager.
    /// </summary>
    public FileManager? Files { get; init; }

    /// <summary>
    /// Gets the pages of iOS that the Files tab opens, or null where there are none. The tab needs both.
    /// </summary>
    public IFilePages? FilePages { get; init; }

    /// <summary>
    /// Gets what the Input check page reads, which Settings opens, or null in a head or a test that has
    /// no input.
    /// </summary>
    public IInputCheckSource? InputCheck { get; init; }
}

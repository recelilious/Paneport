// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.About;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Settings;

namespace Paneport.DeviceTest.NativePages;

// The running app's services with invented titles, sign-in and settings in place of the real ones, so that
// a picture shows nothing of the device and saves nothing to it but in the samples' own folder.
internal static class SampleServices
{
    public static AppServices For(AppServices running, string page, string folder, IUiDispatcher dispatcher)
    {
        var empty = page == "empty" || StartPictures.IsOnANewPhone(page);
        var now = TimeProvider.System.GetUtcNow();
        var steam = new SampleSteamLibrary(empty ? SteamLibraryState.Empty
            : page == "downloads-empty" ? SampleTitles.NothingToDownload(now)
            : SampleTitles.Steam(now));
        var settings = new SampleSettingsStore(AppSettings.Default with
        {
            ShelfView = page == "covers" ? ShelfView.Covers : ShelfView.List,
            DeveloperMode = SettingsPictures.NeedsTheDeveloperMode(page),
            FirstStart = StartPictures.ProgressOf(page),
        });
        var games = SampleGames.Create(running, folder, settings, dispatcher);
        return new AppServices(
            host: running.Host,
            library: empty
                ? new SampleLibraryService([])
                : new ImportedLibrary(games.Compat, games.Importer, running.Log),
            steam: new SampleSteamService(
                signedIn: !empty || StartPictures.IsSignedIn(page), hasLooked: page != StartPictures.Walk),
            settings: settings,
            tokens: running.Tokens,
            log: running.Log,
            diagnostics: running.Diagnostics,
            jit: running.Jit)
        {
            Games = games,
            LastUsed = new SampleLastUsedStore(SampleTitles.Uses(now)),
            SteamLibrary = new SteamLibraryServices(steam, dispatcher, games.Compat, TimeProvider.System)
            {
                Classification = new SampleRuntime(),
                Games = games,
            },
            About = running.About with { Notices = new SampleNotices() },
            SaveExporter = running.SaveExporter,
            InputCheck = new SampleInputCheck(),
        };
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.About;
using Paneport.Core.Compat;
using Paneport.Core.Diagnostics;
using Paneport.Core.Files;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.IOS;

namespace Paneport.DeviceTest.NativePages;

// The running app's services with invented titles, sign-in and settings in place of the real ones, so that
// a picture shows nothing of the device and saves nothing to it but in the samples' own folder.
internal static class SampleServices
{
    public static AppServices For(
        AppServices running, string page, string folder, IUiDispatcher dispatcher, Func<RootViewController?>? screen)
    {
        var empty = page == "empty" || StartPictures.IsOnANewPhone(page);
        var phone = new SamplePhone(running.Host);
        var now = phone.GetUtcNow();
        var session = new SampleSteamService(SessionOf(page, empty));
        var steam = new SampleSteamLibrary(
            empty ? SteamLibraryState.Empty
            : page == "downloads-empty" ? SampleTitles.NothingToDownload(now)
            : TitlePictures.HasNoList(page) ? SampleTitles.WithoutAList(SampleTitles.Steam(now))
            : page == FilePictures.Busy ? SampleTitles.WithAPausedUpdate(SampleTitles.Steam(now))
            : SampleTitles.Lacking(SampleTitles.Steam(now), DownloadPictures.LackOf(page)),
            session);
        var settings = new SampleSettingsStore(AppSettings.Default with
        {
            ShelfView = page is "covers" or "covers-end" or "last-run-covers" ? ShelfView.Covers : ShelfView.List,
            DeveloperMode = SettingsPictures.NeedsTheDeveloperMode(page) || page is GamePictures.Developer or GamePictures.Old,
            FirstStart = StartPictures.ProgressOf(page),
        });
        var jit = new JitFlow(phone, phone, running.Jit.VerifiedBuilds, "com.example.sample", 1, phone, running.Log);
        var userDefaults = new SampleUserDefaultsStore();
        var steamGames = TitlePictures.ShowsAStartWithoutSteam(page) || page == PlayPictures.EndWithoutSteam
            ? new SampleSteamGames { IsChosen = page is TitlePictures.WithoutSteamOn or PlayPictures.EndWithoutSteam }
            : null;
        var gate = new FileWorkGate();
        var games = SampleGames.Create(
            running, phone, jit, folder, settings, userDefaults, dispatcher, gate, screen, steamGames,
            onAnEngine: page == PlayPictures.EndOnAnEngine);
        if (PlayPictures.HasACutGame(page))
        {
            SampleGames.LeaveACutRecord(folder, now);
        }

        if (TitlePictures.AsksAboutOwnFiles(page))
        {
            SampleGames.AddOwnWindowsFiles(games.Importer, TitleId.Steam(SampleTitles.FirstAppId));
        }

        var diagnostics = running.Diagnostics;
        var added = new ImportedLibrary(games.Compat, games.Importer, running.Log);
        ILibraryService library = empty ? new NewPhoneLibrary(added) : added;
        var files = SampleFiles.Create(
            Path.Combine(folder, "container"), library, games.Importer, steam, phone, gate, running.Log);
        return new AppServices(
            host: phone,
            library: library,
            steam: session,
            settings: settings,
            userDefaults: userDefaults,
            tokens: running.Tokens,
            log: running.Log,
            diagnostics: new DiagnosticsSources(
                new MemoryMonitor(phone, diagnostics.Device, phone, running.Log),
                diagnostics.Device,
                diagnostics.Build,
                diagnostics.Entitlements,
                crashRecords: null,
                diagnostics.Storage,
                diagnostics.CrashChaining),
            jit: jit)
        {
            Games = games,
            Files = files,
            FilePages = SampleFiles.Pages(),
            TextClipboard = new DeviceClipboard(),
            LastUsed = new SampleLastUsedStore(SampleTitles.Uses(now)),
            SteamLibrary = new SteamLibraryServices(steam, dispatcher, games.Compat, phone)
            {
                Classification = steamGames ?? (ISteamClassification)new SampleRuntime(),
                Games = games,
                Covers = SampleCovers.StoreFor(steam.State.Titles, folder, running.Log),

                // As on a phone that uses its cellular data, so that the library hears of each turn of the switch.
                WifiOnly = new WifiOnlyDownloads(steam, settings, static () => true, running.Log),
            },
            About = running.About with { Notices = new SampleNotices() },
            SaveExporter = new SampleSaveExporter(),
            InputCheck = new SampleInputCheck(),
        };
    }

    // The walk of the first start finds out late that no sign-in is saved.
    private static SteamSessionStatus SessionOf(string page, bool empty) =>
        page == StartPictures.Walk ? SteamSessionStatus.Initial
        : page is TitlePictures.SignedOut or DownloadPictures.SignIn || (empty && !StartPictures.IsSignedIn(page))
            ? SampleSteamService.SignedOut
        : page == TitlePictures.OutOfReach || DownloadPictures.Waits(page) ? SampleSteamService.OutOfReach
        : SampleSteamService.Lacking(DownloadPictures.LackOf(page));
}

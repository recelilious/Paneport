// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Settings;

namespace Paneport.DeviceTest.NativePages;

// The running app's services with invented titles, sign-in and settings in place of the real ones, so that
// a picture shows nothing of the device and saves nothing to it.
internal static class SampleServices
{
    public static AppServices For(AppServices running, string page, IUiDispatcher dispatcher)
    {
        var empty = page == "empty";
        var now = TimeProvider.System.GetUtcNow();
        var steam = new SampleSteamLibrary(empty ? SteamLibraryState.Empty : SampleTitles.Steam(now));
        var settings = AppSettings.Default with { ShelfView = page == "covers" ? ShelfView.Covers : ShelfView.List };
        return new AppServices(
            host: running.Host,
            library: new SampleLibraryService(empty ? [] : SampleTitles.Added()),
            steam: new SampleSteamService(signedIn: !empty),
            settings: new SampleSettingsStore(settings),
            tokens: running.Tokens,
            log: running.Log,
            diagnostics: running.Diagnostics,
            jit: running.Jit)
        {
            Games = running.Games,
            LastUsed = new SampleLastUsedStore(SampleTitles.Uses(now)),
            SteamLibrary = new SteamLibraryServices(steam, dispatcher, null, TimeProvider.System),
            About = running.About,
            SaveExporter = running.SaveExporter,
            InputCheck = running.InputCheck,
        };
    }
}

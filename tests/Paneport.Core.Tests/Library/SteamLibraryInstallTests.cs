// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Steam;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.2 and S7.1.3: an install from nothing to its end over a fake content server, and the
// requests that the library refuses before anything is created.
public sealed class SteamLibraryInstallTests
{
    [Fact]
    public async Task AnInstallRunsFromNothingToFinished()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        workspace.Offer(depot);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        var answer = await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.True(answer.IsAccepted);
        var tree = ReadTree(workspace.InstallFolder());
        Assert.Equal(["bin/game.exe", "data/a.pak"], tree.Keys);
        Assert.Equal(depot.ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.Equal(depot.ContentOf("data\\a.pak"), tree["data/a.pak"]);
        Assert.True(Directory.Exists(Path.Combine(workspace.InstallFolder(), "empty")));
        Assert.False(Directory.Exists(workspace.DownloadFolder()));
        Assert.True(workspace.Marks >= 1);
        Assert.True(File.Exists(Path.Combine(workspace.Folders.InstalledManifestsOf(AppId), "4100000101-1.manifest")));
        Assert.Equal(8, workspace.Server.DistinctFetched);
        Assert.Equal(8, workspace.Server.ChunkCalls);
    }

    [Fact]
    public async Task TheAppManifestHoldsTheFieldsOfTheInstall()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game(), build: 4242);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.True(AppManifestText.TryRead(File.ReadAllText(workspace.Folders.AppManifestOf(AppId)), out var manifest));
        Assert.Equal(AppId, manifest.AppId);
        Assert.Equal("Lantern Test App", manifest.Name);
        Assert.Equal("Lantern Test App", manifest.InstallFolder);
        Assert.Equal(4242u, manifest.BuildId);
        Assert.Equal("english", manifest.Language);
        Assert.False(manifest.UpdateNeeded);
        Assert.Equal(7000UL, manifest.SizeOnDisk);
        var depot = Assert.Single(manifest.Depots);
        Assert.Equal((4_100_000_101u, 1UL, 7000UL), (depot.DepotId, depot.ManifestId, depot.Size));
        Assert.Equal(workspace.Clock.GetUtcNow().ToUnixTimeSeconds(), manifest.LastUpdated.ToUnixTimeSeconds());
        var title = library.State.TitleOf(AppId);
        Assert.Equal(InstallState.Installed, title!.Install);
        Assert.False(title.IsUpdatePending);
    }

    [Fact]
    public async Task TheInstallLanguageFollowsTheSettings()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = new Paneport.Tests.Fakes.SyntheticDepot(4_100_000_101, 1).AddFile("a.bin", 1500);
        var chinese = new Paneport.Tests.Fakes.SyntheticDepot(4_100_000_102, 1).AddFile("zh.bin", 1500, seed: 2);
        workspace.Server.Add(depot);
        workspace.Server.Add(chinese);
        workspace.Source.Apps =
        [
            new SteamOwnedApp(AppId, "Lantern Test App", "game", "Lantern Test App", 1,
            [
                new SteamAppDepot(depot.DepotId, AppId, 1, 1500) { IsOwned = true, IsWindows = true },
                new SteamAppDepot(chinese.DepotId, AppId, 1, 1500) { IsOwned = true, IsWindows = true, Language = "schinese" },
            ]),
        ];
        workspace.UserDefaults.Saved = new() { Play = new() { Locale = "zh-CN" } };
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(["a.bin", "zh.bin"], ReadTree(workspace.InstallFolder()).Keys);
        Assert.True(AppManifestText.TryRead(File.ReadAllText(workspace.Folders.AppManifestOf(AppId)), out var manifest));
        Assert.Equal("schinese", manifest.Language);
    }

    // The language of an install is the title's effective one, here the reviewed entry's.
    [Fact]
    public async Task TheInstallLanguageFollowsTheTitlesOwnEntry()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = new Paneport.Tests.Fakes.SyntheticDepot(4_100_000_101, 1).AddFile("a.bin", 1500);
        var chinese = new Paneport.Tests.Fakes.SyntheticDepot(4_100_000_102, 1).AddFile("zh.bin", 1500, seed: 2);
        workspace.Server.Add(depot);
        workspace.Server.Add(chinese);
        workspace.Source.Apps =
        [
            new SteamOwnedApp(AppId, "Lantern Test App", "game", "Lantern Test App", 1,
            [
                new SteamAppDepot(depot.DepotId, AppId, 1, 1500) { IsOwned = true, IsWindows = true },
                new SteamAppDepot(chinese.DepotId, AppId, 1, 1500) { IsOwned = true, IsWindows = true, Language = "schinese" },
            ]),
        ];
        workspace.Review(AppId, "zh-CN");
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.Equal(["a.bin", "zh.bin"], ReadTree(workspace.InstallFolder()).Keys);
    }

    // S8.6.7: a new download takes the phone's language while none is chosen, and an English that the
    // player named wins over it. A game that does not offer the language is taken in English, as when the
    // player chose that language.
    [Theory]
    [InlineData("zh-Hans-AU", null, "schinese", "schinese")]
    [InlineData("zh-Hans-AU", "en-US", "schinese", "english")]
    [InlineData("ja-JP", null, "schinese", "english")]
    public async Task ANewDownloadTakesThePhonesLanguage(string phone, string? chosen, string offered, string installed)
    {
        await using var workspace = new LibraryWorkspace();
        workspace.SetPhoneLanguage(phone);
        var depot = new Paneport.Tests.Fakes.SyntheticDepot(4_100_000_101, 1).AddFile("en.bin", 1500);
        var other = new Paneport.Tests.Fakes.SyntheticDepot(4_100_000_102, 1).AddFile("other.bin", 1500, seed: 2);
        workspace.Server.Add(depot);
        workspace.Server.Add(other);
        workspace.Source.Apps =
        [
            new SteamOwnedApp(AppId, "Lantern Test App", "game", "Lantern Test App", 1,
            [
                new SteamAppDepot(depot.DepotId, AppId, 1, 1500)
                {
                    IsOwned = true,
                    IsWindows = true,
                    Language = "english",
                },
                new SteamAppDepot(other.DepotId, AppId, 1, 1500)
                {
                    IsOwned = true,
                    IsWindows = true,
                    Language = offered,
                },
            ]),
        ];
        workspace.UserDefaults.Saved = new() { Play = new() { Locale = chosen } };
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        var written = File.ReadAllText(workspace.Folders.AppManifestOf(AppId));
        Assert.True(AppManifestText.TryRead(written, out var manifest));
        Assert.Equal(installed, manifest.Language);
        Assert.Equal([installed == "english" ? "en.bin" : "other.bin"], ReadTree(workspace.InstallFolder()).Keys);
    }

    [Fact]
    public async Task AnInstalledTitleThatIsUpToDateIsRefused()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        var answer = await library.InstallAsync(AppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.Contains("up to date", answer.Message, StringComparison.Ordinal);
        Assert.Empty(library.State.Downloads);
    }

    [Fact]
    public async Task ATitleThatSteamDoesNotListIsRefused()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.LogOn();
        var library = await workspace.StartAsync();

        var answer = await library.InstallAsync(AppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.False(Directory.Exists(workspace.Folders.Downloads));
    }

    [Fact]
    public async Task AFailureOfSteamRefusesWithItsMessage()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.LogOn();
        workspace.Source.AppFailure = new SteamStepException("Steam is not reachable.");
        var library = await workspace.StartAsync();

        var answer = await library.InstallAsync(AppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.Equal("Steam is not reachable.", answer.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("C:")]
    public async Task AnInstallFolderThatIsNoPlainNameIsRefused(string? folderName)
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game(), folder: "placeholder");
        workspace.Source.Apps = [workspace.Source.Apps[0] with { InstallFolder = folderName }];
        workspace.LogOn();
        var library = await workspace.StartAsync();

        var answer = await library.InstallAsync(AppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.False(Directory.Exists(workspace.Folders.Downloads));
    }

    [Fact]
    public async Task AnAppWithoutAnyDepotToInstallIsRefusedWithItsReason()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Source.Apps = [new SteamOwnedApp(AppId, "Lantern Test App", "game", "Lantern Test App", 1, [])];
        workspace.LogOn();
        var library = await workspace.StartAsync();

        var answer = await library.InstallAsync(AppId, CancellationToken.None);

        Assert.False(answer.IsAccepted);
        Assert.Contains("content", answer.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoTitlesWithTheSameInstallFolderCannotBothBeInstalled()
    {
        await using var workspace = new LibraryWorkspace();
        var first = Game();
        var second = new Paneport.Tests.Fakes.SyntheticDepot(4_100_000_201, 1).AddFile("b.bin", 1500, seed: 9);
        workspace.Offer(first);
        workspace.Offer(second, OtherAppId, "Other Test App", "LANTERN test app");
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, CancellationToken.None);
        var whileDownloading = await library.InstallAsync(OtherAppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        var afterwards = await library.InstallAsync(OtherAppId, CancellationToken.None);

        Assert.False(whileDownloading.IsAccepted);
        Assert.False(afterwards.IsAccepted);
        Assert.Contains("folder", afterwards.Message, StringComparison.Ordinal);
        Assert.Null(library.State.TitleOf(OtherAppId)?.Install.DownloadProgress);
    }

    [Fact]
    public async Task AnAppManifestWithAnInstallFolderThatIsNoPlainNameCountsAsMissing()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        Directory.CreateDirectory(workspace.Folders.SteamApps);
        var bad = new AppManifest(AppId, "Lantern Test App", "..", 1, "english", false, DateTimeOffset.UnixEpoch, 10, []);
        await File.WriteAllTextAsync(workspace.Folders.AppManifestOf(AppId), AppManifestText.Write(bad), TestContext.Current.CancellationToken);
        workspace.LogOn();

        var library = await workspace.StartAsync();

        Assert.DoesNotContain(library.State.Titles, title => title.IsInstalled);
    }
}

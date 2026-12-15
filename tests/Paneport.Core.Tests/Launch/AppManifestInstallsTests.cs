// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// Stage M7.2 (docs/design/steam-classification.md section 12): the finder of installed titles
// through their app manifests.
public sealed class AppManifestInstallsTests
{
    private const uint AppId = 4_100_000_720;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static AppManifestInstalls InstallsOf(SteamInstallBuilder builder, RecordingLog log) =>
        new(builder.Folders, new PhysicalFileSystem(), log);

    [Fact]
    public async Task FindsAnInstalledTitleWithItsInstallFolder()
    {
        var log = new RecordingLog();
        using var builder = new SteamInstallBuilder(AppId, "clean", log);
        await builder.SaveManifestAsync();

        var install = await InstallsOf(builder, log).FindAsync(AppId, Token);

        Assert.NotNull(install);
        Assert.Equal(AppId, install.AppId);
        Assert.Equal(builder.InstallFolder, install.InstallFolder);
        Assert.True(Directory.Exists(install.InstallFolder));
    }

    [Fact]
    public async Task TheInstallCarriesTheBuildOfTheManifest()
    {
        var log = new RecordingLog();
        using var builder = new SteamInstallBuilder(AppId, "clean", log);
        await builder.SaveManifestAsync();
        await builder.UpdateManifestAsync(4321, 111);

        var install = await InstallsOf(builder, log).FindAsync(AppId, Token);

        Assert.Equal(4321u, install!.BuildId);
        Assert.StartsWith("build 4321", install.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnInstallDirThatIsNotOnePlainFolderNameGivesNullAndAnAppIdOnlyLogLine()
    {
        using var root = new TemporaryFolder();
        var outside = root.FileOf("outside");
        Directory.CreateDirectory(outside);
        string[] names = ["..", ".", "a/b", "a\\b", Path.GetFullPath(root.Path), outside, "../outside"];
        for (var index = 0; index < names.Length; index++)
        {
            var log = new RecordingLog();
            var appId = AppId + (uint)index;
            var folders = new LibraryFolders(root.FileOf("library" + index), root.FileOf("downloads"));
            var manifest = new AppManifest(
                appId, "Copper Orchard", names[index], 1000, "english", false, DateTimeOffset.UnixEpoch, 1024, []);
            await new InstalledTitles(folders, new PhysicalFileSystem(), log).SaveAsync(manifest, Token);
            var finder = new AppManifestInstalls(folders, new PhysicalFileSystem(), log);

            var install = await finder.FindAsync(appId, Token);

            Assert.True(install is null, $"The install dir '{names[index]}' was accepted.");
            Assert.Contains(log.Lines, line => line.Message.Contains(appId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
            Assert.All(log.Lines, line => Assert.DoesNotContain(root.Path, line.Message, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task ReturnsNullForATitleWithoutAnAppManifest()
    {
        var log = new RecordingLog();
        using var builder = new SteamInstallBuilder(AppId, "clean", log);
        await builder.SaveManifestAsync();

        Assert.Null(await InstallsOf(builder, log).FindAsync(AppId + 1, Token));
    }

    [Fact]
    public async Task ReturnsNullWhenTheSteamAppsFolderDoesNotExist()
    {
        var log = new RecordingLog();
        using var builder = new SteamInstallBuilder(AppId, "clean", log);

        Assert.Null(await InstallsOf(builder, log).FindAsync(AppId, Token));
    }

    [Fact]
    public async Task ContentIsEqualForTheSameDepotsInAnyOrder()
    {
        var log = new RecordingLog();
        using var builder = new SteamInstallBuilder(AppId, "clean", log);
        var finder = InstallsOf(builder, log);
        await builder.SetDepotsAsync(new AppManifestDepot(1, 111, 10), new AppManifestDepot(2, 222, 10), new AppManifestDepot(3, 333, 10));
        var first = await finder.FindAsync(AppId, Token);

        await builder.SetDepotsAsync(new AppManifestDepot(3, 333, 10), new AppManifestDepot(1, 111, 10), new AppManifestDepot(2, 222, 10));
        var second = await finder.FindAsync(AppId, Token);

        Assert.Equal(first!.Content, second!.Content);
    }

    [Fact]
    public async Task ContentDiffersWhenAManifestIdChanges()
    {
        var log = new RecordingLog();
        using var builder = new SteamInstallBuilder(AppId, "clean", log);
        var finder = InstallsOf(builder, log);
        await builder.SaveManifestAsync();
        var before = await finder.FindAsync(AppId, Token);

        await builder.UpdateManifestAsync(builder.Manifest.BuildId, 999);
        var after = await finder.FindAsync(AppId, Token);

        Assert.NotEqual(before!.Content, after!.Content);
    }

    [Fact]
    public async Task ContentDiffersWhenTheBuildChanges()
    {
        var log = new RecordingLog();
        using var builder = new SteamInstallBuilder(AppId, "clean", log);
        var finder = InstallsOf(builder, log);
        await builder.SaveManifestAsync();
        var before = await finder.FindAsync(AppId, Token);

        await builder.UpdateManifestAsync(builder.Manifest.BuildId + 1, 111);
        var after = await finder.FindAsync(AppId, Token);

        Assert.NotEqual(before!.Content, after!.Content);
    }
}

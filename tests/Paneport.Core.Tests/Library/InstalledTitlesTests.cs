// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S7.1.5: the store of app manifests over real temporary folders: save, load, delete, an
// interrupted write, leftover temporary files, and files that count as missing.
public sealed class InstalledTitlesTests
{
    [Fact]
    public async Task ManifestsAreSavedAndLoadedInTheOrderOfTheirAppIds()
    {
        using var folder = new TemporaryFolder();
        var (store, _) = Open(folder);
        await store.SaveAsync(Sample(4_100_000_300), CancellationToken.None);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);

        var loaded = await store.LoadAllAsync(CancellationToken.None);

        Assert.Equal([4_100_000_100u, 4_100_000_300u], loaded.Select(manifest => manifest.AppId));
        Assert.Equal("Lantern Test App 4100000100", loaded[0].Name);
        Assert.Equal(Sample(1).Depots, loaded[0].Depots);
    }

    [Fact]
    public async Task ASavedManifestHasTheSteamAppsNameAndTheTextOfTheWriter()
    {
        using var folder = new TemporaryFolder();
        var (store, folders) = Open(folder);
        var manifest = Sample(4_100_000_100);

        await store.SaveAsync(manifest, CancellationToken.None);

        var bytes = await File.ReadAllBytesAsync(folders.AppManifestOf(4_100_000_100), TestContext.Current.CancellationToken);
        Assert.Equal(AppManifestText.Write(manifest), System.Text.Encoding.UTF8.GetString(bytes));
        Assert.NotEqual(0xEF, bytes[0]);
    }

    [Fact]
    public async Task SavingAgainReplacesTheManifestOfTheSameApp()
    {
        using var folder = new TemporaryFolder();
        var (store, _) = Open(folder);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);
        await store.SaveAsync(Sample(4_100_000_100) with { BuildId = 99, Name = "\u706F\u7B3C" }, CancellationToken.None);

        var loaded = Assert.Single(await store.LoadAllAsync(CancellationToken.None));

        Assert.Equal(99u, loaded.BuildId);
        Assert.Equal("\u706F\u7B3C", loaded.Name);
    }

    [Fact]
    public async Task ALibraryWithoutASteamAppsFolderHasNoManifests()
    {
        using var folder = new TemporaryFolder();
        var (store, _) = Open(folder);

        Assert.Empty(await store.LoadAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AWriteThatStopsHalfwayLeavesTheOldManifestAndNoTemporaryFile()
    {
        using var folder = new TemporaryFolder();
        var (store, folders, files) = OpenWith(folder);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);
        files.HalveNextWrite = true;

        await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(Sample(4_100_000_100) with { BuildId = 99 }, CancellationToken.None));

        var loaded = Assert.Single(await store.LoadAllAsync(CancellationToken.None));
        Assert.Equal(12345u, loaded.BuildId);
        Assert.Equal(["appmanifest_4100000100.acf"], FileNames(folders));
    }

    [Fact]
    public async Task AFirstWriteThatStopsHalfwayLeavesNoManifest()
    {
        using var folder = new TemporaryFolder();
        var (store, folders, files) = OpenWith(folder);
        files.HalveNextWrite = true;

        await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(Sample(4_100_000_100), CancellationToken.None));

        Assert.Empty(await store.LoadAllAsync(CancellationToken.None));
        Assert.Empty(FileNames(folders));
    }

    [Fact]
    public async Task ASaveThatIsCancelledLeavesTheOldManifest()
    {
        using var folder = new TemporaryFolder();
        var (store, folders) = Open(folder);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => store.SaveAsync(Sample(4_100_000_100) with { BuildId = 99 }, new CancellationToken(canceled: true)));

        Assert.Equal(12345u, Assert.Single(await store.LoadAllAsync(CancellationToken.None)).BuildId);
        Assert.Equal(["appmanifest_4100000100.acf"], FileNames(folders));
    }

    [Fact]
    public async Task LeftoverTemporaryFilesNeverCountAsManifests()
    {
        using var folder = new TemporaryFolder();
        var (store, folders) = Open(folder);
        Directory.CreateDirectory(folders.SteamApps);
        var text = AppManifestText.Write(Sample(4_100_000_100));
        await File.WriteAllTextAsync(Path.Combine(folders.SteamApps, "appmanifest_4100000100.acf.tmp"), text, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folders.SteamApps, "appmanifest_4100000100.acfx"), text, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folders.SteamApps, "appmanifest_4100000100.tmp"), text, TestContext.Current.CancellationToken);

        Assert.Empty(await store.LoadAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task FilesWithOtherNamesAreIgnored()
    {
        using var folder = new TemporaryFolder();
        var (store, folders) = Open(folder);
        Directory.CreateDirectory(folders.SteamApps);
        var text = AppManifestText.Write(Sample(5));
        foreach (var name in new[] { "appmanifest_05.acf", "appmanifest_abc.acf", "appmanifest_.acf", "appmanifest_0.acf", "other.acf", "appmanifest_99999999999.acf" })
        {
            await File.WriteAllTextAsync(Path.Combine(folders.SteamApps, name), text, TestContext.Current.CancellationToken);
        }

        Assert.Empty(await store.LoadAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AFileThatIsNotAManifestCountsAsMissingAndIsLoggedWithoutItsPath()
    {
        using var folder = new TemporaryFolder();
        var (store, folders, _, log) = OpenAll(folder);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);
        await File.WriteAllTextAsync(folders.AppManifestOf(4_100_000_200), "\"AppState\" { \"appid\" ", TestContext.Current.CancellationToken);

        var loaded = Assert.Single(await store.LoadAllAsync(CancellationToken.None));

        Assert.Equal(4_100_000_100u, loaded.AppId);
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains("4100000200", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(folder.Path, line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("appmanifest", line.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AFileWhoseAppIdDiffersFromItsNameCountsAsMissing()
    {
        using var folder = new TemporaryFolder();
        var (store, folders, _, log) = OpenAll(folder);
        Directory.CreateDirectory(folders.SteamApps);
        await File.WriteAllTextAsync(folders.AppManifestOf(4_100_000_200), AppManifestText.Write(Sample(4_100_000_100)), TestContext.Current.CancellationToken);

        Assert.Empty(await store.LoadAllAsync(CancellationToken.None));
        Assert.Single(log.Lines);
    }

    [Fact]
    public async Task AFileThatCannotBeReadCountsAsMissingAndIsLoggedByTypeOnly()
    {
        using var folder = new TemporaryFolder();
        var (store, _, files, log) = OpenAll(folder);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);
        files.FailReads = true;

        Assert.Empty(await store.LoadAllAsync(CancellationToken.None));

        var line = Assert.Single(log.Lines);
        Assert.Contains(nameof(IOException), line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(folder.Path, line.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnOversizedFileCountsAsMissing()
    {
        using var folder = new TemporaryFolder();
        var (store, folders) = Open(folder);
        Directory.CreateDirectory(folders.SteamApps);
        var text = AppManifestText.Write(Sample(4_100_000_100)) + new string(' ', AppManifestText.MaxLength);
        await File.WriteAllTextAsync(folders.AppManifestOf(4_100_000_100), text, TestContext.Current.CancellationToken);

        Assert.Empty(await store.LoadAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ACancelledLoadThrows()
    {
        using var folder = new TemporaryFolder();
        var (store, _) = Open(folder);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.LoadAllAsync(new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task DeleteRemovesTheManifestAndOnlyThatOne()
    {
        using var folder = new TemporaryFolder();
        var (store, folders) = Open(folder);
        await store.SaveAsync(Sample(4_100_000_100), CancellationToken.None);
        await store.SaveAsync(Sample(4_100_000_200), CancellationToken.None);
        await File.WriteAllTextAsync(folders.AppManifestOf(4_100_000_100) + ".tmp", "left over", TestContext.Current.CancellationToken);

        store.Delete(4_100_000_100);

        Assert.Equal(["appmanifest_4100000200.acf"], FileNames(folders));
    }

    [Fact]
    public void DeletingAManifestThatIsNotThereIsNotAnError()
    {
        using var folder = new TemporaryFolder();
        var (store, _) = Open(folder);

        store.Delete(4_100_000_100);
    }

    private static (InstalledTitles Store, LibraryFolders Folders) Open(TemporaryFolder folder)
    {
        var (store, folders, _, _) = OpenAll(folder);
        return (store, folders);
    }

    private static (InstalledTitles Store, LibraryFolders Folders, InterruptingFileSystem Files) OpenWith(TemporaryFolder folder)
    {
        var (store, folders, files, _) = OpenAll(folder);
        return (store, folders, files);
    }

    private static (InstalledTitles Store, LibraryFolders Folders, InterruptingFileSystem Files, RecordingLog Log) OpenAll(TemporaryFolder folder)
    {
        var folders = new LibraryFolders(folder.FileOf("library"), folder.FileOf("downloads"));
        var files = new InterruptingFileSystem();
        var log = new RecordingLog();
        return (new InstalledTitles(folders, files, log), folders, files, log);
    }

    private static string[] FileNames(LibraryFolders folders) =>
        Directory.Exists(folders.SteamApps)
            ? [.. Directory.EnumerateFiles(folders.SteamApps).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)]
            : [];

    private static AppManifest Sample(uint appId) => new(
        appId,
        $"Lantern Test App {appId}",
        "Lantern Test App",
        12345,
        "english",
        UpdateNeeded: false,
        DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
        1000,
        [new AppManifestDepot(4_100_000_101, 111, 600)]);

    // The real file system, with a write that can stop halfway as a crash would, and reads that
    // can fail.
    private sealed class InterruptingFileSystem : IFileSystem
    {
        private readonly PhysicalFileSystem _inner = new();

        public bool HalveNextWrite { get; set; }

        public bool FailReads { get; set; }

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public void CreateDirectory(string path) => _inner.CreateDirectory(path);

        public bool FileExists(string path) => _inner.FileExists(path);

        public Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken) =>
            FailReads ? throw new IOException("The test fails reads.") : _inner.ReadAllBytesAsync(path, cancellationToken);

        public async Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
        {
            if (HalveNextWrite)
            {
                HalveNextWrite = false;
                await _inner.WriteAllBytesAsync(path, bytes[..(bytes.Length / 2)], cancellationToken);
                throw new IOException("The test stops this write halfway.");
            }

            await _inner.WriteAllBytesAsync(path, bytes, cancellationToken);
        }

        public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes) => _inner.WriteAllBytes(path, bytes);

        public void ReplaceFile(string sourcePath, string destinationPath) => _inner.ReplaceFile(sourcePath, destinationPath);

        public void DeleteFile(string path) => _inner.DeleteFile(path);
    }
}

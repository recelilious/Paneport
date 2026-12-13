// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2: a title's download folder keeps its record and manifests, replaced in one step, and its
// Delete never leaves a folder that looks like a download (section 6).
public sealed class DownloadFolderTests
{
    private static DownloadRecord Record() => new()
    {
        AppId = 4_100_000_100,
        Name = "Lantern Test App",
        InstallFolder = "Lantern",
        Depots = [new DownloadDepot(new DepotVersion(4_100_000_100, 4_100_000_101, 1), 10)],
        Order = 3,
    };

    [Fact]
    public async Task ARecordIsSavedAndLoaded()
    {
        using var folder = new TemporaryFolder();
        var download = new DownloadFolder(new PhysicalFileSystem(), Path.Combine(folder.Path, "steam-4100000100"));

        await download.SaveRecordAsync(Record(), CancellationToken.None);
        var loaded = await download.LoadRecordAsync(CancellationToken.None);

        Assert.Equal("Lantern Test App", loaded?.Name);
        Assert.Equal(3, loaded?.Order);
        Assert.Equal(["download.json"], Directory.GetFiles(download.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task AMissingOrDamagedRecordLoadsAsNull()
    {
        using var folder = new TemporaryFolder();
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.Path);
        Assert.Null(await download.LoadRecordAsync(CancellationToken.None));

        File.WriteAllText(folder.FileOf("download.json"), "{ damaged");

        Assert.Null(await download.LoadRecordAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AWriteThatFailsHalfwayLeavesTheOldRecordInPlace()
    {
        var fake = new FakeFileSystem();
        var download = new DownloadFolder(fake, "downloads/steam-1");
        await download.SaveRecordAsync(Record(), CancellationToken.None);
        var changed = Record();
        changed.Name = "Changed";
        fake.FailNextWrite = true;

        await Assert.ThrowsAsync<IOException>(() => download.SaveRecordAsync(changed, CancellationToken.None));

        Assert.Equal("Lantern Test App", (await download.LoadRecordAsync(CancellationToken.None))?.Name);
    }

    [Fact]
    public async Task TheRecordIsReplacedInOneStepThroughATemporaryFile()
    {
        var fake = new FakeFileSystem();
        var download = new DownloadFolder(fake, "downloads/steam-1");

        await download.SaveRecordAsync(Record(), CancellationToken.None);

        Assert.Equal(["downloads/steam-1/download.json"], fake.Replacements.Select(static p => p.Replace('\\', '/')));
        Assert.Contains(fake.WriteSteps, static step => step.EndsWith("download.json.tmp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AManifestIsSavedByItsDepotAndManifestIds()
    {
        using var folder = new TemporaryFolder();
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.Path);
        var depot = new SyntheticDepot(4_100_000_101, 55).AddFile("a.bin", 100);
        var version = depot.Version();

        await download.SaveManifestAsync(version, depot.Manifest(), CancellationToken.None);
        var loaded = await download.LoadManifestAsync(version, CancellationToken.None);

        Assert.True(File.Exists(folder.FileOf("4100000101-55.manifest")));
        Assert.Equal("a.bin", loaded?.Files[0].Name);
        Assert.Null(await download.LoadManifestAsync(version with { ManifestId = 56 }, CancellationToken.None));
    }

    [Fact]
    public async Task ADamagedManifestLoadsAsNullSoThatItIsFetchedAgain()
    {
        using var folder = new TemporaryFolder();
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.Path);
        var depot = new SyntheticDepot(4_100_000_101, 55).AddFile("a.bin", 100);
        await download.SaveManifestAsync(depot.Version(), depot.Manifest(), CancellationToken.None);
        var bytes = File.ReadAllBytes(folder.FileOf("4100000101-55.manifest"));
        bytes[30] ^= 1;
        File.WriteAllBytes(folder.FileOf("4100000101-55.manifest"), bytes);

        Assert.Null(await download.LoadManifestAsync(depot.Version(), CancellationToken.None));
    }

    [Fact]
    public async Task DeleteRemovesTheRecordFirst()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "steam-1");
        var order = new List<string>();
        var recording = new RecordingDelete(new PhysicalFileSystem(), () => order.Add(Directory.Exists(Path.Combine(path, "files")) ? "files still there" : "files gone"));
        var download = new DownloadFolder(recording, path);
        await download.SaveRecordAsync(Record(), CancellationToken.None);
        Directory.CreateDirectory(Path.Combine(path, "files", "sub"));
        File.WriteAllText(Path.Combine(path, "files", "sub", "x.bin"), "x");

        download.Delete();

        Assert.Equal(["files still there"], order);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void DeletingAFolderThatIsNotThereIsNotAnError()
    {
        using var folder = new TemporaryFolder();

        new DownloadFolder(new PhysicalFileSystem(), Path.Combine(folder.Path, "nothing")).Delete();
    }

    [Fact]
    public void TheManifestFileNameHasTheDepotAndTheManifest() =>
        Assert.Equal("7-9000000000000000001.manifest", DownloadFolder.ManifestNameOf(new DepotVersion(1, 7, 9_000_000_000_000_000_001)));

    // A file system that says what the folder looks like at the moment the record is deleted.
    private sealed class RecordingDelete(IFileSystem inner, Action onDelete) : IFileSystem
    {
        public bool DirectoryExists(string path) => inner.DirectoryExists(path);

        public void CreateDirectory(string path) => inner.CreateDirectory(path);

        public bool FileExists(string path) => inner.FileExists(path);

        public Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken) => inner.ReadAllBytesAsync(path, cancellationToken);

        public Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            inner.WriteAllBytesAsync(path, bytes, cancellationToken);

        public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes) => inner.WriteAllBytes(path, bytes);

        public void ReplaceFile(string sourcePath, string destinationPath) => inner.ReplaceFile(sourcePath, destinationPath);

        public void DeleteFile(string path)
        {
            onDelete();
            inner.DeleteFile(path);
        }
    }
}

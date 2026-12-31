// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Downloads;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// S8.6.2: the program files of a title held against its installed manifests, as a start without
// Steam asks (C-0007 section 5 (c)). The install folder, its depots and their manifests are
// synthetic, and each test changes one thing in the folder as Steam sent it.
public sealed class ProgramFilesCheckTests : IDisposable
{
    private const uint AppId = SyntheticDepot.DefaultAppId;

    private readonly TemporaryFolder _root = new();
    private readonly LibraryFolders _folders;
    private readonly string _install;
    private readonly SyntheticDepot _first;
    private readonly SyntheticDepot _second;

    public ProgramFilesCheckTests()
    {
        _folders = new LibraryFolders(_root.FileOf("library"), _root.FileOf("downloads"));
        _install = _folders.InstallFolderOf("Copper Orchard");
        _first = new SyntheticDepot()
            .AddFile("game.exe", 3500, seed: 1)
            .AddFile("bin\\steam_api64.dll", 2500, seed: 2)
            .AddFile("engine.dll", 1500, seed: 3)
            .AddFile("steam_appid.txt", 3, seed: 4)
            .AddFile("drivers\\guard.sys", 800, seed: 5)
            .AddFile("data\\level.pak", 4000, seed: 6);

        // A later depot's file takes the place of an earlier one's.
        _second = new SyntheticDepot(SyntheticDepot.DefaultDepotId + 1, 2).AddFile("engine.dll", 1700, seed: 7);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task AFolderAsSteamSentItIsTheSame()
    {
        await InstallAsync();

        var result = await CompareAsync();

        AssertAnswer(result, ProgramFilesVerdict.Same, string.Empty);
        Assert.Equal(5, result.Files);
        Assert.InRange(result.BytesRead, 3500 + 2500 + 1700 + 3 + 800, long.MaxValue);
        Assert.True(result.Milliseconds >= 0);
    }

    [Fact]
    public async Task ADataFileThatDiffersOrWasAddedDoesNotMatter()
    {
        await InstallAsync();
        Write("data/level.pak", SyntheticDepot.Bytes(100, 90));
        Write("saves/slot.dat", SyntheticDepot.Bytes(100, 91));
        Write("notes.sys", SyntheticDepot.Bytes(100, 92));

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Same, string.Empty);
    }

    [Theory]
    [InlineData("first byte")]
    [InlineData("last byte")]
    [InlineData("longer")]
    [InlineData("shorter")]
    [InlineData("empty")]
    public async Task AProgramWithOtherContentIsChanged(string change)
    {
        await InstallAsync();
        var content = _first.ContentOf("game.exe");
        Write("game.exe", change switch
        {
            "first byte" => [(byte)(content[0] ^ 1), .. content[1..]],
            "last byte" => [.. content[..^1], (byte)(content[^1] ^ 1)],
            "longer" => [.. content, 0],
            "shorter" => content[..^1],
            _ => [],
        });

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Changed, "game.exe");
    }

    [Theory]
    [InlineData("version.dll")]
    [InlineData("bin/Version.DLL")]
    [InlineData("mods/tool.exe")]
    [InlineData("bin/steam_appid.txt")]
    public async Task AFileThatNoManifestNamesIsAdded(string path)
    {
        await InstallAsync();
        Write(path, SyntheticDepot.Bytes(100, 8));

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Added, path);
    }

    [Fact]
    public async Task AProgramUnderAnotherNameIsAddedToo()
    {
        await InstallAsync();
        Write("x.asi", new SyntheticImage { IsDll = true }.Build());

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Added, "x.asi");
    }

    [Theory]
    [InlineData("game.exe")]
    [InlineData("bin/steam_api64.dll")]
    [InlineData("drivers/guard.sys")]
    public async Task AProgramFileThatIsNotThereIsMissing(string path)
    {
        await InstallAsync();
        File.Delete(PathOf(path));

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Missing, path);
    }

    [Fact]
    public async Task ADriverThatWasChangedIsChanged()
    {
        await InstallAsync();
        Write("drivers/guard.sys", SyntheticDepot.Bytes(800, 93));

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Changed, "drivers/guard.sys");
    }

    [Fact]
    public async Task TheAppIdFileThatSteamSentMayBeGoneButNotChanged()
    {
        await InstallAsync();
        Write("steam_appid.txt", SyntheticDepot.Bytes(3, 94));
        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Changed, "steam_appid.txt");

        File.Delete(PathOf("steam_appid.txt"));
        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Same, string.Empty);
    }

    [Fact]
    public async Task OfTwoDepotsThatNameOneFileTheLaterCounts()
    {
        await InstallAsync();
        Write("engine.dll", _first.ContentOf("engine.dll"));

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Changed, "engine.dll");
    }

    [Fact]
    public async Task NamesMatchInAnyLetterCase()
    {
        await InstallAsync();
        Directory.Delete(PathOf("bin"), recursive: true);
        Write("BIN/Steam_API64.DLL", _first.ContentOf("bin\\steam_api64.dll"));

        var result = await CompareAsync();

        AssertAnswer(result, ProgramFilesVerdict.Same, string.Empty);
        Assert.Equal(5, result.Files);
    }

    [Theory]
    [InlineData("GAME.EXE")]
    [InlineData("game.exe")]
    public async Task TwoFilesThatDifferOnlyInCaseAreBothCompared(string changed)
    {
        await InstallAsync();

        // A file system that ignores letter case keeps one file, under the name that it had.
        var one = File.Exists(PathOf("GAME.EXE"));
        Write("GAME.EXE", _first.ContentOf("game.exe"));
        Write(changed, SyntheticDepot.Bytes(3500, 95));

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Changed, one ? "game.exe" : changed);
    }

    [Fact]
    public async Task ALinkedFileRefusesEvenWithTheRightContent()
    {
        await InstallAsync();
        var outside = _root.FileOf("outside.dll");
        File.Move(PathOf("bin/steam_api64.dll"), outside);
        Assert.SkipUnless(
            LinkSupport.TryCreateFileLink(PathOf("bin/steam_api64.dll"), outside), "Links cannot be made here.");

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Link, "bin/steam_api64.dll");
    }

    [Fact]
    public async Task ALinkedFolderRefusesEvenWithTheRightContent()
    {
        await InstallAsync();
        var outside = _root.FileOf("outside");
        Directory.Move(PathOf("bin"), outside);
        Assert.SkipUnless(LinkSupport.TryCreateFolderLink(PathOf("bin"), outside), "Links cannot be made here.");

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Link, "bin");
    }

    [Fact]
    public async Task AnInstallFolderThatIsALinkRefuses()
    {
        await InstallAsync();
        var outside = _root.FileOf("elsewhere");
        Directory.Move(_install, outside);
        Assert.SkipUnless(LinkSupport.TryCreateFolderLink(_install, outside), "Links cannot be made here.");

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Link, string.Empty);
    }

    [Theory]
    [InlineData("version.dll?", true)]
    [InlineData("mods?/version.dll", true)]
    [InlineData("bin/version.dll", false)]
    public void ANameThatEndsInAQuestionMarkIsALinkThatWineKeeps(string path, bool link) =>
        Assert.Equal(link, ProgramFilesCheck.IsKeptLink(path));

    [Theory]
    [InlineData("version.dll?", false)]
    [InlineData("mods?", true)]
    public async Task ALinkThatWineKeptRefuses(string name, bool folder)
    {
        await InstallAsync();
        if (OperatingSystem.IsWindows())
        {
            // Windows allows no name with a question mark, so there is nothing to compare here.
            Assert.ThrowsAny<IOException>(() => Write(name, []));
            Assert.ThrowsAny<IOException>(() => Directory.CreateDirectory(PathOf(name)));
            return;
        }

        var seen = FolderClassifier.Classify(_install, null, TestContext.Current.CancellationToken).FilesSeen;
        if (folder)
        {
            // Wine keeps a link to a folder as an empty one, so no file's path shows it.
            Directory.CreateDirectory(PathOf(name));
            Assert.Equal(
                seen, FolderClassifier.Classify(_install, null, TestContext.Current.CancellationToken).FilesSeen);
        }
        else
        {
            Write(name, SyntheticDepot.Bytes(20, 96));
        }

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Link, name);
    }

    [Theory]
    [InlineData("game.exe")]
    [InlineData("data/level.pak")]
    public async Task AFileThatIsHeldByAWriterIsUnreadable(string path)
    {
        await InstallAsync();
        using var held = new FileStream(PathOf(path), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Unreadable, path);
    }

    [Fact]
    public async Task AFolderThatCannotBeListedIsUnreadable()
    {
        await InstallAsync();
        Directory.Delete(_install, recursive: true);

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Unreadable, string.Empty);
    }

    [Theory]
    [InlineData("no chunk")]
    [InlineData("a chunk too few")]
    [InlineData("a gap")]
    public async Task AFileThatItsChunksDoNotCoverIsNeverTheSame(string kind)
    {
        var content = SyntheticDepot.Bytes(2000, 9);
        var first = SyntheticDepot.MakeChunk(content[..1000], 0);
        ManifestChunk[] chunks = kind switch
        {
            "no chunk" => [],
            "a chunk too few" => [first],
            _ => [first, SyntheticDepot.MakeChunk(content[1500..], 1500)],
        };
        _second.AddRaw(DownloadTestSupport.RawFile("extra.dll", 2000, chunks));
        await InstallAsync(write: false);
        _first.WriteTo(_install);
        Write("engine.dll", _second.ContentOf("engine.dll"));
        Write("extra.dll", content);

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Changed, "extra.dll");
    }

    [Fact]
    public async Task AnEmptyFileIsTheSameOnlyWhileItIsEmpty()
    {
        _second.AddFile("empty.dll", Array.Empty<byte>());
        await InstallAsync();
        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Same, string.Empty);

        Write("empty.dll", [1]);
        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Changed, "empty.dll");
    }

    [Theory]
    [InlineData("no app manifest")]
    [InlineData("no manifest")]
    [InlineData("a damaged manifest")]
    [InlineData("a manifest with a path that leaves the folder")]
    public async Task WithoutSoundManifestsThereIsNothingToCompareWith(string kind)
    {
        if (kind == "a manifest with a path that leaves the folder")
        {
            _second.AddRaw(DownloadTestSupport.RawFile("..\\outside.dll", 0));
        }

        await InstallAsync(write: false);
        _first.WriteTo(_install);
        var manifest = Path.Combine(
            _folders.InstalledManifestsOf(AppId), DownloadFolder.ManifestNameOf(_second.Version()));
        switch (kind)
        {
            case "no app manifest":
                File.Delete(_folders.AppManifestOf(AppId));
                break;
            case "no manifest":
                File.Delete(manifest);
                break;
            case "a damaged manifest":
                var bytes = await File.ReadAllBytesAsync(manifest, TestContext.Current.CancellationToken);
                bytes[30] ^= 1;
                await File.WriteAllBytesAsync(manifest, bytes, TestContext.Current.CancellationToken);
                break;
        }

        var result = await CompareAsync();

        AssertAnswer(result, ProgramFilesVerdict.NoManifests, string.Empty);
        Assert.Equal(0, result.Files);
    }

    [Fact]
    public async Task ACancellationBeforeTheCallStopsTheComparison()
    {
        await InstallAsync();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CompareAsync(cancelled.Token));
    }

    [Fact]
    public async Task ACancellationWhileTheComparisonRunsStopsIt()
    {
        await InstallAsync();
        using var cancelled = new CancellationTokenSource();
        var files = new CancellingFileSystem(DownloadFolder.ManifestNameOf(_second.Version()), cancelled);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CompareAsync(cancelled.Token, files));
    }

    [Fact]
    public void ACancellationStopsTheReadingOfAFile()
    {
        _first.WriteTo(_install);
        var plan = InstallPlan.Create([_first.Manifest()], null);
        var file = plan.Files.Single(planned => planned.Path == "game.exe");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        long bytes = 0;

        Assert.ThrowsAny<OperationCanceledException>(() => ProgramFilesCheck.CompareContent(
            _install, "game.exe", file, plan, new byte[InstallPlan.MaxChunkLength], ref bytes, cancelled.Token));
        Assert.Equal(0, bytes);
    }

    [Fact]
    public async Task NothingIsWritten()
    {
        await InstallAsync();
        var before = Snapshot();

        AssertAnswer(await CompareAsync(), ProgramFilesVerdict.Same, string.Empty);

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void TheClassifierHandsOutWhatItTakesEachFileFor()
    {
        _first.WriteTo(_install);
        Write("x.asi", new SyntheticImage { IsDll = true }.Build());
        var met = new SortedDictionary<string, FolderFileKind>(StringComparer.Ordinal);

        FolderClassifier.Classify(_install, null, null, met.Add, false, TestContext.Current.CancellationToken);

        Assert.Equal(
            ["bin/steam_api64.dll", "engine.dll", "game.exe", "x.asi"],
            met.Where(file => file.Value == FolderFileKind.Program).Select(file => file.Key));
        Assert.Equal(
            ["data/level.pak", "drivers/guard.sys", "steam_appid.txt"],
            met.Where(file => file.Value == FolderFileKind.Other).Select(file => file.Key));
    }

    private static void AssertAnswer(ProgramFilesComparison result, ProgramFilesVerdict verdict, string path) =>
        Assert.Equal((verdict, path), (result.Verdict, result.FilePath));

    // Saves both depots' manifests and the app manifest, and writes their files in that order.
    private async Task InstallAsync(bool write = true)
    {
        var store = new DownloadFolder(new PhysicalFileSystem(), _folders.InstalledManifestsOf(AppId));
        foreach (var depot in new[] { _first, _second })
        {
            await store.SaveManifestAsync(depot.Version(), depot.Manifest(), TestContext.Current.CancellationToken);
            if (write)
            {
                depot.WriteTo(_install);
            }
        }

        var app = new AppManifest(
            AppId,
            "Copper Orchard",
            "Copper Orchard",
            BuildId: 1000,
            Language: "english",
            UpdateNeeded: false,
            LastUpdated: DateTimeOffset.UnixEpoch,
            SizeOnDisk: 1024,
            Depots: [new(_first.DepotId, _first.ManifestId, 10), new(_second.DepotId, _second.ManifestId, 10)]);
        await new InstalledTitles(_folders, new PhysicalFileSystem(), new RecordingLog())
            .SaveAsync(app, TestContext.Current.CancellationToken);
    }

    private Task<ProgramFilesComparison> CompareAsync(
        CancellationToken? cancellationToken = null, IFileSystem? files = null) =>
        new ProgramFilesCheck(_folders, files ?? new PhysicalFileSystem(), new RecordingLog()).CompareAsync(
            new SteamInstall(AppId, _install, "build 1000"),
            cancellationToken ?? TestContext.Current.CancellationToken);

    private string PathOf(string path) => InstallPath.Combine(_install, path);

    private void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(path))!);
        File.WriteAllBytes(PathOf(path), content);
    }

    // Every file and folder below the test's folder, with the files' lengths, hashes and times.
    private List<(string Path, long Length, string Hash, DateTime Written)> Snapshot() =>
        [.. Directory.EnumerateFileSystemEntries(_root.Path, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => Directory.Exists(path)
                ? (path, -1L, string.Empty, default(DateTime))
                : (path,
                    new FileInfo(path).Length,
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))),
                    File.GetLastWriteTimeUtc(path)))];

    // Cancels as soon as the last thing that the check reads through the file system is read, so
    // that the comparison itself is under way when the cancellation comes.
    private sealed class CancellingFileSystem(string lastRead, CancellationTokenSource source) : IFileSystem
    {
        private readonly PhysicalFileSystem _inner = new();

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public void CreateDirectory(string path) => _inner.CreateDirectory(path);

        public bool FileExists(string path) => _inner.FileExists(path);

        public async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken)
        {
            var bytes = await _inner.ReadAllBytesAsync(path, cancellationToken);
            if (Path.GetFileName(path) == lastRead)
            {
                await source.CancelAsync();
            }

            return bytes;
        }

        public Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            _inner.WriteAllBytesAsync(path, bytes, cancellationToken);

        public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes) => _inner.WriteAllBytes(path, bytes);

        public void ReplaceFile(string sourcePath, string destinationPath) =>
            _inner.ReplaceFile(sourcePath, destinationPath);

        public void DeleteFile(string path) => _inner.DeleteFile(path);
    }
}

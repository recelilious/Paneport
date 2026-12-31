// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Security.Cryptography;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Tests.Launch;
using Xunit;

namespace Paneport.Core.Tests.Classification;

// S7.2.1: the install-folder scan of a Steam title, one test for each marker case of
// docs/design/steam-classification.md section 3, and the guarantee that the scan only reads
// (section 2). The folders are synthetic (tools/Shared/SyntheticImage.cs).
public sealed class SteamFolderScanTests : IDisposable
{
    private const string Main = SyntheticFolder.MainProgram;

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void ASteamApiLibraryInANestedFolderIsFound()
    {
        var result = ClassifyKind("steam-api-nested");

        var finding = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(
                ClassificationMarker.SteamApi,
                ClassificationReason.SteamApiFile,
                "Engine/Binaries/ThirdParty/Steamworks/Win64/steam_api64.dll",
                true),
            finding);
        Assert.True(result.Drm.SteamApi);
        Assert.False(result.Drm.SteamStub);
        Assert.False(result.Drm.SteamAppIdFile);
    }

    [Fact]
    public void AnImportOfTheApiThroughTheImportTableIsFound()
    {
        var result = ClassifyKind("steam-api-import");

        var finding = Assert.Single(result.Findings);
        Assert.Equal(ClassificationReason.SteamApiImport, finding.Reason);
        Assert.Equal("engine.dll", finding.Path);
        Assert.True(finding.Certain);
        Assert.True(result.Drm.SteamApi);
    }

    [Fact]
    public void AnImportOfTheApiInCapitalsThroughTheDelayLoadTableOnlyIsFound()
    {
        var result = ClassifyKind("steam-api-delay-upper");

        var finding = Assert.Single(result.Findings);
        Assert.Equal(ClassificationReason.SteamApiImport, finding.Reason);
        Assert.Equal("engine.dll", finding.Path);
        Assert.True(finding.Certain);
        Assert.True(result.Drm.SteamApi);
    }

    [Fact]
    public void ASteamAppIdFileSetsOnlyItsOwnMarker()
    {
        var result = ClassifyKind("app-id");

        Assert.True(result.Drm.SteamAppIdFile);
        Assert.False(result.Drm.SteamApi);
        Assert.False(result.Drm.SteamStub);
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void AProgramFileThatCannotBeParsedLeavesTheApiNotRuledOut()
    {
        var result = ClassifyKind("unparseable-program");

        var finding = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(
                ClassificationMarker.SteamApi, ClassificationReason.UnreadableProgram, "tools/helper.exe", false),
            finding);
        Assert.True(result.Drm.SteamApi);
        Assert.False(result.Drm.SteamStub);
    }

    // S8.6.4: the classification of a Steam title, where the wrapper's section counts in every
    // program file, so a program whose sections cannot be read leaves it not ruled out.
    [Fact]
    public void AProgramOfASteamTitleWhoseSectionsCannotBeReadLeavesTheWrapperNotRuledOut()
    {
        SyntheticFolder.Write(_folder.Path, "clean");
        var broken = new SyntheticImage().Build();
        var header = BinaryPrimitives.ReadInt32LittleEndian(broken.AsSpan(0x3C));
        BinaryPrimitives.WriteUInt16LittleEndian(broken.AsSpan(header + 6), ushort.MaxValue);
        File.WriteAllBytes(_folder.FileOf("launcher.exe"), broken);

        var result = FolderClassifier.Classify(_folder.Path, Main, null, null, true, TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new(ClassificationMarker.SteamApi, ClassificationReason.UnreadableProgram, "launcher.exe", false),
                new(ClassificationMarker.SteamStub, ClassificationReason.UnreadableProgram, "launcher.exe", false),
            ],
            result.Findings);
        Assert.True(result.Drm.SteamStub);

        // An added program's wrapper is read from the main program alone.
        Assert.False(Classify().Drm.SteamStub);
    }

    // A file with a program's name and no PE header is no program that could be wrapped.
    [Fact]
    public void AFileOfASteamTitleWithoutAPeHeaderLeavesOnlyTheApiNotRuledOut()
    {
        SyntheticFolder.Write(_folder.Path, "unparseable-program");

        var result = FolderClassifier.Classify(_folder.Path, Main, null, null, true, TestContext.Current.CancellationToken);

        Assert.True(result.Drm.SteamApi);
        Assert.False(result.Drm.SteamStub);
    }

    [Fact]
    public void APeImageOfAnOddNameIsReadAndItsImportIsFound()
    {
        var result = ClassifyKind("odd-program-name");

        var finding = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(
                ClassificationMarker.SteamApi, ClassificationReason.SteamApiImport, "plugins/render.asi", true),
            finding);
        Assert.True(result.Drm.SteamApi);
    }

    [Fact]
    public void ACleanFolderSetsNoMarkerAndLeavesCegUnknown()
    {
        var result = ClassifyKind("clean");

        Assert.Empty(result.Findings);
        Assert.Equal(
            new DrmClassification { SteamApi = false, SteamStub = false, SteamAppIdFile = false, Ceg = CegStatus.Unknown },
            result.Drm);
    }

    [Fact]
    public void TheScanChangesNothingInAFolderOfEveryKind()
    {
        // Every kind goes into a folder of its own below the title's folder, so that the scan meets
        // all of their files in one walk.
        foreach (var kind in SyntheticFolder.Kinds)
        {
            SyntheticFolder.Write(Path.Combine(_folder.Path, kind), kind);
        }

        var before = Snapshot();
        Assert.NotEmpty(before.Files);

        var result = FolderClassifier.Classify(_folder.Path, "clean/" + Main, TestContext.Current.CancellationToken);

        Assert.True(result.Drm.SteamApi);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void NoAppIdFileIsCreatedInAFolderThatHadNone()
    {
        SyntheticFolder.Write(_folder.Path, "steam-api-import");

        Classify();

        Assert.Empty(FilesOf.Matching(_folder.Path, "steam_appid.txt"));
        Assert.False(File.Exists(_folder.FileOf("steam_appid.txt")));
    }

    [Fact]
    public void TheScanCountsEveryFileAndReadsOnlyTheStartOfAnArchive()
    {
        SyntheticFolder.Write(_folder.Path, "clean");
        Directory.CreateDirectory(_folder.FileOf("content"));
        File.WriteAllBytes(_folder.FileOf("content/level.pak"), new byte[4 * 1024 * 1024]);
        var files = Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories).ToList();
        var programs = new FileInfo(_folder.FileOf(Main)).Length + new FileInfo(_folder.FileOf("engine.dll")).Length;

        var result = Classify();

        // The archive costs its first 64 bytes; the two programs at most their own size.
        Assert.Equal(files.Count, result.FilesSeen);
        Assert.InRange(result.BytesRead, 64 + 1, programs + (files.Count * 68));
    }

    [Fact]
    public void AFileThatCannotBeOpenedLeavesTheApiNotRuledOutAndTheRestOfTheFolderIsStillRead()
    {
        SyntheticFolder.Write(_folder.Path, "steam-api-nested");
        var locked = _folder.FileOf("locked.pak");
        File.WriteAllBytes(locked, [1, 2, 3, 4]);
        FileStream? held = null;
        var blocked = true;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                held = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            else
            {
                File.SetUnixFileMode(locked, UnixFileMode.None);

                // A user that is root reads the file whatever its mode, so the scan finds nothing to
                // refuse; then the test only checks that the scan does not throw.
                blocked = !string.Equals(Environment.UserName, "root", StringComparison.Ordinal);
            }

            var result = Classify();

            if (!blocked)
            {
                Assert.NotNull(result);
                return;
            }

            Assert.Contains(
                result.Findings,
                finding => finding.Reason == ClassificationReason.UnreadableProgram
                    && finding.Marker == ClassificationMarker.SteamApi
                    && !finding.Certain
                    && finding.Path == "locked.pak");
            Assert.Contains(
                result.Findings,
                finding => finding.Reason == ClassificationReason.SteamApiFile && finding.Certain);
            Assert.True(result.Drm.SteamApi);
            Assert.False(result.Drm.SteamStub);
            Assert.False(result.Drm.SteamAppIdFile);

            // Of a Steam title the file might be a program with the wrapper's section.
            var steam = FolderClassifier.Classify(_folder.Path, Main, null, null, true, TestContext.Current.CancellationToken);
            Assert.True(steam.Drm.SteamStub);
        }
        finally
        {
            held?.Dispose();
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
    }

    [Fact]
    public void ALinkToAFolderIsNotFollowedAndLeavesTheApiNotRuledOut()
    {
        using var outside = new TemporaryFolder();
        var outsideFolder = outside.FileOf("elsewhere");
        Directory.CreateDirectory(outsideFolder);
        File.WriteAllBytes(Path.Combine(outsideFolder, "steam_api64.dll"), new SyntheticImage { IsDll = true }.Build());
        SyntheticFolder.Write(_folder.Path, "clean");
        if (!LinkSupport.TryCreateFolderLink(_folder.FileOf("linked-folder"), outsideFolder))
        {
            // This system does not let the test create links (Windows without developer mode).
            Assert.Skip("This system does not let the test create links.");
            return;
        }

        var before = SnapshotOf(outside.Path);

        var result = Classify();

        // The link is reported and not entered: the Steam API behind it is not among the findings.
        Assert.DoesNotContain(result.Findings, finding => finding.Reason == ClassificationReason.SteamApiFile);
        var link = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamApi, ClassificationReason.LinkNotFollowed, "linked-folder", false),
            link);
        Assert.True(result.Drm.SteamApi);
        Assert.Equal(before, SnapshotOf(outside.Path));
    }

    [Fact]
    public void ALinkToAFileIsNotOpenedAndLeavesTheApiNotRuledOut()
    {
        using var outside = new TemporaryFolder();
        var outsideFile = outside.FileOf("target.dll");
        File.WriteAllBytes(outsideFile, new SyntheticImage { IsDll = true }.Build());
        SyntheticFolder.Write(_folder.Path, "clean");
        if (!LinkSupport.TryCreateFileLink(_folder.FileOf("linked-file.dll"), outsideFile))
        {
            // This system does not let the test create links (Windows without developer mode).
            Assert.Skip("This system does not let the test create links.");
            return;
        }

        var before = SnapshotOf(outside.Path);

        var result = Classify();

        var link = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamApi, ClassificationReason.LinkNotFollowed, "linked-file.dll", false),
            link);
        Assert.True(result.Drm.SteamApi);
        Assert.Equal(before, SnapshotOf(outside.Path));
    }

    [Fact]
    public void ALinkThreeFoldersDownIsNotFollowedAndLeavesTheApiNotRuledOut()
    {
        using var outside = new TemporaryFolder();
        var outsideFolder = outside.FileOf("elsewhere");
        Directory.CreateDirectory(outsideFolder);
        File.WriteAllBytes(Path.Combine(outsideFolder, "steam_api64.dll"), new SyntheticImage { IsDll = true }.Build());
        SyntheticFolder.Write(_folder.Path, "clean");
        var deep = Path.Combine(_folder.Path, "one", "two", "three");
        Directory.CreateDirectory(deep);
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(deep, "linked-folder"), outsideFolder))
        {
            Assert.Skip("This system does not let the test create links.");
            return;
        }

        var before = SnapshotOf(outside.Path);

        var result = Classify();

        Assert.DoesNotContain(result.Findings, finding => finding.Reason == ClassificationReason.SteamApiFile);
        var link = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamApi, ClassificationReason.LinkNotFollowed, "one/two/three/linked-folder", false),
            link);
        Assert.True(result.Drm.SteamApi);
        Assert.Equal(before, SnapshotOf(outside.Path));
    }

    [Fact]
    public void ALinkAsTheInstallFolderItselfIsNotFollowedAndLeavesTheApiNotRuledOut()
    {
        using var outside = new TemporaryFolder();
        var outsideFolder = outside.FileOf("elsewhere");
        Directory.CreateDirectory(outsideFolder);
        File.WriteAllBytes(Path.Combine(outsideFolder, "steam_api64.dll"), new SyntheticImage { IsDll = true }.Build());
        using var home = new TemporaryFolder();
        var root = home.FileOf("install");
        if (!LinkSupport.TryCreateFolderLink(root, outsideFolder))
        {
            Assert.Skip("This system does not let the test create links.");
            return;
        }

        var before = SnapshotOf(outside.Path);

        var result = FolderClassifier.Classify(root, Main, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(result.Findings, finding => finding.Reason == ClassificationReason.SteamApiFile);
        Assert.Contains(
            new ClassificationFinding(ClassificationMarker.SteamApi, ClassificationReason.LinkNotFollowed, string.Empty, false),
            result.Findings);
        Assert.True(result.Drm.SteamApi);
        Assert.Equal(before, SnapshotOf(outside.Path));
    }

    [Fact]
    public void ADanglingLinkIsReportedAndNotOpened()
    {
        SyntheticFolder.Write(_folder.Path, "clean");
        if (!LinkSupport.TryCreateFileLink(_folder.FileOf("dangling.dll"), _folder.FileOf("missing-target.dll")))
        {
            Assert.Skip("This system does not let the test create links.");
            return;
        }

        var result = Classify();

        var link = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamApi, ClassificationReason.LinkNotFollowed, "dangling.dll", false),
            link);
        Assert.True(result.Drm.SteamApi);
    }

    // S8.6.6: where the user chose another program, the one that the title starts by itself is judged
    // like it, so the choice takes no doubt away.
    [Theory]
    [InlineData("clean", null)]
    [InlineData("writable", ClassificationReason.WritableEntry)]
    [InlineData("missing", ClassificationReason.UnreadableMainProgram)]
    [InlineData("no program", ClassificationReason.UnreadableMainProgram)]
    [InlineData("wrapped", ClassificationReason.WrapperSection)]
    public void TheTitlesOwnProgramIsJudgedBesideTheChosenOne(string own, ClassificationReason? expected)
    {
        SyntheticFolder.Write(_folder.Path, "clean");
        var image = new SyntheticImage { WritableCode = own == "writable" };
        if (own == "wrapped")
        {
            image.ExtraSections.Add(".bind");
        }

        if (own != "missing")
        {
            File.WriteAllBytes(_folder.FileOf("own.exe"), own == "no program" ? new byte[100] : image.Build());
        }

        var result = FolderClassifier.Classify(
            _folder.Path, Main, "own.exe", null, true, TestContext.Current.CancellationToken);

        var stub = result.Findings.Where(finding => finding.Marker == ClassificationMarker.SteamStub).ToArray();
        Assert.Equal(
            expected is { } reason
                ? [new ClassificationFinding(
                    ClassificationMarker.SteamStub, reason, "own.exe", reason == ClassificationReason.WrapperSection)]
                : [],
            stub);
        Assert.Equal(expected is not null, result.Drm.SteamStub);

        // The program that starts gives the machine.
        Assert.Equal(PeMachine.Amd64, result.Machine);
    }

    [Fact]
    public void AProgramThatIsAlsoTheTitlesOwnIsJudgedOnce()
    {
        SyntheticFolder.Write(_folder.Path, "clean");
        File.WriteAllBytes(_folder.FileOf(Main), new SyntheticImage { WritableCode = true }.Build());

        var result = FolderClassifier.Classify(
            _folder.Path, Main, Main, null, true, TestContext.Current.CancellationToken);

        Assert.Equal(ClassificationReason.WritableEntry, Assert.Single(result.Findings).Reason);
    }

    // Wine keeps a link to a file as a file whose name ends in a question mark.
    [Theory]
    [InlineData("steam_api64.dll?", ClassificationReason.SteamApiFile, true)]
    [InlineData("plugin.dll?", ClassificationReason.LinkNotFollowed, false)]
    public void ALinkToAFileThatWineKeptCountsAsALink(string name, ClassificationReason reason, bool certain)
    {
        SyntheticFolder.Write(_folder.Path, "clean");
        if (OperatingSystem.IsWindows())
        {
            // Windows allows no name with a question mark, so there is nothing to read here.
            Assert.ThrowsAny<IOException>(() => File.WriteAllBytes(_folder.FileOf(name), []));
            return;
        }

        File.WriteAllBytes(_folder.FileOf(name), []);

        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamApi, reason, name, certain),
            Assert.Single(Classify().Findings));
    }

    [Fact]
    public void AnArchiveCostsExactlyItsFirst64BytesOfReads()
    {
        Directory.CreateDirectory(_folder.Path);
        File.WriteAllBytes(_folder.FileOf("level.pak"), new byte[4 * 1024 * 1024]);

        var result = FolderClassifier.Classify(_folder.Path, null, TestContext.Current.CancellationToken);

        Assert.Equal(1, result.FilesSeen);
        Assert.Equal(64, result.BytesRead);
    }

    private ClassificationResult ClassifyKind(string kind)
    {
        SyntheticFolder.Write(_folder.Path, kind);
        return Classify();
    }

    private ClassificationResult Classify() =>
        FolderClassifier.Classify(_folder.Path, Main, TestContext.Current.CancellationToken);

    // Every file with its relative path, size, hash and both timestamps, and every directory.
    private FolderSnapshot Snapshot() => SnapshotOf(_folder.Path);

    private static FolderSnapshot SnapshotOf(string folder)
    {
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => new FileState(
                System.IO.Path.GetRelativePath(folder, file),
                new FileInfo(file).Length,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))),
                File.GetLastWriteTimeUtc(file),
                File.GetCreationTimeUtc(file)))
            .ToList();
        var directories = Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)
            .Select(directory => System.IO.Path.GetRelativePath(folder, directory))
            .Order(StringComparer.Ordinal)
            .ToList();
        return new FolderSnapshot(files, directories);
    }

    private sealed record FileState(string Path, long Size, string Hash, DateTime Written, DateTime Created);

    private sealed record FolderSnapshot(IReadOnlyList<FileState> Files, IReadOnlyList<string> Directories)
    {
        public bool Equals(FolderSnapshot? other) =>
            other is not null && Files.SequenceEqual(other.Files) && Directories.SequenceEqual(other.Directories);

        public override int GetHashCode() => Files.Count;
    }
}

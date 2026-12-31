// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Xunit;

namespace Paneport.Core.Tests.Classification;

// S6.5.2: every marker of C-0007 section 5, in every place that it names, over folders of synthetic
// files (tools/Shared/SyntheticImage.cs). The classifier reads the files and never changes them.
public sealed class FolderClassifierTests : IDisposable
{
    private const string Main = SyntheticFolder.MainProgram;

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void ACleanProgramInACleanFolderClassifiesAsClean()
    {
        var result = ClassifyKind("clean");

        Assert.Empty(result.Findings);
        Assert.Equal(
            new DrmClassification { SteamApi = false, SteamStub = false, SteamAppIdFile = false, Ceg = CegStatus.Unknown },
            result.Drm);
        Assert.Equal(PeMachine.Amd64, result.Machine);
    }

    [Theory]
    [InlineData("steam-api-file", ClassificationReason.SteamApiFile, "bin/Steam_API64.DLL")]
    [InlineData("steam-api-import", ClassificationReason.SteamApiImport, "engine.dll")]
    [InlineData("steam-api-delay", ClassificationReason.SteamApiImport, "engine.dll")]
    public void TheSteamApiIsFoundAsAFileAndAsAnImportInAnyLetterCase(
        string kind, ClassificationReason reason, string path)
    {
        var result = ClassifyKind(kind);

        var finding = Assert.Single(result.Findings);
        Assert.Equal(new ClassificationFinding(ClassificationMarker.SteamApi, reason, path, true), finding);
        Assert.True(result.Drm.SteamApi);
        Assert.False(result.Drm.SteamStub);
    }

    [Theory]
    [InlineData("steam_api.dll")]
    [InlineData("STEAM_API.DLL")]
    [InlineData("steam_api64")]
    public void AnImportOfTheMainProgramCountsWithOrWithoutItsExtension(string library)
    {
        var main = Clean();
        main.Imports.Add(library);
        Write(Main, main);

        var result = Classify();

        var finding = Assert.Single(result.Findings);
        Assert.Equal(ClassificationReason.SteamApiImport, finding.Reason);
        Assert.Equal(Main, finding.Path);
    }

    [Fact]
    public void ADelayLoadImportWrittenAsAVirtualAddressIsRead()
    {
        var main = Clean();
        main.Machine = 0x014C;
        main.DelayImports.Add("steam_api.dll");
        main.DelayUsesVirtualAddresses = true;
        Write(Main, main);

        var result = Classify();

        Assert.Equal(ClassificationReason.SteamApiImport, Assert.Single(result.Findings).Reason);
        Assert.Equal(PeMachine.I386, result.Machine);
    }

    [Fact]
    public void AFileOfAnotherNameThatHoldsAProgramIsReadToo()
    {
        Write(Main, Clean());
        var plugin = new SyntheticImage { IsDll = true };
        plugin.Imports.Add("steam_api64.dll");
        Write("plugins/sound.mod", plugin);

        var finding = Assert.Single(Classify().Findings);

        Assert.Equal("plugins/sound.mod", finding.Path);
        Assert.Equal(ClassificationReason.SteamApiImport, finding.Reason);
    }

    [Fact]
    public void AFileThatOnlyNamesTheApiInItsTextIsNotAMarker()
    {
        Write(Main, Clean());
        File.WriteAllText(_folder.FileOf("notes.txt"), "steam_api64.dll");
        File.WriteAllText(_folder.FileOf("steam_api.txt"), "no");

        Assert.Empty(Classify().Findings);
    }

    [Fact]
    public void TheWrapperSectionIsFoundOnTheMainProgram()
    {
        var result = ClassifyKind("wrapper");

        Assert.True(result.Drm.SteamStub);
        Assert.False(result.Drm.SteamApi);
        Assert.Contains(
            result.Findings,
            finding => finding is { Reason: ClassificationReason.WrapperSection, Certain: true, Path: Main });
    }

    [Fact]
    public void TheWrapperSectionIsFoundWhereverTheEntryPointIs()
    {
        var main = Clean();
        main.ExtraSections.Add(".bind");
        main.ExtraSections.Add(".rsrc");
        Write(Main, main);

        var finding = Assert.Single(Classify().Findings);

        Assert.Equal(ClassificationReason.WrapperSection, finding.Reason);
    }

    [Fact]
    public void TheAppIdFileIsRecordedAndBlocksNothingByItself()
    {
        var result = ClassifyKind("app-id");

        Assert.True(result.Drm.SteamAppIdFile);
        Assert.False(result.Drm.SteamApi);
        Assert.False(result.Drm.SteamStub);
        Assert.Empty(result.Findings);
    }

    public static TheoryData<string, ClassificationReason> UnusualPrograms => new()
    {
        { "no-entry", ClassificationReason.MalformedMainProgram },
        { "library", ClassificationReason.MalformedMainProgram },
        { "truncated", ClassificationReason.MalformedMainProgram },
        { "entry-outside", ClassificationReason.EntryOutsideCode },
        { "entry-not-executable", ClassificationReason.EntryOutsideCode },
        { "writable-entry", ClassificationReason.WritableEntry },
        { "entry-last", ClassificationReason.EntryInLastSection },
    };

    [Theory]
    [MemberData(nameof(UnusualPrograms))]
    public void AnUnusualMainProgramIsNeverClean(string unusual, ClassificationReason reason)
    {
        var main = Clean();
        switch (unusual)
        {
            case "no-entry":
                main.NoEntryPoint = true;
                break;
            case "library":
                main.IsDll = true;
                break;
            case "truncated":
                main.Truncate = 100;
                break;
            case "entry-outside":
                main.EntrySection = 9;
                break;
            case "entry-not-executable":
                main.CodeNotExecutable = true;
                break;
            case "writable-entry":
                main.WritableCode = true;
                break;
            default:
                main.ExtraSections.Add(".last");
                main.ExtraSectionsExecutable = true;
                main.EntrySection = 2;
                break;
        }

        Write(Main, main);

        var result = Classify();

        Assert.True(result.Drm.SteamStub);
        Assert.Contains(
            result.Findings,
            finding => finding.Marker == ClassificationMarker.SteamStub && finding.Reason == reason && !finding.Certain);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(63)]
    [InlineData(150)]
    public void AFileThatIsNoReadableProgramIsUncertainForBothMarkers(int length)
    {
        File.WriteAllBytes(_folder.FileOf(Main), Clean().Build()[..length]);

        var result = Classify();

        Assert.True(result.Drm.SteamApi);
        Assert.True(result.Drm.SteamStub);
        Assert.All(result.Findings, finding => Assert.False(finding.Certain));
        Assert.Null(result.Machine);
    }

    [Fact]
    public void AnImportTableThatCannotBeReadLeavesTheApiUncertain()
    {
        var main = Clean();
        var bytes = main.Build();

        // The name address of the first import descriptor, which opens the second section, now
        // points far outside the image.
        bytes.AsSpan(0x600 + 12, 4).Fill(0x7F);
        File.WriteAllBytes(_folder.FileOf(Main), bytes);

        var finding = Assert.Single(Classify().Findings);

        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamApi, ClassificationReason.UnreadableImports, Main, false),
            finding);
    }

    [Fact]
    public void AMainProgramThatIsNotThereIsUncertain()
    {
        Write("other.exe", Clean());

        var result = Classify();

        Assert.True(result.Drm.SteamStub);
        Assert.Equal(ClassificationReason.UnreadableMainProgram, Assert.Single(result.Findings).Reason);
    }

    // A folder link is a junction on Windows and a symbolic link elsewhere, and needs no privilege.
    [Theory]
    [InlineData("steam_api.dll", ClassificationReason.SteamApiFile, true)]
    [InlineData("bin/STEAM_API64.DLL", ClassificationReason.SteamApiFile, true)]
    [InlineData("steam_api", ClassificationReason.LinkNotFollowed, false)]
    [InlineData("steam_api.dll.bak", ClassificationReason.LinkNotFollowed, false)]
    public void ALinkUnderTheApisFileNameCountsAsFound(string path, ClassificationReason reason, bool certain)
    {
        using var outside = new TemporaryFolder();
        var target = outside.FileOf("elsewhere");
        Directory.CreateDirectory(target);
        Write(Main, Clean());
        Directory.CreateDirectory(Path.GetDirectoryName(_folder.FileOf(path))!);
        Assert.True(LinkSupport.TryCreateFolderLink(_folder.FileOf(path), target));

        var result = Classify();

        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamApi, reason, path, certain),
            Assert.Single(result.Findings));
        Assert.True(result.Drm.SteamApi);
    }

    [Fact]
    public void TheFoldersFilesAreUnchanged()
    {
        SyntheticFolder.Write(_folder.Path, "steam-api-delay");
        File.WriteAllText(_folder.FileOf("steam_appid.txt"), "0");
        var before = Snapshot();

        Classify();

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void EveryKindOfTheToolIsFlaggedExceptTheCleanOneAndTheAppIdFile()
    {
        foreach (var kind in SyntheticFolder.Kinds)
        {
            using var folder = new TemporaryFolder();
            SyntheticFolder.Write(folder.Path, kind);

            var drm = FolderClassifier.Classify(folder.Path, Main, TestContext.Current.CancellationToken).Drm;

            Assert.Equal(kind is not ("clean" or "app-id"), drm.SteamApi == true || drm.SteamStub == true);
        }
    }

    [Fact]
    public void ACancelledClassificationStops()
    {
        Write(Main, Clean());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => FolderClassifier.Classify(_folder.Path, Main, cancelled.Token));
    }

    private static SyntheticImage Clean()
    {
        var image = new SyntheticImage();
        image.Imports.Add("KERNEL32.dll");
        return image;
    }

    private void Write(string relative, SyntheticImage image)
    {
        var path = _folder.FileOf(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, image.Build());
    }

    private ClassificationResult ClassifyKind(string kind)
    {
        SyntheticFolder.Write(_folder.Path, kind);
        return Classify();
    }

    private ClassificationResult Classify() =>
        FolderClassifier.Classify(_folder.Path, Main, TestContext.Current.CancellationToken);

    private List<(string Path, string Hash, DateTime Written)> Snapshot() =>
        [.. Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => (file, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))), File.GetLastWriteTimeUtc(file)))];
}

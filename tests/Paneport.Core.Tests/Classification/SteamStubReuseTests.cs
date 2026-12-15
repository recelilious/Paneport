// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Classification;

// S7.2.2: M6.5's SteamStub detector follows the main program that the entry names
// (docs/design/steam-classification.md section 4). The files are M6.5's synthetic wrapped and
// unwrapped programs.
public sealed class SteamStubReuseTests : IDisposable
{
    private const string Wrapped = "wrapped.exe";
    private const string Clean = "clean.exe";

    private readonly TemporaryFolder _folder = new();

    public SteamStubReuseTests()
    {
        var wrapped = NewProgram();
        wrapped.ExtraSections.Add(".bind");
        wrapped.EntrySection = 2;
        File.WriteAllBytes(_folder.FileOf(Wrapped), wrapped.Build());
        File.WriteAllBytes(_folder.FileOf(Clean), NewProgram().Build());
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void AWrappedMainProgramSetsSteamStubCertainly()
    {
        var result = Classify(Wrapped);

        Assert.True(result.Drm.SteamStub);
        Assert.Contains(
            result.Findings,
            finding => finding is
            {
                Marker: ClassificationMarker.SteamStub,
                Reason: ClassificationReason.WrapperSection,
                Path: Wrapped,
                Certain: true,
            });
    }

    [Fact]
    public void AWrappedFileThatIsNotTheMainProgramDoesNotSetSteamStub()
    {
        var result = Classify(Clean);

        Assert.False(result.Drm.SteamStub);
        Assert.False(result.Drm.SteamApi);
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void NoMainProgramLeavesSteamStubNotRuledOutAndStillScansTheApi()
    {
        var library = NewProgram();
        library.IsDll = true;
        library.Imports.Add("steam_api64.dll");
        File.WriteAllBytes(_folder.FileOf("engine.dll"), library.Build());

        var result = Classify(null);

        Assert.True(result.Drm.SteamStub);
        Assert.True(result.Drm.SteamApi);
        var stub = Assert.Single(result.Findings, finding => finding.Marker == ClassificationMarker.SteamStub);
        Assert.Equal(
            new ClassificationFinding(ClassificationMarker.SteamStub, ClassificationReason.NoMainProgram, string.Empty, false),
            stub);
        Assert.Equal("engine.dll", Assert.Single(result.Findings, finding => finding.Marker == ClassificationMarker.SteamApi).Path);
        Assert.Null(result.Machine);
    }

    [Fact]
    public void NoMainProgramInAFolderWithoutTheApiLeavesTheApiClear()
    {
        var result = Classify(null);

        Assert.False(result.Drm.SteamApi);
        Assert.True(result.Drm.SteamStub);
    }

    [Fact]
    public void AMainProgramInAnotherLetterCaseIsUnreadable()
    {
        var result = Classify("WRAPPED.EXE");

        Assert.True(result.Drm.SteamStub);
        var finding = Assert.Single(result.Findings);
        Assert.Equal(
            new ClassificationFinding(
                ClassificationMarker.SteamStub, ClassificationReason.UnreadableMainProgram, "WRAPPED.EXE", false),
            finding);
    }

    private static SyntheticImage NewProgram()
    {
        var image = new SyntheticImage();
        image.Imports.Add("KERNEL32.dll");
        return image;
    }

    private ClassificationResult Classify(string? mainProgram) =>
        FolderClassifier.Classify(_folder.Path, mainProgram, TestContext.Current.CancellationToken);
}

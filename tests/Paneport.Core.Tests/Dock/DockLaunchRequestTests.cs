// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.0.1: the configuration of a Dock session (docs/design/dock-host.md sections 4.1 and 7.1).
public sealed class DockLaunchRequestTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public DockLaunchRequestTests()
    {
        Directory.CreateDirectory(_folder.FileOf("game"));
        File.WriteAllBytes(_folder.FileOf(DockLaunchRequest.Program), [0x4D, 0x5A]);
    }

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(CegStatus.Yes, true)]
    [InlineData(CegStatus.No, false)]
    [InlineData(CegStatus.Unknown, false)]
    [InlineData(null, false)]
    public void OnlyAKnownCegTitleAsksForAPreparation(CegStatus? ceg, bool prepares)
    {
        string[] expected = ["--app", TestEntries.SteamAppId.ToString(CultureInfo.InvariantCulture), "--client", @"C:\Program Files (x86)\Steam", .. prepares ? new[] { "--prepare" } : []];

        Assert.Equal(expected, DockLaunchRequest.ArgumentsFor(TestEntries.SteamAppId, ceg));
        Assert.Equal(expected, Create(Title(entry => entry with { Drm = new DrmClassification { Ceg = ceg } })).Config!.Arguments);
    }

    [Fact]
    public void TheTitlesOwnProgramArgumentsAndArchitectureAreNotTheSessions()
    {
        var (config, problem) = Create(Title(entry => entry with
        {
            Executable = new ExecutableSpec { Path = "bin/game.exe", WorkingDirectory = "bin", Arguments = ["-windowed"] },
        }));

        Assert.Null(problem);
        Assert.Equal("dockhost.exe", config!.Program);
        Assert.DoesNotContain("-windowed", config.Arguments);
        Assert.False(config.CapturesOutput);
    }

    // Section 4.2: the game lies on the library drive under its folder's name, and D: is the Dock host's folder.
    [Fact]
    public void TheHelperPolicyLooksAtTheTitlesFolderOnTheLibraryDrive()
    {
        var config = Create(Title(entry => entry with
        {
            HelperPolicy = new HelperPolicy { BlockedExecutables = ["Reporter.exe"], HelperExecutables = ["Updater.exe"] },
        })).Config!;

        Assert.Equal(@"L:\steamapps\common\game", config.InstallFolder);
        Assert.Equal(["Reporter.exe"], config.BlockedExecutables);
        Assert.Equal(["Updater.exe"], config.HelperExecutables);
        Assert.Equal(ProgramRole.DockHost, config.Role);
    }

    [Fact]
    public void TheTitlesUpscalingAppliesToADockSessionToo()
    {
        var config = Create(Title(entry => entry with { Graphics = new GraphicsSettings { MetalFx = MetalFxMode.Spatial } })).Config!;

        Assert.Contains(config.Environment, pair => pair.Value.Contains("2622x1206", StringComparison.Ordinal));
    }

    [Fact]
    public void ATitleWithoutAKnownProgramStartsToo() => Assert.NotNull(Create(Title(entry => entry)).Config);

    [Theory]
    [InlineData(3000, 3000 + DockLaunchRequest.MemoryAllowanceMiB)]
    [InlineData(null, null)]
    public void TheMemoryEstimateGetsTheAllowanceOfTheDockHost(int? estimate, int? expected) => Assert.Equal(
        expected, Create(Title(entry => entry with { MemoryEstimateMiB = estimate })).Config!.MemoryEstimateMiB);

    [Fact]
    public void AMissingGameFolderOrDockHostIsRefused()
    {
        File.Delete(_folder.FileOf(DockLaunchRequest.Program));
        Assert.Equal((null, DockTexts.Fault), Create(Title(entry => entry)));

        Directory.Delete(_folder.FileOf("game"));
        Assert.Equal((null, "The game's folder is missing."), Create(Title(entry => entry)));
    }

    [Fact]
    public void AnInstallOfAnotherTitleIsAFault() => Assert.Throws<ArgumentException>(() => DockLaunchRequest.Create(
        Title(entry => entry), new SteamInstall(481, _folder.FileOf("game"), "content"), _folder.Path, "en", _folder.FileOf("shaders"), 60, ScreenPixels.Unknown));

    private (GameSessionConfig? Config, string? Problem) Create(CompatTitle title) => DockLaunchRequest.Create(
        title,
        new SteamInstall(TestEntries.SteamAppId, _folder.FileOf("game"), "content"),
        _folder.Path,
        "en",
        _folder.FileOf("shaders"),
        60,
        new ScreenPixels(2622, 1206));

    private static CompatTitle Title(Func<TitleEntry, TitleEntry> change)
    {
        var bundled = change(TestEntries.Steam());
        return new CompatTitle(
            TitleEntryResult.Loaded(bundled), TitleEntryResult.Missing, CompatPrecedence.Merge(TestEntries.SteamId, bundled, null));
    }
}

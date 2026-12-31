// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// S7.2.4: the session configuration of a Steam title that starts directly.
public sealed class DirectLaunchRequestTests : IDisposable
{
    private static readonly SteamLaunchDecision s_direct = new(SteamLaunchVerdict.Direct, []);

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void TheRequestCarriesTheEntrysProgramFolderAndArguments()
    {
        var install = Install();

        var (config, problem) = DirectLaunchRequest.Create(
            s_direct, Title(["--windowed"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(problem);
        Assert.Equal("bin/game.exe", config!.Program);
        Assert.Equal(install.InstallFolder, config.ProgramFolder);
        Assert.Equal(["--windowed"], config.Arguments);
        Assert.Null(config.GameBuild);
    }

    [Fact]
    public void TheGameBuildIsTheBuildIdAsInvariantTextOrNullWhenUnknown()
    {
        var known = Install() with { BuildId = 12_345_678 };

        var (withBuild, _) = DirectLaunchRequest.Create(s_direct, Title(["-a"]), known, "en-US", "/caches", 120, ScreenPixels.Unknown);
        var (withoutBuild, _) = DirectLaunchRequest.Create(
            s_direct, Title(["-a"]), known with { BuildId = null }, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Equal("12345678", withBuild!.GameBuild);
        Assert.Null(withoutBuild!.GameBuild);
    }

    [Fact]
    public void TheEnvironmentHoldsNoSteamVariable()
    {
        var (config, _) = DirectLaunchRequest.Create(s_direct, Title(["-a"]), Install(), "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.All(config!.Environment, pair => Assert.False(DirectLaunchRequest.IsSteamVariable(pair.Key)));
        var names = config.Environment.Select(pair => pair.Key).ToArray();
        Assert.Contains("LANG", names);
        Assert.Contains("LC_ALL", names);
        Assert.Contains("WINEDLLOVERRIDES", names);
    }

    [Fact]
    public void TheInstallFolderIsNeitherChangedNorGivenAnAppIdFile()
    {
        var install = Install();
        var before = Snapshot(install.InstallFolder);

        DirectLaunchRequest.Create(s_direct, Title(["-a"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Equal(before, Snapshot(install.InstallFolder));
        Assert.Empty(FilesOf.Matching(install.InstallFolder, "steam_appid.txt"));
    }

    [Fact]
    public void ADecisionThatIsNotDirectIsRefused()
    {
        var (config, problem) = DirectLaunchRequest.Create(
            new SteamLaunchDecision(SteamLaunchVerdict.Dock, []), Title(["-a"]), Install(), "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(config);
        Assert.NotNull(problem);
    }

    [Fact]
    public void AStartWithoutSteamMakesTheRequestOfTheDirectPath()
    {
        var install = Install();
        var before = Snapshot(install.InstallFolder);
        var decision = new SteamLaunchDecision(SteamLaunchVerdict.WithoutSteam, [SteamLaunchReason.SteamApiFound]);

        var (config, problem) = DirectLaunchRequest.Create(
            decision, Title(["-a"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);
        var (direct, _) = DirectLaunchRequest.Create(
            s_direct, Title(["-a"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(problem);
        Assert.Equal(direct!.Program, config!.Program);
        Assert.Equal(direct.Arguments, config.Arguments);
        Assert.Equal(direct.Environment, config.Environment);
        Assert.All(config.Environment, pair => Assert.False(DirectLaunchRequest.IsSteamVariable(pair.Key)));
        Assert.Equal(before, Snapshot(install.InstallFolder));
        Assert.Empty(FilesOf.Matching(install.InstallFolder, "steam_appid.txt"));
    }

    [Fact]
    public void AMissingProgramFileIsRefused()
    {
        var install = Install();
        File.Delete(Path.Combine(install.InstallFolder, "bin", "game.exe"));

        var (config, problem) = DirectLaunchRequest.Create(s_direct, Title(["-a"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(config);
        Assert.NotNull(problem);
    }

    [Fact]
    public void AMissingInstallFolderIsRefused()
    {
        var install = Install() with { InstallFolder = _folder.FileOf("nowhere") };

        var (config, problem) = DirectLaunchRequest.Create(s_direct, Title(["-a"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(config);
        Assert.NotNull(problem);
    }

    [Fact]
    public void DeviceArgumentsMustBeTheReviewedOnes()
    {
        var install = Install();

        var (equal, _) = DirectLaunchRequest.Create(
            s_direct, Title(["-a", "b"], deviceArguments: ["-a", "b"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);
        var (differ, problem) = DirectLaunchRequest.Create(
            s_direct, Title(["-a", "b"], deviceArguments: ["-a", "c"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);
        var (extra, _) = DirectLaunchRequest.Create(
            s_direct, Title(["-a"], deviceArguments: ["-a", "-x"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.NotNull(equal);
        Assert.Null(differ);
        Assert.Equal("The program's arguments or working directory on this device are not the reviewed ones.", problem);
        Assert.Null(extra);
    }

    // The helper's reviewed entry starts bin/game.exe in "bin", which is the program's own folder.
    [Theory]
    [InlineData("bin", "bin", true)]
    [InlineData("bin", "bin/", true)]
    [InlineData("bin", null, true)]
    [InlineData(null, "bin", true)]
    [InlineData(".", "", true)]
    [InlineData("bin", ".", false)]
    [InlineData("bin", "mods", false)]
    [InlineData(".", null, false)]
    [InlineData(null, "/", false)]
    public void ADeviceWorkingDirectoryMustBeTheReviewedOne(string? reviewed, string? device, bool starts)
    {
        var install = Install();
        Directory.CreateDirectory(Path.Combine(install.InstallFolder, "mods"));

        var (config, problem) = DirectLaunchRequest.Create(
            s_direct,
            Title(["-a"], deviceArguments: ["-a"], reviewed, device),
            install,
            "en-US",
            "/caches",
            120,
            ScreenPixels.Unknown);

        Assert.Equal(starts, config is not null);
        Assert.Equal(
            starts ? null : "The program's arguments or working directory on this device are not the reviewed ones.",
            problem);
    }

    [Fact]
    public void NullAndEmptyDeviceArgumentsAreEqual()
    {
        var (config, problem) = DirectLaunchRequest.Create(
            s_direct, Title(null, deviceArguments: []), Install(), "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(problem);
        Assert.NotNull(config);
    }

    // Stage S8.6.6: a program that the user chose is a path alone. It starts in its own folder,
    // without arguments and without a Steam variable.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChosenProgramStartsInItsOwnFolderWithNothingElse(bool reviewed)
    {
        var install = Install();
        Directory.CreateDirectory(Path.Combine(install.InstallFolder, "tools"));
        File.WriteAllBytes(Path.Combine(install.InstallFolder, "tools", "editor.exe"), [0x4D, 0x5A]);

        var (config, problem) = DirectLaunchRequest.Create(
            s_direct, Chosen(new ExecutableSpec { Path = "tools/editor.exe" }, reviewed), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(problem);
        Assert.Equal("tools/editor.exe", config!.Program);
        // No working folder of its own: the program starts in the folder that it lies in.
        Assert.Null(config.WorkingFolder);
        Assert.Empty(config.Arguments);
        Assert.All(config.Environment, pair => Assert.False(DirectLaunchRequest.IsSteamVariable(pair.Key)));
    }

    // A newer version of the app can bring an entry that names the very program that the user chose.
    [Fact]
    public void AChosenProgramThatIsReviewedLaterStartsAsItWasReviewed()
    {
        var install = Install();

        var (config, problem) = DirectLaunchRequest.Create(
            s_direct, Chosen(new ExecutableSpec { Path = "bin/game.exe" }, reviewed: true), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(problem);
        Assert.Equal("bin/game.exe", config!.Program);
        Assert.Equal(["-a"], config.Arguments);
    }

    [Theory]
    [InlineData(true, "-x", null)]
    [InlineData(true, null, "tools")]
    [InlineData(false, "-x", null)]
    [InlineData(false, null, ".")]
    public void AnotherProgramWithArgumentsOrAFolderIsRefused(bool reviewed, string? argument, string? folder)
    {
        var install = Install();
        Directory.CreateDirectory(Path.Combine(install.InstallFolder, "tools"));
        File.WriteAllBytes(Path.Combine(install.InstallFolder, "tools", "editor.exe"), [0x4D, 0x5A]);
        var program = new ExecutableSpec
        {
            Path = "tools/editor.exe",
            Arguments = argument is null ? null : [argument],
            WorkingDirectory = folder,
        };

        var (config, problem) = DirectLaunchRequest.Create(
            s_direct, Chosen(program, reviewed), install, "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(config);
        Assert.Equal("The program's arguments or working directory on this device are not the reviewed ones.", problem);
    }

    [Theory]
    [InlineData("SteamAppId")]
    [InlineData("SteamGameId")]
    [InlineData("SteamAppPath")]
    [InlineData("SteamClientLaunch")]
    [InlineData("SteamEnv")]
    [InlineData("SteamPath")]
    [InlineData("SteamOverlayGameId")]
    [InlineData("SteamNoOverlayUIDrawing")]
    [InlineData("STEAMAPPID")]
    [InlineData("steamgameid")]
    [InlineData("sTeAmPath")]
    [InlineData("SteamAnythingElse")]
    public void ASteamVariableIsRecognised(string name) => Assert.True(DirectLaunchRequest.IsSteamVariable(name));

    [Theory]
    [InlineData("LANG")]
    [InlineData("WINEDLLOVERRIDES")]
    [InlineData("PATH")]
    [InlineData("MySteam")]
    public void OtherVariablesAreNotSteamVariables(string name) =>
        Assert.False(DirectLaunchRequest.IsSteamVariable(name));

    [Fact]
    public void AnEnvironmentWithASteamKeyIsRefused()
    {
        var title = Title(["-a"]);
        title = title with
        {
            Effective = title.Effective with
            {
                Environment = new Dictionary<string, string> { ["SteamAppId"] = "1" },
            },
        };

        var (config, problem) = DirectLaunchRequest.Create(s_direct, title, Install(), "en-US", "/caches", 120, ScreenPixels.Unknown);

        Assert.Null(config);
        Assert.Equal("This game's settings name a Steam variable, which Paneport never sets.", problem);
    }

    [Fact]
    public void AnInstallOfAnotherAppIsABug()
    {
        var install = Install() with { AppId = TestEntries.SteamAppId + 1 };

        Assert.Throws<ArgumentException>(
            () => DirectLaunchRequest.Create(s_direct, Title(["-a"]), install, "en-US", "/caches", 120, ScreenPixels.Unknown));
    }

    private SteamInstall Install()
    {
        var folder = Path.Combine(_folder.Path, "common", "Orchard");
        Directory.CreateDirectory(Path.Combine(folder, "bin"));
        File.WriteAllBytes(Path.Combine(folder, "bin", "game.exe"), [0x4D, 0x5A]);
        File.WriteAllBytes(Path.Combine(folder, "data.pak"), [1, 2, 3]);
        return new SteamInstall(TestEntries.SteamAppId, folder, "content");
    }

    private static CompatTitle Title(
        string[]? arguments,
        string[]? deviceArguments = null,
        string? workingDirectory = "bin",
        string? deviceWorkingDirectory = "bin")
    {
        var executable = new ExecutableSpec
        {
            Path = "bin/game.exe",
            WorkingDirectory = workingDirectory,
            Arguments = arguments,
        };
        var bundled = TestEntries.Steam() with
        {
            Executable = executable,
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { Ceg = CegStatus.No },
        };
        var device = TestEntries.Steam() with
        {
            Executable = deviceArguments is null
                ? null
                : executable with { Arguments = deviceArguments, WorkingDirectory = deviceWorkingDirectory },
            Drm = new DrmClassification { SteamApi = false, SteamStub = false, SteamAppIdFile = false },
        };
        return new CompatTitle(
            TitleEntryResult.Loaded(bundled),
            TitleEntryResult.Loaded(device),
            CompatPrecedence.Merge(TestEntries.SteamId, bundled, device));
    }

    // The title with a program that the device layer names, beside the reviewed one or with no
    // reviewed entry at all.
    private static CompatTitle Chosen(ExecutableSpec program, bool reviewed)
    {
        var bundled = reviewed
            ? TestEntries.Steam() with
            {
                Executable = new ExecutableSpec { Path = "bin/game.exe", WorkingDirectory = "bin", Arguments = ["-a"] },
                Drm = new DrmClassification { Ceg = CegStatus.No },
            }
            : null;
        var device = TestEntries.Steam() with
        {
            Executable = program,
            Drm = TestEntries.Clean,
            Architecture = TitleArchitecture.X64,
        };
        return new CompatTitle(
            bundled is null ? TitleEntryResult.Missing : TitleEntryResult.Loaded(bundled),
            TitleEntryResult.Loaded(device),
            CompatPrecedence.Merge(TestEntries.SteamId, bundled, device));
    }

    private static string[] Snapshot(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => $"{path}|{(File.Exists(path) ? new FileInfo(path).Length : -1)}|{File.GetLastWriteTimeUtc(path):O}")];
}

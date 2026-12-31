// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// Stage M7.2 (docs/design/steam-classification.md sections 2 and 12; C-0007 section 5, C-0008
// section 5): over a whole launch of a synthetic Steam install, no steam_appid.txt, no Steam
// variable, no replaced steam_api library and no written file but the device entry.
public sealed class SteamGuaranteeTests : IDisposable
{
    private const uint AppId = 4_100_000_730;

    private readonly ImportWorkspace _workspace = new();
    private readonly List<SteamInstallBuilder> _builders = [];
    private readonly List<IDisposable> _disposables = [];
    private readonly FakeSteamLibrary _library = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        foreach (var builder in _builders)
        {
            builder.Dispose();
        }

        _workspace.Dispose();
    }

    [Fact]
    public async Task ALaunchOfACleanInstallChangesNothingButTheDeviceEntry()
    {
        var builder = await InstallAsync("clean", cegNo: true, arguments: ["-windowed"]);
        var (controller, _) = Controller(builder);
        var libraryRoot = Path.GetDirectoryName(builder.Folders.Library)!;
        var installBefore = Snapshot(builder.InstallFolder);
        var libraryBefore = Snapshot(libraryRoot);
        var containerBefore = Snapshot(_workspace.Root);
        var steamVariablesBefore = SteamVariables();

        await controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Running, controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        var config = _session.Config!;
        Assert.Equal("game.exe", config.Program);
        Assert.Equal(["-windowed"], config.Arguments);
        Assert.Equal(builder.InstallFolder, config.ProgramFolder);
        Assert.All(config.Environment, pair => Assert.False(DirectLaunchRequest.IsSteamVariable(pair.Key)));
        Assert.Equal(steamVariablesBefore, SteamVariables());

        Assert.Empty(FilesOf.Matching(libraryRoot, "steam_appid.txt"));
        Assert.Equal(installBefore, Snapshot(builder.InstallFolder));
        Assert.Equal(libraryBefore, Snapshot(libraryRoot));

        var written = Snapshot(_workspace.Root).Except(containerBefore).ToArray();
        var entry = Assert.Single(written);
        var relative = entry.Split('|')[0];
        Assert.Equal($"steam-{AppId}.json", Path.GetFileName(relative));
        Assert.Equal("compat", Path.GetFileName(Path.GetDirectoryName(relative)));
        Assert.Empty(containerBefore.Except(Snapshot(_workspace.Root)));
    }

    [Fact]
    public async Task ASteamApiInstallIsRefusedAndItsLibraryIsUntouched()
    {
        var builder = await InstallAsync("steam-api-file", cegNo: true);
        var (controller, _) = Controller(builder);
        var libraryRoot = Path.GetDirectoryName(builder.Folders.Library)!;
        var apiBefore = SteamApiHashes(builder.InstallFolder);
        var installBefore = Snapshot(builder.InstallFolder);
        var appIdFilesBefore = FilesOf.Matching(libraryRoot, "steam_appid.txt");
        var steamVariablesBefore = SteamVariables();
        Assert.NotEmpty(apiBefore);

        await controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Refused, controller.Phase);
        Assert.Contains(
            SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound), controller.Message, StringComparison.Ordinal);
        Assert.Empty(_session.Calls);
        Assert.Equal(apiBefore, SteamApiHashes(builder.InstallFolder));
        Assert.Equal(installBefore, Snapshot(builder.InstallFolder));
        Assert.Equal(
            appIdFilesBefore, FilesOf.Matching(libraryRoot, "steam_appid.txt"));
        Assert.Equal(steamVariablesBefore, SteamVariables());
    }

    // S8.6.4: the same guarantees over a start without Steam, of a title that ships the Steam API.
    [Fact]
    public async Task AStartWithoutSteamPutsNothingInSteamsPlaceAndChangesNoFileOfTheLibrary()
    {
        var builder = await InstallAsync("steam-api-file", cegNo: true);
        await builder.SaveDepotManifestsAsync();
        Assert.True(await _workspace.Compat.ChooseWithoutSteamAsync(TitleId.Steam(AppId), chosen: true, Token));
        var (controller, _) = Controller(builder);
        var libraryRoot = Path.GetDirectoryName(builder.Folders.Library)!;
        var apiBefore = SteamApiHashes(builder.InstallFolder);
        var libraryBefore = Snapshot(libraryRoot);
        var containerBefore = Snapshot(_workspace.Root);
        var steamVariablesBefore = SteamVariables();
        Assert.NotEmpty(apiBefore);

        await controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Running, controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        var config = _session.Config!;
        Assert.Equal("game.exe", config.Program);
        Assert.All(config.Environment, pair => Assert.False(DirectLaunchRequest.IsSteamVariable(pair.Key)));
        Assert.Equal(
            "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b",
            config.Environment.Single(pair => pair.Key == "WINEDLLOVERRIDES").Value);
        Assert.Equal(steamVariablesBefore, SteamVariables());

        Assert.Empty(FilesOf.Matching(libraryRoot, "steam_appid.txt"));
        Assert.Equal(apiBefore, SteamApiHashes(builder.InstallFolder));
        Assert.Equal(libraryBefore, Snapshot(libraryRoot));

        // Only the device entry changes, and it keeps the player's choice.
        var changed = Assert.Single(Snapshot(_workspace.Root).Except(containerBefore));
        Assert.Equal($"steam-{AppId}.json", Path.GetFileName(changed.Split('|')[0]));
        Assert.True((await _workspace.Compat.LoadAsync(TitleId.Steam(AppId), Token)).Effective.WithoutSteam);
        Assert.Single(
            _workspace.Log.Lines, line => line.Message.Contains("without Steam", StringComparison.Ordinal));
        Assert.DoesNotContain(
            _workspace.Log.Lines, line => line.Message.Contains(builder.InstallFolder, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUpdateThatAddsSteamApiMovesATitleWithOnlyCegSetFromDirectToDock()
    {
        var builder = await InstallAsync("clean", cegNo: true);
        var (_, source) = Controller(builder);

        var first = await source.PrepareAsync(AppId, Token);
        Assert.Equal(SteamLaunchVerdict.Direct, first.Decision.Verdict);

        builder.AddFile("steam_api.dll", new SyntheticImage { IsDll = true }.Build());
        await builder.UpdateManifestAsync(1001, 112);
        var second = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.Dock, second.Decision.Verdict);
        Assert.Contains(SteamLaunchReason.SteamApiFound, second.Decision.Reasons);
    }

    [Fact]
    public async Task AReviewedDirectTitleWithASteamApiLibraryStartsAndLeavesTheLibraryAndTheFolderAlone()
    {
        var builder = await InstallAsync("clean", cegNo: true, steamApiFalse: true);
        builder.AddFile("steam_api64.dll", new SyntheticImage { IsDll = true }.Build());
        await builder.UpdateManifestAsync(1001, 112);
        var (controller, _) = Controller(builder);
        var libraryRoot = Path.GetDirectoryName(builder.Folders.Library)!;
        var apiBefore = SteamApiHashes(builder.InstallFolder);
        var installBefore = Snapshot(builder.InstallFolder);
        Assert.NotEmpty(apiBefore);

        await controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Running, controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        Assert.NotNull(_session.Config);
        Assert.Equal(apiBefore, SteamApiHashes(builder.InstallFolder));
        Assert.Equal(installBefore, Snapshot(builder.InstallFolder));
        Assert.Empty(FilesOf.Matching(libraryRoot, "steam_appid.txt"));
    }

    [Fact]
    public async Task AReviewedSteamApiOfFalseKeepsTheTitleDirectAfterThatUpdate()
    {
        var builder = await InstallAsync("clean", cegNo: true, steamApiFalse: true);
        var (_, source) = Controller(builder);
        Assert.Equal(SteamLaunchVerdict.Direct, (await source.PrepareAsync(AppId, Token)).Decision.Verdict);

        builder.AddFile("steam_api.dll", new SyntheticImage { IsDll = true }.Build());
        await builder.UpdateManifestAsync(1001, 112);
        var second = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.Direct, second.Decision.Verdict);
        Assert.Empty(second.Decision.Reasons);
    }

    private static string[] SteamVariables() =>
        [.. Environment.GetEnvironmentVariables().Keys.Cast<string>()
            .Where(name => name.StartsWith("Steam", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)];

    private static string[] SteamApiHashes(string folder) =>
        [.. FilesOf.Matching(folder, "steam_api*.dll")
            .Select(path => $"{path}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))}")];

    private static string[] Snapshot(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => string.Join(
                '|',
                Path.GetRelativePath(folder, path),
                new FileInfo(path).Length,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
                File.GetLastWriteTimeUtc(path).Ticks))];

    private async Task<SteamInstallBuilder> InstallAsync(
        string kind, bool cegNo, string[]? arguments = null, bool steamApiFalse = false)
    {
        var builder = new SteamInstallBuilder(AppId, kind, _workspace.Log);
        _builders.Add(builder);
        await builder.SaveManifestAsync();
        var entry = new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "copper-orchard-steam" },
            Name = "Copper Orchard",
            Executable = new ExecutableSpec { Path = SyntheticFolder.MainProgram, Arguments = arguments },
            Drm = new DrmClassification
            {
                Ceg = cegNo ? CegStatus.No : CegStatus.Unknown,
                SteamApi = steamApiFalse ? false : null,
            },
        };
        _workspace.Review($"steam-{AppId}", System.Text.Encoding.UTF8.GetString(TitleEntryJson.Write(entry, CompatLayer.Bundled)));
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        return builder;
    }

    private (GameSessionController Controller, SteamLaunchSource Source) Controller(SteamInstallBuilder builder)
    {
        var installs = new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _workspace.Log);
        var classifier = new SteamTitleClassifier(_workspace.Compat, installs, _workspace.Log);
        _disposables.Add(classifier);
        var programFiles = new ProgramFilesCheck(builder.Folders, new PhysicalFileSystem(), _workspace.Log);
        var source = new SteamLaunchSource(_library, classifier, _workspace.Compat, installs, programFiles);
        var jit = new JitFlow(
            _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        var controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            jit,
            new FakePrefixInstaller(),
            _session,
            _session,
            new FakeSettingsStore(),
            Path.Combine(_workspace.Root, "shader-caches"),
            new FakeUiDispatcher(),
            TimeProvider.System,
            _workspace.Log,
            source);
        return (controller, source);
    }
}

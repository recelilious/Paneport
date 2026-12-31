// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// Stage M7.2 (docs/design/steam-classification.md sections 6 and 8): the launch source over the real
// classifier, the app manifests and the compatibility database, with only the library manager
// faked.
public sealed class SteamLaunchSourceTests : IDisposable
{
    private const uint AppId = 4_100_000_740;

    private readonly TemporaryFolder _root = new();
    private readonly RecordingLog _log = new();
    private readonly FakeSteamLibrary _library = new();
    private readonly List<IDisposable> _disposables = [];
    private int _scans;

    // Where the comparison looks: the library of the install that the test made.
    private LibraryFolders? _folders;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        _root.Dispose();
    }

    [Fact]
    public async Task ATitleWithoutAnAppManifestIsNotInstalled()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var source = Source(new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log));

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotInstalled, prepared.Decision.Verdict);
        Assert.Equal([SteamLaunchReason.NotInstalled], prepared.Decision.Reasons);
        Assert.Null(prepared.Install);
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task ATitleTheLibraryDoesNotCountAsInstalledIsNotInstalled()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Downloading(0.4), installed: false));
        var source = Source(new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log));

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotInstalled, prepared.Decision.Verdict);
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task ATitleWithAPendingUpdateIsNotScanned()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        var source = Source(new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log));

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.UpdatePending, prepared.Decision.Verdict);
        Assert.Equal([SteamLaunchReason.UpdatePending], prepared.Decision.Reasons);
        Assert.Equal(0, _scans);
        Assert.False(File.Exists(DeviceFileOf()));
    }

    [Fact]
    public async Task AFailedScanGivesNotClassifiedWithFilesUnreadable()
    {
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var source = Source(installs);

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotClassified, prepared.Decision.Verdict);
        Assert.Equal([SteamLaunchReason.FilesUnreadable], prepared.Decision.Reasons);
        Assert.Equal(1, _scans);
    }

    [Fact]
    public async Task ATitleWhoseManifestWentAwayWhileTheScanWaitedIsNotInstalled()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));

        // The first search, the launch source's own, finds the title; the classifier's finds none.
        var searches = 0;
        installs.Before = (appId, _) =>
        {
            if (Interlocked.Increment(ref searches) == 2)
            {
                installs.Remove(appId);
            }

            return Task.CompletedTask;
        };
        var source = Source(installs);

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotInstalled, prepared.Decision.Verdict);
        Assert.Null(prepared.Install);
    }

    [Fact]
    public async Task AnUpdateThatBecameKnownDuringTheScanKeepsTheTitleFromStarting()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));
        var searches = 0;
        installs.Before = (_, _) =>
        {
            if (Interlocked.Increment(ref searches) == 2)
            {
                _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
            }

            return Task.CompletedTask;
        };
        var source = Source(installs);

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.UpdatePending, prepared.Decision.Verdict);
    }

    [Fact]
    public async Task AChosenStartCarriesTheComparisonAndTheHoldThatCameBeforeIt()
    {
        using var builder = await ChosenAsync();
        var heldDuringScan = -1;
        var source = Source(Installs(builder), out var classifier, out _);
        classifier.Classified += (_, _) => heldDuringScan = _library.Held;

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.WithoutSteam, prepared.Decision.Verdict);
        Assert.Null(prepared.Refusal);
        Assert.NotNull(prepared.WithoutSteam);
        Assert.Equal(ProgramFilesVerdict.Same, prepared.WithoutSteam.Files.Verdict);
        Assert.Equal((1, 1, 1), (_library.Holds, _library.Held, heldDuringScan));

        await prepared.WithoutSteam.DownloadsHeld.DisposeAsync();
        Assert.Equal(0, _library.Held);
    }

    [Fact]
    public async Task AChosenStartScansTheFolderAgainThoughThisRunScannedIt()
    {
        using var builder = await ChosenAsync();
        var source = Source(Installs(builder), out var classifier, out _);
        await classifier.EnsureCurrentAsync(AppId, Token);
        builder.AddFile("launcher.exe", Wrapped());
        await builder.SaveDepotManifestsAsync();

        var prepared = await source.PrepareAsync(AppId, Token);

        // Steam's own files, one of them with the wrapper's section, which the new scan saw.
        Assert.Equal(SteamLaunchVerdict.WithoutSteam, prepared.Decision.Verdict);
        Assert.Contains(SteamLaunchReason.SteamStubFound, prepared.Decision.Reasons);
        Assert.Equal(SteamProtection.Found, prepared.WithoutSteam!.Protection);
        Assert.Equal(2, _scans);
        await prepared.WithoutSteam.DownloadsHeld.DisposeAsync();
    }

    // The list is empty after a sign-out too, so no title is owned then.
    [Fact]
    public async Task AGameThatTheListDoesNotHoldIsRefused()
    {
        using var builder = await ChosenAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true) with { IsOwned = false });

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(new SteamStartRefusal(SteamStartRefusalKind.NotInLibrary, string.Empty), prepared.Refusal);
        Assert.Null(prepared.WithoutSteam);
        Assert.Null(prepared.Compared);
        Assert.Equal(0, _library.Held);
    }

    // After a sign-out the list holds nothing, and one can happen while a large game is compared.
    [Fact]
    public async Task AGameThatTheListLostDuringTheComparisonIsRefused()
    {
        using var builder = await ChosenAsync();
        var asked = 0;

        // The launch source asks before the scan, after it and after the comparison.
        _library.UpdateAsked = () =>
        {
            if (++asked == 3)
            {
                _library.UpdateAsked = null;
                _library.Publish(
                    FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true) with { IsOwned = false });
            }
        };

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(new SteamStartRefusal(SteamStartRefusalKind.NotInLibrary, string.Empty), prepared.Refusal);
        Assert.Equal(ProgramFilesVerdict.Same, prepared.Compared?.Verdict);
        Assert.Null(prepared.WithoutSteam);
        Assert.Equal(0, _library.Held);
    }

    // An update can add a wrapper after the review, and the reviewed false describes the build from
    // before it. The start stays the player's choice, and carries what was seen.
    [Fact]
    public async Task AWrapperThatTheScanFindsIsStartedWithoutSteamAndRemembered()
    {
        using var builder = await ProtectedAsync();

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.WithoutSteam, prepared.Decision.Verdict);
        Assert.Null(prepared.Refusal);
        Assert.Equal(ProgramFilesVerdict.Same, prepared.WithoutSteam!.Files.Verdict);
        Assert.Equal(
            (SteamProtection.Found, true, 1),
            (prepared.WithoutSteam.Protection, prepared.WithoutSteam.HasOtherPrograms, _library.Held));
        await prepared.WithoutSteam.DownloadsHeld.DisposeAsync();
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("added")]
    [InlineData("missing")]
    [InlineData("not in the list")]
    [InlineData("an update")]
    [InlineData("a failed scan")]
    public async Task AProtectedGameIsStillRefusedByTheConditionsOfAStartWithoutSteam(string state)
    {
        using var builder = await ProtectedAsync();
        ISteamInstalls installs = Installs(builder);
        switch (state)
        {
            case "changed":
                await File.WriteAllBytesAsync(Path.Combine(builder.InstallFolder, "engine.dll"), Wrapped(), Token);
                break;
            case "added":
                builder.AddFile("other.dll", new SyntheticImage { IsDll = true }.Build());
                break;
            case "missing":
                File.Delete(Path.Combine(builder.InstallFolder, "engine.dll"));
                break;
            case "not in the list":
                _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true) with { IsOwned = false });
                break;
            case "an update":
                _library.Publish(
                    FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
                break;
            default:
                var gone = new ScriptedInstalls();
                gone.Set(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
                installs = gone;
                break;
        }

        var prepared = await Source(installs).PrepareAsync(AppId, Token);

        var expected = state switch
        {
            "an update" => (SteamLaunchVerdict.UpdatePending, null),
            "a failed scan" => (SteamLaunchVerdict.NotClassified, null),
            "not in the list" => (SteamLaunchVerdict.WithoutSteam, SteamStartRefusalKind.NotInLibrary),
            _ => (SteamLaunchVerdict.WithoutSteam, (SteamStartRefusalKind?)SteamStartRefusalKind.FilesNotAsSent),
        };
        Assert.Equal(expected, (prepared.Decision.Verdict, prepared.Refusal?.Kind));
        Assert.Null(prepared.WithoutSteam);
        Assert.Equal(0, _library.Held);
    }

    // A program that the player chose and that shows no sign of anything starts directly: it is not
    // compared and holds nothing back.
    [Fact]
    public async Task AChosenProgramWithoutAProtectionIsPreparedAsDirect()
    {
        using var builder = await ChosenAsync(manifests: false, reviewed: new DrmClassification { Ceg = CegStatus.Yes });
        builder.AddFile("other.exe", new SyntheticImage().Build());
        File.Delete(Path.Combine(builder.InstallFolder, "bin", "Steam_API64.DLL"));
        var folder = builder.Folders.InstalledManifestsOf(AppId);
        var facts = new InstalledSteamFacts(
            InstalledSteamFactsFile.CurrentFormat,
            [new InstalledSteamDepot(1, 111, false)],
            SteamFactsSamples.Facts(SteamFactsSamples.Option("other.exe")),
            ["other.exe"],
            []);
        await InstalledSteamFactsFile.WriteAsync(new PhysicalFileSystem(), folder, facts, Token);
        await File.WriteAllTextAsync(Path.Combine(folder, "1-111.manifest"), string.Empty, Token);
        using var store = new DeviceLayerStore(_root.FileOf("device"));
        var chooser = new CompatDatabase(new BundledSnapshot(_root.FileOf("bundled")), store);
        Assert.True(await chooser.ChooseProgramAsync(TitleId.Steam(AppId), "other.exe", Token));

        var source = Source(
            Installs(builder), new InstalledSteamFactsSource(new PhysicalFileSystem(), builder.Folders));
        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.Direct, prepared.Decision.Verdict);
        Assert.Equal("other.exe", prepared.Title.Effective.Executable!.Path);
        Assert.Equal((null, null, 0), (prepared.WithoutSteam, prepared.Refusal, _library.Held));
    }

    [Theory]
    [InlineData("other.dll", "other.dll")]
    [InlineData("steam_appid.txt", "steam_appid.txt")]
    public async Task AFileThatSteamDidNotSendRefusesTheStartAndIsNamed(string added, string named)
    {
        using var builder = await ChosenAsync();
        builder.AddFile(added, new SyntheticImage { IsDll = true }.Build());

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(new SteamStartRefusal(SteamStartRefusalKind.FilesNotAsSent, named), prepared.Refusal);
        Assert.Equal(ProgramFilesVerdict.Added, prepared.Compared?.Verdict);
        Assert.Null(prepared.WithoutSteam);
        Assert.Equal(0, _library.Held);
        Assert.DoesNotContain(_log.Lines, line => line.Message.Contains(named, StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutTheInstalledManifestsTheStartIsRefused()
    {
        using var builder = await ChosenAsync(manifests: false);

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(new SteamStartRefusal(SteamStartRefusalKind.FilesNotAsSent, string.Empty), prepared.Refusal);
        Assert.Equal(0, _library.Held);
    }

    [Fact]
    public async Task AnUpdateThatBecameKnownDuringTheComparisonKeepsTheTitleFromStarting()
    {
        using var builder = await ChosenAsync();
        var asked = 0;

        // The launch source asks before the scan, after it and after the comparison.
        _library.UpdateAsked = () =>
        {
            if (++asked == 3)
            {
                _library.UpdateAsked = null;
                _library.Publish(
                    FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
            }
        };

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.UpdatePending, prepared.Decision.Verdict);
        Assert.Equal(ProgramFilesVerdict.Same, prepared.Compared?.Verdict);
        Assert.Null(prepared.WithoutSteam);
        Assert.Equal(0, _library.Held);
    }

    [Fact]
    public async Task APreparationThatFailsGivesTheDownloadsBack()
    {
        using var builder = await ChosenAsync();
        var installs = new ScriptedInstalls { Before = (_, _) => throw new InvalidOperationException("Broken.") };
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Source(installs).PrepareAsync(AppId, Token));

        Assert.Equal((1, 0), (_library.Holds, _library.Held));
    }

    // A title that starts directly, chosen or not, gets neither of the two checks.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AGameThatStartsDirectlyIsNotComparedAndKeepsNoHold(bool chosen)
    {
        using var builder = await ChosenAsync(kind: "clean", manifests: false, chosen: chosen);
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true) with { IsOwned = false });

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.Direct, prepared.Decision.Verdict);
        Assert.Null(prepared.WithoutSteam);
        Assert.Null(prepared.Refusal);
        Assert.Equal(0, _library.Held);
    }

    [Fact]
    public async Task WithoutTheChoiceNothingIsHeldAndTheDecisionOffersIt()
    {
        using var builder = await ChosenAsync(chosen: false);

        var prepared = await Source(Installs(builder)).PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.Dock, prepared.Decision.Verdict);
        Assert.True(prepared.Decision.OffersWithoutSteam);
        Assert.Equal((0, null, null), (_library.Holds, prepared.WithoutSteam, prepared.Refusal));
    }

    // A synthetic install with a reviewed entry that rules CEG out and names its program, owned,
    // with the manifests of its files and the player's choice unless a test leaves them out.
    private async Task<SteamInstallBuilder> ChosenAsync(
        string kind = "steam-api-file", bool manifests = true, bool chosen = true, DrmClassification? reviewed = null)
    {
        var builder = new SteamInstallBuilder(AppId, kind, _log);
        await builder.SaveManifestAsync();
        if (manifests)
        {
            await builder.SaveDepotManifestsAsync();
        }

        var entry = TestEntries.Steam() with
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "copper-orchard-steam" },
            Executable = new ExecutableSpec { Path = SyntheticFolder.MainProgram },
            Drm = reviewed ?? new DrmClassification { Ceg = CegStatus.No },
        };
        Directory.CreateDirectory(_root.FileOf("bundled"));
        await File.WriteAllBytesAsync(
            Path.Combine(_root.FileOf("bundled"), $"steam-{AppId}.json"),
            TitleEntryJson.Write(entry, CompatLayer.Bundled),
            Token);
        if (chosen)
        {
            using var device = new DeviceLayerStore(_root.FileOf("device"));
            var compat = new CompatDatabase(new BundledSnapshot(_root.FileOf("bundled")), device);
            Assert.True(await compat.ChooseWithoutSteamAsync(TitleId.Steam(AppId), chosen: true, Token));
        }

        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        _folders = builder.Folders;
        return builder;
    }

    // A chosen start of a game one of whose programs has the wrapper's section, as Steam sent it.
    private async Task<SteamInstallBuilder> ProtectedAsync()
    {
        var builder = await ChosenAsync(
            reviewed: new DrmClassification { Ceg = CegStatus.No, SteamApi = true, SteamStub = false });
        builder.AddFile("launcher.exe", Wrapped());
        await builder.SaveDepotManifestsAsync();
        return builder;
    }

    private static byte[] Wrapped()
    {
        var program = new SyntheticImage();
        program.ExtraSections.Add(FolderClassifier.WrapperSectionName);
        return program.Build();
    }

    private AppManifestInstalls Installs(SteamInstallBuilder builder) =>
        new(builder.Folders, new PhysicalFileSystem(), _log);

    private string DeviceFileOf() => Path.Combine(_root.FileOf("device"), $"steam-{AppId}.json");

    private SteamLaunchSource Source(ISteamInstalls installs) => Source(installs, out _, out _);

    private SteamLaunchSource Source(ISteamInstalls installs, InstalledSteamFactsSource facts) =>
        Source(installs, out _, out _, facts);

    private SteamLaunchSource Source(
        ISteamInstalls installs,
        out SteamTitleClassifier classifier,
        out CompatDatabase compat,
        InstalledSteamFactsSource? facts = null)
    {
        var device = new DeviceLayerStore(_root.FileOf("device"));
        _disposables.Add(device);
        compat = new CompatDatabase(new BundledSnapshot(_root.FileOf("bundled")), device, steamFacts: facts);
        classifier = new SteamTitleClassifier(compat, installs, _log);
        classifier.Classified += (_, _) => Interlocked.Increment(ref _scans);
        _disposables.Add(classifier);

        var folders = _folders ?? new LibraryFolders(_root.FileOf("library"), _root.FileOf("downloads"));
        var files = new ProgramFilesCheck(folders, new PhysicalFileSystem(), _log);
        return new SteamLaunchSource(_library, classifier, compat, installs, files);
    }
}

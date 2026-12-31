// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Security.Cryptography;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// Stage M7.2 (docs/design/steam-classification.md sections 5 to 7 and 12): the classifier's device
// file, when the scan runs, and that it never changes an install folder.
public sealed class SteamTitleClassifierTests : IDisposable
{
    private const uint AppId = 4_100_000_730;
    private const uint OtherAppId = AppId + 1;
    // A scan searches for its title twice: to find the folder, and again before it stores its result.
    private const int SearchesPerScan = 2;
    private const string BundledSlug = "copper-orchard-steam";

    private readonly TemporaryFolder _root = new();
    private readonly RecordingLog _log = new();
    private readonly List<SteamInstallBuilder> _builders = [];
    private readonly List<IDisposable> _disposables = [];
    private int _scans;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string BundledFolder => _root.FileOf("bundled");

    private string DeviceFolder => _root.FileOf("device");

    private static TitleId Id => TitleId.Steam(AppId);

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

        _root.Dispose();
    }

    [Fact]
    public async Task CleanInstallWithABundledEntryWritesTheDeviceFile()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.False(scan!.Failed);
        Assert.Same(scan, classifier.LatestOf(AppId));
        Assert.True(File.Exists(DeviceFileOf()));
        var entry = await DeviceEntryAsync();
        Assert.Equal(BundledSlug, entry!.Id.Slug);
        Assert.Equal(AppId, entry.Id.SteamAppId);
        Assert.False(entry.Drm!.SteamApi);
        Assert.False(entry.Drm.SteamStub);
        Assert.False(entry.Drm.SteamAppIdFile);
        Assert.Equal(CegStatus.Unknown, entry.Drm.Ceg);
        Assert.Equal(TitleArchitecture.X64, entry.Architecture);
        Assert.Null(entry.Executable);
        Assert.Null(entry.Launch);
    }

    [Fact]
    public async Task WithoutABundledEntryTheSlugIsTheDefaultAndSteamStubIsNotRuledOut()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);

        var scan = await classifier.ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.Equal($"steam-{AppId}", entry!.Id.Slug);
        Assert.True(entry.Drm!.SteamStub);
        Assert.Contains(scan!.Result!.Findings, finding => finding.Reason == ClassificationReason.NoMainProgram);
    }

    [Fact]
    public async Task ASteamApiFileAndAnAppIdFileAreBothStoredAndSurviveAReload()
    {
        var builder = Install("app-id");
        builder.AddFile("steam_api64.dll", new SyntheticImage { IsDll = true }.Build());
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        await Classifier(builder).ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.True(entry!.Drm!.SteamApi);
        Assert.True(entry.Drm.SteamAppIdFile);

        var reloaded = await new CompatDatabase(new BundledSnapshot(BundledFolder), DeviceStore()).LoadAsync(Id, Token);
        Assert.True(reloaded.Device.Entry!.Drm!.SteamApi);
        Assert.True(reloaded.Device.Entry.Drm.SteamAppIdFile);
        Assert.True(reloaded.Effective.Drm!.SteamApi);
        Assert.True(reloaded.Effective.Drm.SteamAppIdFile);
    }

    [Fact]
    public async Task TheCostOfAScanIsLoggedWithCountsAndNoPath()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();

        var scan = await Classifier(builder).ClassifyAsync(AppId, Token);

        // The session record takes the same numbers from the scan.
        var cost = scan!.Cost!;
        Assert.True(cost is { Files: > 0, BytesRead: > 0 });
        Assert.Single(_log.Lines, line => line.Message.StartsWith(
            $"Classified a Steam title in {cost.Milliseconds} ms, {cost.Files} files, {cost.BytesRead} bytes read: ", StringComparison.Ordinal));
        Assert.All(_log.Lines, each =>
        {
            Assert.DoesNotContain(builder.InstallFolder, each.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(_root.Path, each.Message, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task OtherFieldsOfAnExistingDeviceEntryAreKeptWhileDrmIsReplaced()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "kept-slug" },
            MemoryEstimateMiB = 2048,
            Graphics = new GraphicsSettings { RenderScale = 0.75 },
            Drm = new DrmClassification { SteamApi = true, SteamStub = true, SteamAppIdFile = true, Ceg = CegStatus.Unknown },
        });

        await classifier.ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.Equal(2048, entry!.MemoryEstimateMiB);
        Assert.Equal(0.75, entry.Graphics!.RenderScale);
        Assert.Equal("kept-slug", entry.Id.Slug);
        Assert.False(entry.Drm!.SteamApi);
        Assert.False(entry.Drm.SteamStub);
        Assert.False(entry.Drm.SteamAppIdFile);
    }

    // Stage S8.6.4: each scan writes the entry anew, after an update and after a failure too.
    [Fact]
    public async Task AScanAfterAnUpdateAndOneThatFailsKeepTheChoiceToStartWithoutSteam()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        var id = new TitleEntryId { SteamAppId = AppId, Slug = "kept-slug" };
        await StoreAsync(new TitleEntry { Id = id, WithoutSteam = true });

        await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.True((await DeviceEntryAsync())!.WithoutSteam);

        builder.AddFile("steam_api.dll", new SyntheticImage { IsDll = true }.Build());
        await builder.UpdateManifestAsync(1001, 112);
        await classifier.EnsureCurrentAsync(AppId, Token);

        var updated = (await DeviceEntryAsync())!;
        Assert.Equal((true, true), (updated.Drm!.SteamApi, updated.WithoutSteam));

        var gone = new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        await Classifier(gone).ClassifyAsync(AppId, Token);

        var failed = (await DeviceEntryAsync())!;
        Assert.Equal((null, true), (failed.Drm, failed.WithoutSteam));
    }

    [Fact]
    public async Task ARejectedDeviceFileStaysAsItIsAndTheScanSaysSo()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        Directory.CreateDirectory(DeviceFolder);
        await File.WriteAllTextAsync(DeviceFileOf(), "{ this is not json", Token);
        var before = await File.ReadAllBytesAsync(DeviceFileOf(), Token);
        var classifier = Classifier(builder);

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.Equal(before, await File.ReadAllBytesAsync(DeviceFileOf(), Token));
        Assert.Equal(TitleEntryStatus.Rejected, (await DeviceStore().LoadAsync(Id, Token)).Status);
        Assert.True(scan!.DeviceEntryRejected);
        Assert.NotNull(scan.Result);
        Assert.False(scan.Failed);
        Assert.Same(scan, classifier.LatestOf(AppId));

        var title = await new CompatDatabase(new BundledSnapshot(BundledFolder), DeviceStore()).LoadAsync(Id, Token);
        var decision = SteamLaunchDecision.Decide(installed: true, updatePending: false, title, scan);
        Assert.Equal(SteamLaunchVerdict.NotClassified, decision.Verdict);
        Assert.Equal([SteamLaunchReason.DeviceEntryRejected], decision.Reasons);
    }

    [Fact]
    public async Task AThrowingHandlerOfClassifiedIsLoggedAndTheScanStillReturns()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        classifier.Classified += (_, _) => throw new InvalidOperationException("A handler failed.");

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.False(scan!.Failed);
        Assert.Contains(
            _log.Lines,
            line => line.Message.StartsWith("A handler of a classification failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnreadableFolderFailsTheScanAndRemovesDrmFromTheDeviceEntry()
    {
        var missing = _root.FileOf("not-there");
        var classifier = Classifier(new FixedInstalls(new SteamInstall(AppId, missing, "build 1")));
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "kept-slug" },
            MemoryEstimateMiB = 2048,
            Drm = TestEntries.Clean,
        });

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.True(scan!.Failed);
        Assert.Same(scan, classifier.LatestOf(AppId));
        var entry = await DeviceEntryAsync();
        Assert.Null(entry!.Drm);
        Assert.Equal(2048, entry.MemoryEstimateMiB);
    }

    [Fact]
    public async Task AnUnreadableFolderCreatesNoDeviceFileWhenThereWasNone()
    {
        var classifier = Classifier(new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1")));

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.True(scan!.Failed);
        Assert.Null(scan.Cost);
        Assert.False(File.Exists(DeviceFileOf()));
    }

    [Fact]
    public async Task EnsureCurrentScansOnceForTheSameContent()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);

        var first = await classifier.EnsureCurrentAsync(AppId, Token);
        var second = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.Same(first, second);
        Assert.Equal(1, _scans);
    }

    [Fact]
    public async Task EnsureCurrentScansAgainWhenTheContentChangesAndSeesANewSteamApi()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);
        var first = await classifier.EnsureCurrentAsync(AppId, Token);
        Assert.False((await DeviceEntryAsync())!.Drm!.SteamApi);

        builder.AddFile("steam_api.dll", new SyntheticImage { IsDll = true }.Build());
        await builder.UpdateManifestAsync(1001, 112);
        var second = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.NotSame(first, second);
        Assert.Equal(2, _scans);
        Assert.True((await DeviceEntryAsync())!.Drm!.SteamApi);
    }

    [Fact]
    public async Task EnsureCurrentScansAgainAfterAFailedScan()
    {
        var installs = new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        var classifier = Classifier(installs);
        await classifier.EnsureCurrentAsync(AppId, Token);

        var again = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.True(again!.Failed);
        Assert.Equal(2, _scans);
    }

    [Fact]
    public async Task ATitleThatIsNotInstalledGivesNullAndWritesNothing()
    {
        var builder = Install("clean");
        var classifier = Classifier(builder);

        Assert.Null(await classifier.EnsureCurrentAsync(AppId, Token));
        Assert.Null(await classifier.ClassifyAsync(AppId, Token));

        Assert.False(File.Exists(DeviceFileOf()));
        Assert.Null(classifier.LatestOf(AppId));
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task ATitleThatBecomesInstalledIsScannedInTheBackground()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Downloading(0.5), installed: false));
        classifier.Follow(library);
        await classifier.WhenIdleAsync();
        Assert.Equal(0, _scans);

        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        await classifier.WhenIdleAsync();

        Assert.Equal(1, _scans);
        Assert.NotNull(classifier.LatestOf(AppId));
        Assert.True(File.Exists(DeviceFileOf()));
    }

    [Fact]
    public async Task ATitleWithAPendingUpdateIsScannedOnlyOnceTheUpdateIsDone()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        classifier.Follow(library);
        await classifier.WhenIdleAsync();
        Assert.Equal(0, _scans);

        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        await classifier.WhenIdleAsync();
        Assert.Equal(0, _scans);

        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        await classifier.WhenIdleAsync();
        Assert.Equal(1, _scans);
    }

    [Fact]
    public async Task AtFollowTimeOnlyAnInstalledTitleWithoutAComputedResultIsScanned()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Architecture = TitleArchitecture.X64,
            Drm = TestEntries.Clean,
        });
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        classifier.Follow(library);
        await classifier.WhenIdleAsync();

        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task AtFollowTimeAnInstalledTitleWithoutAComputedResultIsScanned()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            MemoryEstimateMiB = 512,
        });
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        classifier.Follow(library);
        await classifier.WhenIdleAsync();

        Assert.Equal(1, _scans);
        Assert.Equal(512, (await DeviceEntryAsync())!.MemoryEstimateMiB);
    }

    // The review of the title, and whether the stored markers of an earlier scan are looked at again at
    // the start. Only a review that would let the title start directly makes that worth a scan.
    [Theory]
    [InlineData("reviewed-direct", 1)]
    [InlineData("reviewed-ceg-unknown", 0)]
    [InlineData("reviewed-steam-api", 0)]
    [InlineData("no-program", 0)]
    [InlineData("no-entry", 0)]
    public async Task AtFollowTimeStoredMarkersAreCheckedAgainOnlyWhereTheyAloneCloseTheDirectPath(string review, int scans)
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        if (review != "no-entry")
        {
            var entry = new TitleEntry
            {
                Id = new TitleEntryId { SteamAppId = AppId, Slug = "copper-orchard-steam" },
                Name = "Copper Orchard",
                Executable = review == "no-program" ? null : new ExecutableSpec { Path = SyntheticFolder.MainProgram },
                Drm = new DrmClassification
                {
                    Ceg = review == "reviewed-ceg-unknown" ? CegStatus.Unknown : CegStatus.No,
                    SteamApi = review == "reviewed-steam-api" ? true : null,
                },
            };
            Directory.CreateDirectory(BundledFolder);
            await File.WriteAllBytesAsync(Path.Combine(BundledFolder, $"steam-{AppId}.json"), TitleEntryJson.Write(entry, CompatLayer.Bundled), Token);
        }

        var classifier = Classifier(builder);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { SteamApi = false, SteamStub = true, Ceg = CegStatus.Unknown },
        });
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        classifier.Follow(library);
        await classifier.WhenIdleAsync();

        Assert.Equal(scans, _scans);
        Assert.Equal(scans == 0, (await DeviceEntryAsync())!.Drm!.SteamStub);
    }

    [Fact]
    public async Task WithoutAnEntryTheProgramOfTheFactsIsTheMainProgram()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        await WriteFactsAsync(builder, SyntheticFolder.MainProgram);

        await Classifier(builder).ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.False(entry!.Drm!.SteamStub);
        Assert.Equal(TitleArchitecture.X64, entry.Architecture);
        Assert.Null(entry.Executable);
        Assert.Equal(CegStatus.Unknown, entry.Drm.Ceg);
    }

    // The main program may be a launcher, so the wrapper's section counts in every program file.
    [Fact]
    public async Task AWrapperSectionInAnotherProgramFileCountsForASteamTitle()
    {
        var builder = Install("clean");
        var wrapped = new SyntheticImage();
        wrapped.ExtraSections.Add(".bind");
        builder.AddFile("tools/helper.exe", wrapped.Build());
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);

        var scan = await Classifier(builder).ClassifyAsync(AppId, Token);

        Assert.True((await DeviceEntryAsync())!.Drm!.SteamStub);
        var finding = Assert.Single(scan!.Result!.Findings, one => one.Marker == ClassificationMarker.SteamStub);
        Assert.True(finding.Certain);
        Assert.Equal("tools/helper.exe", finding.Path);

        // An added program is judged by its main program alone, as before.
        var local = FolderClassifier.Classify(builder.InstallFolder, SyntheticFolder.MainProgram, Token);
        Assert.False(local.Drm.SteamStub);
    }

    [Fact]
    public async Task AResultStoredWithoutAProgramIsScannedAgainOnceOneIsKnown()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        await WriteFactsAsync(builder, SyntheticFolder.MainProgram);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Drm = new DrmClassification { SteamApi = false, SteamStub = true, Ceg = CegStatus.Unknown },
        });
        var classifier = Classifier(builder);
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        classifier.Follow(library);
        await classifier.WhenIdleAsync();

        Assert.Equal(1, _scans);
        Assert.False((await DeviceEntryAsync())!.Drm!.SteamStub);
    }

    // So that the check above tells such a result: no architecture of an earlier program stays.
    [Fact]
    public async Task AScanWithoutAProgramLeavesNoArchitecture()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Architecture = TitleArchitecture.X64,
            Drm = TestEntries.Clean,
        });

        await Classifier(builder).ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.Null(entry!.Architecture);
        Assert.True(entry.Drm!.SteamStub);
    }

    // As with another version of the app, whose entry names another program.
    [Fact]
    public async Task EnsuringScansAgainWhenTheProgramChangedUnderTheSameContent()
    {
        var builder = Install("clean");
        var wrapped = new SyntheticImage();
        wrapped.ExtraSections.Add(".bind");
        wrapped.EntrySection = 2;
        builder.AddFile("other.exe", new SyntheticImage().Build());
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);
        await classifier.EnsureCurrentAsync(AppId, Token);
        await classifier.EnsureCurrentAsync(AppId, Token);
        Assert.Equal(1, _scans);

        WriteBundled(cegNo: true, program: "other.exe");
        var scan = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.Equal(2, _scans);
        Assert.Equal("other.exe", scan!.Program);
    }

    // Stage S8.6.6: the title's own program is judged beside the chosen one, so it counts too when a
    // newer entry or newer facts name another.
    [Fact]
    public async Task EnsuringScansAgainWhenTheTitlesOwnProgramChangedUnderTheSameContent()
    {
        var builder = Install("clean");
        builder.AddFile("chosen.exe", new SyntheticImage().Build());
        builder.AddFile("doubtful.exe", new SyntheticImage { WritableCode = true }.Build());
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = BundledSlug },
            Executable = new ExecutableSpec { Path = "chosen.exe" },
        });
        var classifier = Classifier(builder);
        await classifier.EnsureCurrentAsync(AppId, Token);
        await classifier.EnsureCurrentAsync(AppId, Token);
        Assert.Equal((1, false), (_scans, (await DeviceEntryAsync())!.Drm!.SteamStub));

        WriteBundled(cegNo: true, program: "doubtful.exe");
        var scan = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.Equal((2, "chosen.exe"), (_scans, scan!.Program));
        Assert.True((await DeviceEntryAsync())!.Drm!.SteamStub);
    }

    // Stage S8.6.6: what the player may choose from, those nearest the top of the folder first.
    [Fact]
    public async Task TheScanListsTheProgramsNearestTheTopFirst()
    {
        var builder = Install("clean");
        var program = new SyntheticImage().Build();
        foreach (var name in (string[])["tools/deep/c.exe", "tools/b.EXE", "Zed.exe", "tools/A.exe", "plugins.dll"])
        {
            builder.AddFile(name, program);
        }

        await builder.SaveManifestAsync();

        var scan = await Classifier(builder).ClassifyAsync(AppId, Token);

        Assert.Equal(["game.exe", "Zed.exe", "tools/A.exe", "tools/b.EXE", "tools/deep/c.exe"], scan!.Programs);
    }

    // A file that the walk cannot open is not taken for a program, whatever its name says.
    [Fact]
    public async Task AFileOfAProgramsNameThatCannotBeOpenedIsNotListed()
    {
        var builder = Install("clean");
        builder.AddFile("locked.exe", new SyntheticImage().Build());
        await builder.SaveManifestAsync();
        var locked = Path.Combine(builder.InstallFolder, "locked.exe");
        FileStream? held = null;
        if (OperatingSystem.IsWindows())
        {
            held = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        else
        {
            File.SetUnixFileMode(locked, UnixFileMode.None);
        }

        try
        {
            // A user that is root reads the file whatever its mode, and then it is a program.
            var blocked = OperatingSystem.IsWindows()
                || !string.Equals(Environment.UserName, "root", StringComparison.Ordinal);

            var scan = await Classifier(builder).ClassifyAsync(AppId, Token);

            Assert.Equal(blocked ? ["game.exe"] : ["game.exe", "locked.exe"], scan!.Programs);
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
    public async Task TheScanReadsTheChosenProgramAsTheMainOne()
    {
        var builder = Install("clean");
        var wrapped = new SyntheticImage { Machine = 0x14C, EntrySection = 2 };
        wrapped.ExtraSections.Add(".bind");
        builder.AddFile("other.exe", wrapped.Build());
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = BundledSlug },
            Executable = new ExecutableSpec { Path = "other.exe" },
        });

        var scan = await Classifier(builder).ClassifyAsync(AppId, Token);

        Assert.Equal("other.exe", scan!.Program);
        var entry = await DeviceEntryAsync();
        Assert.Equal((TitleArchitecture.X86, true), (entry!.Architecture, entry.Drm!.SteamStub));
        Assert.Equal("other.exe", entry.Executable!.Path);
        Assert.Contains(scan.Result!.Findings, finding => finding.Reason == ClassificationReason.EntryInLastSection);
    }

    // A chosen program that an update or the player took away counts as none (C-0008 section 5).
    [Fact]
    public async Task AChosenProgramThatIsGoneLeavesTheEntrySoThatTheTitlesOwnCounts()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = BundledSlug },
            Executable = new ExecutableSpec { Path = "gone.exe" },
            WithoutSteam = true,
            MemoryEstimateMiB = 2048,
        });

        var scan = await Classifier(builder).ClassifyAsync(AppId, Token);

        Assert.Equal(SyntheticFolder.MainProgram, scan!.Program);
        var entry = await DeviceEntryAsync();
        Assert.Null(entry!.Executable);
        Assert.Equal((true, 2048), (entry.WithoutSteam, entry.MemoryEstimateMiB));
        Assert.Equal((false, TitleArchitecture.X64), (entry.Drm!.SteamStub, entry.Architecture));
    }

    [Fact]
    public async Task AFolderThatIsGoneAsAWholeKeepsTheChoice()
    {
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "kept-slug" },
            Executable = new ExecutableSpec { Path = "chosen.exe" },
        });
        var gone = new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));

        var scan = await Classifier(gone).ClassifyAsync(AppId, Token);

        Assert.True(scan!.Failed);
        Assert.Equal("chosen.exe", (await DeviceEntryAsync())!.Executable!.Path);
    }

    [Fact]
    public async Task AChoiceThatCannotBeTakenBackIsLoggedByTheTypeOnly()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = BundledSlug },
            Executable = new ExecutableSpec { Path = "gone.exe" },
        });

        // The save writes beside the file first, which a folder of that name stops.
        Directory.CreateDirectory(DeviceFileOf() + ".tmp");

        await Classifier(builder).ClassifyAsync(AppId, Token);

        Assert.Contains(
            _log.Lines,
            line => line.Message == "Taking back a chosen program that is gone failed (UnauthorizedAccessException).");
        Assert.Equal("gone.exe", (await DeviceEntryAsync())!.Executable!.Path);
    }

    [Fact]
    public async Task EnsuringScansAgainOnceTheChosenProgramHasGone()
    {
        var builder = Install("clean");
        builder.AddFile("other.exe", new SyntheticImage().Build());
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = BundledSlug },
            Executable = new ExecutableSpec { Path = "other.exe" },
        });
        var classifier = Classifier(builder);
        await classifier.EnsureCurrentAsync(AppId, Token);
        await classifier.EnsureCurrentAsync(AppId, Token);
        Assert.Equal(1, _scans);

        File.Delete(Path.Combine(builder.InstallFolder, "other.exe"));
        var scan = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.Equal(2, _scans);
        Assert.Equal(SyntheticFolder.MainProgram, scan!.Program);
        Assert.Null((await DeviceEntryAsync())!.Executable);
    }

    [Fact]
    public async Task ClassifyingAndEnsuringChangeNothingInTheInstallFolder()
    {
        var builder = Install("steam-api-file");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);
        var before = Snapshot(builder.InstallFolder);

        await classifier.ClassifyAsync(AppId, Token);
        await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.Equal(before, Snapshot(builder.InstallFolder));
        Assert.False(File.Exists(Path.Combine(builder.InstallFolder, "steam_appid.txt")));
        Assert.Empty(FilesOf.Matching(builder.InstallFolder, "steam_appid.txt"));
    }

    [Fact]
    public async Task ACancelledTokenStoresNothing()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => classifier.ClassifyAsync(AppId, cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => classifier.EnsureCurrentAsync(AppId, cancelled.Token));

        Assert.Null(classifier.LatestOf(AppId));
        Assert.False(File.Exists(DeviceFileOf()));
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task TheLogNeverHoldsTheInstallFolderPath()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        await classifier.ClassifyAsync(AppId, Token);
        var failing = Classifier(new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1")));
        await failing.ClassifyAsync(AppId, Token);

        Assert.NotEmpty(_log.Lines);
        Assert.All(_log.Lines, line =>
        {
            Assert.DoesNotContain(builder.InstallFolder, line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(_root.Path, line.Message, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancellationInsideAScanStoresNothingAndPlansNoRetry(bool ensure)
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        using var cancel = new CancellationTokenSource();
        var installs = new ScriptedInstalls
        {
            Before = (_, _) =>
            {
                cancel.Cancel();
                return Task.CompletedTask;
            },
        };
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));
        var clock = new ManualClock();
        var classifier = Classifier(installs, clock);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ensure ? classifier.EnsureCurrentAsync(AppId, cancel.Token) : classifier.ClassifyAsync(AppId, cancel.Token));

        Assert.Equal(1, installs.FindsOf(AppId));
        Assert.Null(classifier.LatestOf(AppId));
        Assert.False(File.Exists(DeviceFileOf()));
        Assert.Equal(0, _scans);
        Assert.Equal(0, clock.TimerCount);
    }

    [Fact]
    public async Task TwoReadyChangesOfATitleWhileAnotherScanRunsEndInOneScan()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var held = await HoldOtherTitleAsync(builder);

        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.Downloading(0.5), installed: false));
        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        held.Release.SetResult();
        await held.Classifier.WhenIdleAsync();

        Assert.Equal(SearchesPerScan, held.Installs.FindsOf(AppId));
        Assert.Equal(SearchesPerScan, held.Installs.FindsOf(OtherAppId));
    }

    [Fact]
    public async Task AClassifiedTitleThatWaitsBehindASlowScanIsSkippedWhenNothingChanged()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Architecture = TitleArchitecture.X64,
            Drm = TestEntries.Clean,
        });
        var held = await HoldOtherTitleAsync(builder, FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        held.Release.SetResult();
        await held.Classifier.WhenIdleAsync();

        Assert.Equal(0, held.Installs.FindsOf(AppId));
        Assert.Equal(SearchesPerScan, held.Installs.FindsOf(OtherAppId));
    }

    [Fact]
    public async Task AnUpdateCycleUpgradesAWaitingUnforcedRequestToARealScan()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Architecture = TitleArchitecture.X64,
            Drm = TestEntries.Clean,
        });
        var held = await HoldOtherTitleAsync(builder, FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        held.Release.SetResult();
        await held.Classifier.WhenIdleAsync();

        Assert.Equal(SearchesPerScan, held.Installs.FindsOf(AppId));
        Assert.NotNull(held.Classifier.LatestOf(AppId));
    }

    [Fact]
    public async Task AQueuedRunForATitleWhoseUpdateBecamePendingIsSkipped()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var held = await HoldOtherTitleAsync(builder, FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        held.Release.SetResult();
        await held.Classifier.WhenIdleAsync();

        Assert.Equal(0, held.Installs.FindsOf(AppId));
        Assert.Null(held.Classifier.LatestOf(AppId));
        Assert.Equal(SearchesPerScan, held.Installs.FindsOf(OtherAppId));
    }

    [Fact]
    public async Task AQueuedRunForATitleThatIsNotInstalledAnyMoreIsSkipped()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var held = await HoldOtherTitleAsync(builder, FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.Downloading(0.1), installed: false));
        held.Release.SetResult();
        await held.Classifier.WhenIdleAsync();

        Assert.Equal(0, held.Installs.FindsOf(AppId));
    }

    [Fact]
    public async Task AFailedScanIsTriedAgainAfterTheDelayUpToTheLimit()
    {
        var clock = new ManualClock();
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        var classifier = Classifier(installs, clock);

        await classifier.ClassifyAsync(AppId, Token);

        Assert.Equal(SearchesPerScan, installs.FindsOf(AppId));
        Assert.Equal(1, clock.TimerCount);
        clock.Advance(SteamTitleClassifier.RetryDelay - TimeSpan.FromSeconds(1));
        await classifier.WhenIdleAsync();
        Assert.Equal(SearchesPerScan, installs.FindsOf(AppId));

        for (var retry = 1; retry <= SteamTitleClassifier.MaxRetries; retry++)
        {
            clock.Advance(retry == 1 ? TimeSpan.FromSeconds(1) : SteamTitleClassifier.RetryDelay);
            await classifier.WhenIdleAsync();
            Assert.Equal(SearchesPerScan * (1 + retry), installs.FindsOf(AppId));
            Assert.Equal(retry < SteamTitleClassifier.MaxRetries ? 1 : 0, clock.TimerCount);
        }

        clock.Advance(TimeSpan.FromHours(1));
        await classifier.WhenIdleAsync();
        Assert.Equal(SearchesPerScan * (1 + SteamTitleClassifier.MaxRetries), installs.FindsOf(AppId));
        Assert.True(classifier.LatestOf(AppId)!.Failed);
    }

    [Fact]
    public async Task ARetrySucceedsOnceTheFolderExistsAndTheCountOfFailuresStartsAgain()
    {
        var clock = new ManualClock();
        var installs = new ScriptedInstalls();
        var late = _root.FileOf("late");
        installs.Set(new SteamInstall(AppId, late, "build 1"));
        var classifier = Classifier(installs, clock);
        await classifier.ClassifyAsync(AppId, Token);
        for (var failure = 2; failure <= SteamTitleClassifier.MaxRetries; failure++)
        {
            clock.Advance(SteamTitleClassifier.RetryDelay);
            await classifier.WhenIdleAsync();
        }

        Assert.Equal(SearchesPerScan * SteamTitleClassifier.MaxRetries, installs.FindsOf(AppId));
        Assert.Equal(1, clock.TimerCount);
        SyntheticFolder.Write(late, "clean");

        clock.Advance(SteamTitleClassifier.RetryDelay);
        await classifier.WhenIdleAsync();

        Assert.Equal(SearchesPerScan * (SteamTitleClassifier.MaxRetries + 1), installs.FindsOf(AppId));
        Assert.False(classifier.LatestOf(AppId)!.Failed);
        Assert.Equal(0, clock.TimerCount);

        // Another failure counts as the first again, so all the retries are there once more.
        Directory.Delete(late, recursive: true);
        await classifier.ClassifyAsync(AppId, Token);
        Assert.Equal(1, clock.TimerCount);
        var finds = installs.FindsOf(AppId);
        for (var retry = 1; retry <= SteamTitleClassifier.MaxRetries; retry++)
        {
            clock.Advance(SteamTitleClassifier.RetryDelay);
            await classifier.WhenIdleAsync();
            Assert.Equal(finds + (SearchesPerScan * retry), installs.FindsOf(AppId));
        }

        Assert.Equal(0, clock.TimerCount);
    }

    [Fact]
    public async Task DisposingTheClassifierCancelsAPlannedRetry()
    {
        var clock = new ManualClock();
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        var classifier = Classifier(installs, clock);
        await classifier.ClassifyAsync(AppId, Token);
        Assert.Equal(1, clock.TimerCount);

        classifier.Dispose();

        Assert.Equal(0, clock.TimerCount);
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(SearchesPerScan, installs.FindsOf(AppId));
    }

    [Fact]
    public async Task DisposingWhileAScanRunsEndsItCleanlyAndPlansNoRetry()
    {
        var clock = new ManualClock();
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        installs.Before = async (_, _) =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        var classifier = Classifier(installs, clock);
        var running = classifier.ClassifyAsync(AppId, Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        classifier.Dispose();
        release.SetResult();

        // The scan holds the gate while the classifier is disposed: it ends, or is cancelled, and its
        // release of the gate never meets a disposed semaphore.
        var outcome = await Record.ExceptionAsync(() => running);
        Assert.True(outcome is null or OperationCanceledException, outcome?.ToString());
        Assert.Equal(0, clock.TimerCount);
        var finds = installs.FindsOf(AppId);
        clock.Advance(TimeSpan.FromHours(1));
        await classifier.WhenIdleAsync();
        Assert.Equal(finds, installs.FindsOf(AppId));
        Assert.Equal(0, clock.TimerCount);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => classifier.ClassifyAsync(AppId, Token));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => classifier.EnsureCurrentAsync(AppId, Token));
        classifier.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATitleThatIsRemovedDuringTheScanStoresNothingAndGivesNull(bool ensure)
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));

        // The first search finds the title; the second, after the folder was read, does not.
        installs.Before = (appId, _) =>
        {
            if (installs.FindsOf(appId) == 2)
            {
                installs.Remove(appId);
            }

            return Task.CompletedTask;
        };
        var clock = new ManualClock();
        var classifier = Classifier(installs, clock);

        var scan = await (ensure ? classifier.EnsureCurrentAsync(AppId, Token) : classifier.ClassifyAsync(AppId, Token));

        Assert.Null(scan);
        Assert.Equal(2, installs.FindsOf(AppId));
        Assert.Null(classifier.LatestOf(AppId));
        Assert.False(File.Exists(DeviceFileOf()));
        Assert.Equal(0, _scans);
        Assert.Equal(0, clock.TimerCount);
    }

    [Fact]
    public async Task ATitleWhoseFolderVanishesAfterTheReadStoresNothing()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));
        installs.Before = (appId, _) =>
        {
            if (installs.FindsOf(appId) == 2)
            {
                Directory.Delete(builder.InstallFolder, recursive: true);
            }

            return Task.CompletedTask;
        };
        var classifier = Classifier(installs);

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.Null(scan);
        Assert.False(File.Exists(DeviceFileOf()));
    }

    [Fact]
    public async Task ATitleCountsAsScanningWhileItsBackgroundRequestWaitsAndEndsWhenItIsDone()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var held = await HoldOtherTitleAsync(builder);
        var changes = new ConcurrentQueue<(uint AppId, bool Scanning)>();
        held.Classifier.ScanningChanged += (_, appId) => changes.Enqueue((appId, held.Classifier.IsScanning(appId)));
        Assert.False(held.Classifier.IsScanning(AppId));

        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        Assert.True(held.Classifier.IsScanning(AppId));
        Assert.True(held.Classifier.IsScanning(OtherAppId));
        Assert.Equal([(AppId, true)], changes);

        held.Release.SetResult();
        await held.Classifier.WhenIdleAsync();

        Assert.False(held.Classifier.IsScanning(AppId));
        Assert.False(held.Classifier.IsScanning(OtherAppId));
        Assert.Equal([(AppId, true), (OtherAppId, false), (AppId, false)], changes);
    }

    [Fact]
    public async Task ATitleCountsAsScanningWhileAScanRunsAndNotWhenClassifiedIsRaised()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        installs.Before = async (_, token) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(token);
        };
        var classifier = Classifier(installs);
        var events = new ConcurrentQueue<string>();
        classifier.ScanningChanged += (_, appId) => events.Enqueue($"scanning {appId} {classifier.IsScanning(appId)}");

        // The scan's own check runs inside the handler; a failed assertion there would only be logged,
        // so the handler records what it saw.
        classifier.Classified += (_, appId) => events.Enqueue($"classified {appId} {classifier.IsScanning(appId)}");
        var running = classifier.ClassifyAsync(AppId, Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.True(classifier.IsScanning(AppId));
        Assert.False(classifier.IsScanning(OtherAppId));

        release.SetResult();
        await running;

        Assert.False(classifier.IsScanning(AppId));
        Assert.Equal(
            [$"scanning {AppId} True", $"scanning {AppId} False", $"classified {AppId} False"],
            events);
    }

    [Fact]
    public async Task AWaitingBackgroundRequestThatIsSkippedEndsWithAScanningChangedToFalse()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Architecture = TitleArchitecture.X64,
            Drm = TestEntries.Clean,
        });
        var held = await HoldOtherTitleAsync(builder);
        var events = new ConcurrentQueue<string>();
        held.Classifier.ScanningChanged += (_, appId) =>
        {
            if (appId == AppId)
            {
                events.Enqueue($"scanning {held.Classifier.IsScanning(appId)}");
            }
        };
        held.Classifier.Classified += (_, appId) =>
        {
            if (appId == AppId)
            {
                events.Enqueue("classified");
            }
        };

        held.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        Assert.True(held.Classifier.IsScanning(AppId));
        held.Release.SetResult();
        await held.Classifier.WhenIdleAsync();

        Assert.Equal(0, held.Installs.FindsOf(AppId));
        Assert.False(held.Classifier.IsScanning(AppId));
        Assert.Equal(["scanning True", "scanning False"], events);
    }

    // A classifier that follows a library of one other title, whose scan is held at its start until the
    // test releases it, so that what the test publishes meanwhile waits in the queue behind it.
    private async Task<Held> HoldOtherTitleAsync(SteamInstallBuilder builder, params SteamTitle[] followed)
    {
        WriteBundled(cegNo: true);
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));
        installs.Set(new SteamInstall(OtherAppId, builder.InstallFolder, "build 1"));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        installs.Before = async (appId, token) =>
        {
            if (appId == OtherAppId)
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(token);
            }
        };
        var classifier = Classifier(installs);
        var library = new FakeSteamLibrary();
        var held = new Held(classifier, library, installs, release);
        held.Publish(followed);
        classifier.Follow(library);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        return held;
    }

    private sealed record Held(
        SteamTitleClassifier Classifier, FakeSteamLibrary Library, ScriptedInstalls Installs, TaskCompletionSource Release)
    {
        // Publishes the held title, installed and unchanged, with the titles given.
        public void Publish(params SteamTitle[] titles) =>
            Library.Publish([FakeSteamLibrary.Title(OtherAppId, InstallState.Installed, installed: true), .. titles]);
    }

    private static string[] Snapshot(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => string.Join(
                '|',
                Path.GetRelativePath(folder, path),
                new FileInfo(path).Length,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
                File.GetLastWriteTimeUtc(path).Ticks))];

    private SteamInstallBuilder Install(string kind)
    {
        var builder = new SteamInstallBuilder(AppId, kind, _log);
        _builders.Add(builder);
        return builder;
    }

    private string DeviceFileOf() => Path.Combine(DeviceFolder, $"steam-{AppId}.json");

    private DeviceLayerStore DeviceStore()
    {
        var store = new DeviceLayerStore(DeviceFolder);
        _disposables.Add(store);
        return store;
    }

    private async Task<TitleEntry?> DeviceEntryAsync() => (await DeviceStore().LoadAsync(Id, Token)).Entry;

    private async Task StoreAsync(TitleEntry entry) => await DeviceStore().SaveAsync(entry, Token);

    // What a download left of Steam's: one depot with no mark of CEG, and one way to start the
    // game.
    private static async Task WriteFactsAsync(SteamInstallBuilder builder, string program)
    {
        var folder = builder.Folders.InstalledManifestsOf(AppId);
        var facts = new InstalledSteamFacts(
            InstalledSteamFactsFile.CurrentFormat,
            [new InstalledSteamDepot(1, 111, false)],
            SteamFactsSamples.Facts(SteamFactsSamples.Option(program)),
            [program],
            []);
        await InstalledSteamFactsFile.WriteAsync(new PhysicalFileSystem(), folder, facts, Token);
        await File.WriteAllTextAsync(Path.Combine(folder, "1-111.manifest"), string.Empty, Token);
    }

    private void WriteBundled(bool cegNo, string program = SyntheticFolder.MainProgram)
    {
        Directory.CreateDirectory(BundledFolder);
        var entry = new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = BundledSlug },
            Name = "Copper Orchard",
            Executable = new ExecutableSpec { Path = program },
            Drm = new DrmClassification { Ceg = cegNo ? CegStatus.No : CegStatus.Unknown },
        };
        File.WriteAllBytes(Path.Combine(BundledFolder, $"steam-{AppId}.json"), TitleEntryJson.Write(entry, CompatLayer.Bundled));
    }

    private SteamTitleClassifier Classifier(SteamInstallBuilder builder) => Classifier(
        new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log),
        facts: new InstalledSteamFactsSource(new PhysicalFileSystem(), builder.Folders));

    private SteamTitleClassifier Classifier(
        ISteamInstalls installs, TimeProvider? time = null, InstalledSteamFactsSource? facts = null)
    {
        var compat = new CompatDatabase(new BundledSnapshot(BundledFolder), DeviceStore(), steamFacts: facts);
        var classifier = new SteamTitleClassifier(compat, installs, _log, time);
        classifier.Classified += (_, _) => Interlocked.Increment(ref _scans);
        _disposables.Add(classifier);
        return classifier;
    }

    private sealed class FixedInstalls(SteamInstall install) : ISteamInstalls
    {
        public Task<SteamInstall?> FindAsync(uint appId, CancellationToken cancellationToken) =>
            Task.FromResult<SteamInstall?>(appId == install.AppId ? install : null);
    }
}

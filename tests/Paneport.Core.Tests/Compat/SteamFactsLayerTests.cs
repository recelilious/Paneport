// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Xunit;
using static Paneport.Core.Tests.Launch.SteamFactsSamples;

namespace Paneport.Core.Tests.Compat;

// S8.6.3: what the phone works out of a Steam title's facts.json (start-without-steam.md sections 3
// and 4), and how it merges with the two layers of entries (C-0008 section 1).
public sealed class SteamFactsLayerTests
{
    private const uint AppId = 4_100_000_760;
    private const string Program = "bin/lantern.exe";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TitleId Id => TitleId.Steam(AppId);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    public void AKeyOrAFlagThatIsFoundGivesYesHoweverMuchWasNotRead(int key, bool flag)
    {
        SteamKeyState[] states = [SteamKeyState.NotRead, SteamKeyState.NotRead, SteamKeyState.NotRead];
        if (!flag)
        {
            states[key] = SteamKeyState.Found;
        }

        var facts = Installed(
            Facts() with { MissingToken = true, HasConfig = false, Keys = new(states[0], states[1], states[2]) },
            null,
            flag ? true : null);

        Assert.Equal(CegStatus.Yes, SteamFactsLayer.CegOf(facts));
        Assert.Equal(flag, SteamFactsLayer.Of(facts).FileFlag);
    }

    [Fact]
    public void NoTakesAnAnswerToEverythingThatCouldHoldASign()
    {
        Assert.Equal(CegStatus.No, SteamFactsLayer.CegOf(Installed(Facts(), false, false)));
    }

    [Theory]
    [InlineData("no facts")]
    [InlineData("no depot")]
    [InlineData("a depot without a noted answer")]
    [InlineData("a missing token")]
    [InlineData("no config section")]
    [InlineData("the public key was not read")]
    [InlineData("the check guid was not read")]
    [InlineData("the check guids were not read")]
    public void EveryGapLeavesUnknown(string gap)
    {
        var steam = Facts();
        var facts = gap switch
        {
            "no facts" => null,
            "no depot" => Installed(steam),
            "a depot without a noted answer" => Installed(steam, false, null),
            "a missing token" => Installed(steam with { MissingToken = true }, false),
            "no config section" => Installed(steam with { HasConfig = false }, false),
            "the public key was not read" => Installed(steam with { Keys = NoKeys with { CegPublicKey = SteamKeyState.NotRead } }, false),
            "the check guid was not read" => Installed(steam with { Keys = NoKeys with { CheckGuid = SteamKeyState.NotRead } }, false),
            _ => Installed(steam with { Keys = NoKeys with { CheckGuids = SteamKeyState.NotRead } }, false),
        };

        Assert.Equal(CegStatus.Unknown, SteamFactsLayer.CegOf(facts));
    }

    [Fact]
    public void TheProgramIsTheOneThatTheLaunchOptionsLeaveWithItsFolder()
    {
        var one = Installed(Facts(Option("Bin\\Lantern.EXE", workingDirectory: "Bin\\")), false);
        var layer = SteamFactsLayer.Of(one with { Programs = [Program], Folders = ["bin"] });

        Assert.Equal(Program, layer.Program!.Path);
        Assert.Equal("bin", layer.Program.WorkingDirectory);

        var two = Installed(Facts(Option(Program), Option("bin/other.exe")), false) with { Programs = [Program, "bin/other.exe"] };
        Assert.Null(SteamFactsLayer.Of(two).Program);
    }

    [Theory]
    // What the reviewed entry states wins, unknown included, and also over a key.
    [InlineData(CegStatus.No, CegStatus.Yes, false, CegStatus.No)]
    [InlineData(CegStatus.Yes, CegStatus.No, false, CegStatus.Yes)]
    [InlineData(CegStatus.Unknown, CegStatus.No, false, CegStatus.Unknown)]
    [InlineData(CegStatus.Unknown, CegStatus.Yes, false, CegStatus.Unknown)]
    // Not over the flag of a file, which is a certain sign.
    [InlineData(CegStatus.No, CegStatus.Yes, true, CegStatus.Yes)]
    [InlineData(CegStatus.Unknown, CegStatus.Yes, true, CegStatus.Yes)]
    // Where the entry states nothing, what the phone read counts.
    [InlineData(null, CegStatus.No, false, CegStatus.No)]
    [InlineData(null, CegStatus.Yes, false, CegStatus.Yes)]
    [InlineData(null, CegStatus.Unknown, false, CegStatus.Unknown)]
    public void CegComesFromTheReviewedEntryBeforeTheFactsUnlessAFileIsMarked(
        CegStatus? reviewed, CegStatus read, bool flag, CegStatus expected)
    {
        var bundled = TestEntries.Steam() with
        {
            Executable = new ExecutableSpec { Path = Program },
            Drm = new DrmClassification { Ceg = reviewed },
        };
        var device = TestEntries.Steam() with { Drm = TestEntries.Clean };

        var settings = CompatPrecedence.MergeWithSteamFacts(
            TestEntries.SteamId, bundled, device, null, new SteamFactsLayer(read, flag, null));

        Assert.Equal(expected, settings.Drm!.Ceg);
        Assert.Equal(expected == CegStatus.No ? LaunchDecision.Direct : LaunchDecision.Dock, settings.Launch);
    }

    [Fact]
    public void ATitleWithoutAnEntryStartsTheProgramOfTheFacts()
    {
        var program = new ExecutableSpec { Path = Program, WorkingDirectory = "bin" };
        var device = TestEntries.Steam() with { Drm = TestEntries.Clean };

        var settings = CompatPrecedence.MergeWithSteamFacts(
            TestEntries.SteamId, null, device, null, new SteamFactsLayer(CegStatus.No, false, program));

        Assert.Equal(Program, settings.Executable!.Path);
        Assert.Equal("bin", settings.Executable.WorkingDirectory);
        Assert.Equal(LaunchDecision.Direct, settings.Launch);

        // A program that the user chose is judged like Steam's: by the facts and the scan.
        var other = device with { Executable = new ExecutableSpec { Path = "bin/other.exe" } };
        settings = CompatPrecedence.MergeWithSteamFacts(
            TestEntries.SteamId, null, other, null, new SteamFactsLayer(CegStatus.No, false, program));
        Assert.Equal(("bin/other.exe", LaunchDecision.Direct), (settings.Executable!.Path, settings.Launch));
        Assert.Null(settings.Executable.WorkingDirectory);
    }

    // C-0008 section 1: what was reviewed counts for the reviewed program alone, so for another
    // one the facts and the scan decide, in both directions.
    [Theory]
    [InlineData(CegStatus.No, false, CegStatus.No, LaunchDecision.Direct)]
    [InlineData(CegStatus.No, false, CegStatus.Unknown, LaunchDecision.Dock)]
    [InlineData(CegStatus.No, false, CegStatus.Yes, LaunchDecision.Dock)]
    [InlineData(CegStatus.Yes, true, CegStatus.No, LaunchDecision.Direct)]
    [InlineData(CegStatus.Unknown, true, CegStatus.No, LaunchDecision.Direct)]
    public void AnotherProgramThanTheReviewedOneTakesNothingOfTheReview(
        CegStatus reviewedCeg, bool reviewedMarkers, CegStatus read, LaunchDecision expected)
    {
        var bundled = TestEntries.Steam() with
        {
            Executable = new ExecutableSpec { Path = Program },
            Drm = new DrmClassification { Ceg = reviewedCeg, SteamApi = reviewedMarkers, SteamStub = reviewedMarkers },
        };
        var device = TestEntries.Steam() with
        {
            Executable = new ExecutableSpec { Path = "bin/other.exe" },
            Drm = TestEntries.Clean,
        };

        var settings = CompatPrecedence.MergeWithSteamFacts(
            TestEntries.SteamId, bundled, device, null, new SteamFactsLayer(read, false, null));

        Assert.Equal(ReviewedClassificationUse.OtherProgram, settings.ReviewedClassification);
        Assert.Equal((false, false, read), (settings.Drm!.SteamApi, settings.Drm.SteamStub, settings.Drm.Ceg));
        Assert.Equal(expected, settings.Launch);
    }

    [Fact]
    public void WithoutAProgramTheDirectPathStaysClosed()
    {
        var device = TestEntries.Steam() with { Drm = TestEntries.Clean };

        var settings = CompatPrecedence.MergeWithSteamFacts(
            TestEntries.SteamId, null, device, null, new SteamFactsLayer(CegStatus.No, false, null));

        Assert.Equal((null, LaunchDecision.Dock), (settings.Executable, settings.Launch));
    }

    [Fact]
    public void ALocalTitleTakesNothingOfSteamsFacts()
    {
        var facts = new SteamFactsLayer(CegStatus.Yes, true, new ExecutableSpec { Path = Program });

        var settings = CompatPrecedence.MergeWithSteamFacts(TestEntries.LocalId, null, null, null, facts);

        Assert.Null(settings.Executable);
        Assert.Null(settings.Drm);
    }

    [Fact]
    public async Task TheDatabaseReadsTheFactsBesideTheInstalledManifests()
    {
        using var root = new TemporaryFolder();
        var folders = await InstallAsync(root, Installed(Facts(Option(Program)), false) with { Programs = [Program] });
        using var store = new DeviceLayerStore(root.FileOf("device"));
        var database = Database(root, store, folders);

        var title = await database.LoadAsync(Id, Token);

        Assert.Equal(Program, title.Effective.Executable!.Path);
        Assert.Equal(CegStatus.No, title.SteamFacts!.Ceg);
        Assert.Equal(CegStatus.No, title.Effective.Drm!.Ceg);
        Assert.Null(title.Device.Entry);
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("other manifests")]
    public async Task FactsThatDoNotCountLeaveTheTitleWithoutAny(string why)
    {
        using var root = new TemporaryFolder();
        var folders = await InstallAsync(root, Installed(Facts(Option(Program)), false) with { Programs = [Program] });
        var folder = folders.InstalledManifestsOf(AppId);
        if (why == "damaged")
        {
            await File.WriteAllTextAsync(Path.Combine(folder, InstalledSteamFactsFile.FileName), "{", Token);
        }
        else
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "9-9.manifest"), string.Empty, Token);
        }

        using var store = new DeviceLayerStore(root.FileOf("device"));

        var title = await Database(root, store, folders).LoadAsync(Id, Token);

        Assert.Null(title.SteamFacts);
        Assert.Null(title.Effective.Executable);
        Assert.Null(title.Effective.Drm);
    }

    [Fact]
    public async Task ABundledEntryThatNamesNoProgramLeavesTheTitleWithoutOne()
    {
        using var root = new TemporaryFolder();
        var folders = await InstallAsync(root, Installed(Facts(Option(Program)), false) with { Programs = [Program] });
        Directory.CreateDirectory(root.FileOf("bundled"));
        await File.WriteAllBytesAsync(
            Path.Combine(root.FileOf("bundled"), $"steam-{AppId}.json"),
            TitleEntryJson.Write(
                new TitleEntry { Id = new TitleEntryId { SteamAppId = AppId, Slug = "lantern" }, Name = "Lantern" },
                CompatLayer.Bundled),
            Token);
        using var store = new DeviceLayerStore(root.FileOf("device"));

        var title = await Database(root, store, folders).LoadAsync(Id, Token);

        Assert.Equal(TitleEntryStatus.Loaded, title.Bundled.Status);
        Assert.Null(title.Effective.Executable);
        Assert.Equal(CegStatus.No, title.Effective.Drm!.Ceg);
    }

    // An entry of the bundle that this build cannot read may name another program, so the one of
    // Steam does not stand in for it, although everything else would let the title start.
    [Fact]
    public async Task ABundledEntryThatThisBuildCannotReadKeepsTheProgramOfSteamOut()
    {
        using var root = new TemporaryFolder();
        var folders = await InstallAsync(root, Installed(Facts(Option(Program)), false) with { Programs = [Program] });
        Directory.CreateDirectory(root.FileOf("bundled"));
        await File.WriteAllTextAsync(Path.Combine(root.FileOf("bundled"), $"steam-{AppId}.json"), "{", Token);
        using var store = new DeviceLayerStore(root.FileOf("device"));
        await store.SaveAsync(
            new TitleEntry
            {
                Id = new TitleEntryId { SteamAppId = AppId, Slug = "lantern" },
                Name = "Lantern",
                Drm = new DrmClassification { SteamApi = false, SteamStub = false, Ceg = CegStatus.Unknown },
            },
            Token);

        var title = await Database(root, store, folders).LoadAsync(Id, Token);

        Assert.Equal(TitleEntryStatus.Rejected, title.Bundled.Status);
        Assert.Null(title.Effective.Executable);
        Assert.Equal(SteamLaunchVerdict.Dock, SteamLaunchDecision.Decide(true, false, title, null).Verdict);
    }

    // Facts as a commit writes them, with one depot for each answer about the flag.
    private static InstalledSteamFacts Installed(SteamAppFacts steam, params bool?[] flags) => new(
        InstalledSteamFactsFile.CurrentFormat,
        [.. flags.Select(static (flag, index) => new InstalledSteamDepot((uint)index + 1, (ulong)index + 100, flag))],
        steam,
        [],
        []);

    private static async Task<LibraryFolders> InstallAsync(TemporaryFolder root, InstalledSteamFacts facts)
    {
        var folders = new LibraryFolders(root.FileOf("library"), root.FileOf("downloads"));
        var folder = folders.InstalledManifestsOf(AppId);
        await InstalledSteamFactsFile.WriteAsync(new PhysicalFileSystem(), folder, facts, Token);
        foreach (var depot in facts.Depots)
        {
            await File.WriteAllTextAsync(Path.Combine(folder, $"{depot.DepotId}-{depot.ManifestId}.manifest"), string.Empty, Token);
        }

        return folders;
    }

    private static CompatDatabase Database(TemporaryFolder root, DeviceLayerStore store, LibraryFolders folders) => new(
        new BundledSnapshot(root.FileOf("bundled")), store, steamFacts: new InstalledSteamFactsSource(new PhysicalFileSystem(), folders));
}

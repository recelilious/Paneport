// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Texts;
using Xunit;
using Reason = Paneport.Core.Launch.SteamLaunchReason;
using Verdict = Paneport.Core.Launch.SteamLaunchVerdict;

namespace Paneport.Core.Tests.Launch;

// S7.2.3: the launch decision of a Steam title (docs/design/steam-classification.md section 8) against
// C-0008 sections 1 and 5: every row of the table, and every combination of the inputs checked against
// an independent statement of the rule.
public sealed class SteamLaunchDecisionTests
{
    private const string ReviewedPath = "Orchard.exe";

    private const string OtherPath = "Launcher.exe";

    private static readonly IReadOnlyList<ClassificationFinding> s_noFindings = [];

    // The title as CompatDatabase merges it from the two layers.
    private static CompatTitle Title(TitleEntry? bundled, TitleEntry? device)
    {
        var id = TestEntries.SteamId;
        return new CompatTitle(
            bundled is null ? TitleEntryResult.Missing : TitleEntryResult.Loaded(bundled),
            device is null ? TitleEntryResult.Missing : TitleEntryResult.Loaded(device),
            CompatPrecedence.Merge(id, bundled, device));
    }

    // As CompatDatabase merges a title whose facts were read.
    private static CompatTitle Title(TitleEntry? bundled, TitleEntry? device, SteamFactsLayer? facts) => new(
        bundled is null ? TitleEntryResult.Missing : TitleEntryResult.Loaded(bundled),
        device is null ? TitleEntryResult.Missing : TitleEntryResult.Loaded(device),
        CompatPrecedence.MergeWithSteamFacts(TestEntries.SteamId, bundled, device, null, facts))
    {
        SteamFacts = facts,
    };

    private static SteamFactsLayer Read(CegStatus ceg, bool program = true) =>
        new(ceg, false, program ? new ExecutableSpec { Path = ReviewedPath } : null);

    private static TitleEntry Bundled(CegStatus? ceg, bool? steamApi = null, bool? steamStub = null, string? path = ReviewedPath) =>
        TestEntries.Steam() with
        {
            Drm = new DrmClassification { Ceg = ceg, SteamApi = steamApi, SteamStub = steamStub },
            Executable = path is null ? null : new ExecutableSpec { Path = path },
        };

    // What the device computes: markers as given, ceg unknown.
    private static TitleEntry Device(bool? steamApi, bool? steamStub, string? path = null) =>
        TestEntries.Steam() with
        {
            Drm = new DrmClassification { SteamApi = steamApi, SteamStub = steamStub, Ceg = CegStatus.Unknown },
            Executable = path is null ? null : new ExecutableSpec { Path = path },
        };

    private static SteamScan Scan(bool steamApi, bool steamStub, bool certain)
    {
        var findings = new List<ClassificationFinding>();
        if (steamApi)
        {
            findings.Add(new(
                ClassificationMarker.SteamApi,
                certain ? ClassificationReason.SteamApiFile : ClassificationReason.UnreadableProgram,
                "steam_api64.dll",
                certain));
        }

        if (steamStub)
        {
            findings.Add(new(
                ClassificationMarker.SteamStub,
                certain ? ClassificationReason.WrapperSection : ClassificationReason.UnreadableMainProgram,
                ReviewedPath,
                certain));
        }

        var drm = new DrmClassification { SteamApi = steamApi, SteamStub = steamStub, Ceg = CegStatus.Unknown };
        return new SteamScan(TestEntries.SteamAppId, "build 1", new ClassificationResult(drm, findings, null));
    }

    private static SteamScan CleanScan() => Scan(false, false, true);

    // A scan of this run that found a program besides the main one, or none at all.
    private static SteamScan Listed(params string[] programs) => CleanScan() with { Programs = programs };

    private static void Check(SteamLaunchDecision decision, Verdict verdict, params Reason[] reasons)
    {
        Assert.Equal(verdict, decision.Verdict);
        Assert.Equal(reasons, decision.Reasons);
        Assert.Equal(verdict is Verdict.Direct or Verdict.WithoutSteam, decision.CanLaunch);
    }

    // The device entry with the player's choice to start the title without Steam.
    private static TitleEntry Chosen(TitleEntry device) => device with { WithoutSteam = true };

    [Fact]
    public void OnlyTheSteamApiInTheWayOffersTheStartWithoutSteamAndTheChoiceTakesIt()
    {
        var bundled = Bundled(CegStatus.No);
        var scan = Scan(true, false, certain: true);

        var offered = SteamLaunchDecision.Decide(true, false, Title(bundled, Device(true, false)), scan);
        var chosen = SteamLaunchDecision.Decide(true, false, Title(bundled, Chosen(Device(true, false))), scan);

        Check(offered, Verdict.Dock, Reason.SteamApiFound, Reason.NeedsDockPath);
        Assert.True(offered.OffersWithoutSteam);
        Check(chosen, Verdict.WithoutSteam, Reason.SteamApiFound);
        Assert.True(chosen.OffersWithoutSteam);
    }

    [Fact]
    public void ASteamApiThatWasOnlyNotRuledOutIsOfferedToo()
    {
        var title = Title(Bundled(CegStatus.No), Chosen(Device(true, false)));

        var decision = SteamLaunchDecision.Decide(true, false, title, Scan(true, false, certain: false));

        Check(decision, Verdict.WithoutSteam, Reason.SteamApiNotRuledOut);
    }

    [Fact]
    public void AReviewedSteamApiDoesNotCloseTheChoiceAndSteamsFactsCanOpenIt()
    {
        var reviewed = Title(Bundled(CegStatus.No, steamApi: true, steamStub: false), Chosen(Device(false, false)));
        var fromSteam = Title(null, Chosen(Device(true, false)), Read(CegStatus.No));

        Assert.Equal(
            Verdict.WithoutSteam,
            SteamLaunchDecision.Decide(true, false, reviewed, CleanScan()).Verdict);
        Assert.Equal(
            Verdict.WithoutSteam,
            SteamLaunchDecision.Decide(true, false, fromSteam, Scan(true, false, certain: true)).Verdict);
    }

    // Stage S8.6.6: a copy protection is warned of and does not take the choice away. A reviewed
    // steamStub of false describes the build that was reviewed, and the scan the one that would
    // start.
    [Theory]
    [InlineData(true, Reason.SteamStubFound)]
    [InlineData(false, Reason.SteamStubNotRuledOut)]
    public void AWrapperThatTheScanSawIsToldAndDoesNotCloseTheChoice(bool certain, Reason stub)
    {
        var protection = certain ? SteamProtection.Found : SteamProtection.NotRuledOut;
        var bundled = Bundled(CegStatus.No, steamApi: true, steamStub: false);
        var scan = Scan(true, true, certain);

        var offered = SteamLaunchDecision.Decide(true, false, Title(bundled, Device(true, true)), scan);
        var chosen = SteamLaunchDecision.Decide(true, false, Title(bundled, Chosen(Device(true, true))), scan);

        Check(offered, Verdict.Dock, Reason.SteamApiFound, stub, Reason.NeedsDockPath);
        Assert.True(offered.OffersWithoutSteam);
        Check(chosen, Verdict.WithoutSteam, Reason.SteamApiFound, stub);
        Assert.Equal(protection, SteamLaunchDecision.ProtectionOf(Title(bundled, Device(true, true)), scan));
        Assert.Null(SteamLaunchDecision.StartLineOf(Title(bundled, Device(true, true)), scan));
    }

    // Before a scan of the folder, a wrapper is not ruled out, and the page has the files checked.
    [Fact]
    public void AFolderThatNoScanReadIsOfferedWithAProtectionThatIsNotRuledOut()
    {
        var title = Title(Bundled(CegStatus.No, steamApi: true, steamStub: false), null);

        var decision = SteamLaunchDecision.Decide(true, false, title, null);

        Check(decision, Verdict.Dock, Reason.SteamApiFound, Reason.NeedsDockPath);
        Assert.True(decision.OffersWithoutSteam);
        Assert.Equal(SteamProtection.NotRuledOut, SteamLaunchDecision.ProtectionOf(title, null));
    }

    [Theory]
    [InlineData(CegStatus.Yes)]
    [InlineData(CegStatus.Unknown)]
    public void SteamsFactsThatDoNotRuleCegOutStillOfferTheStart(CegStatus ceg)
    {
        var protection = ceg == CegStatus.Yes ? SteamProtection.Found : SteamProtection.NotRuledOut;
        var title = Title(null, Chosen(Device(false, false)), Read(ceg));

        var decision = SteamLaunchDecision.Decide(true, false, title, CleanScan());

        Assert.Equal(Verdict.WithoutSteam, decision.Verdict);
        Assert.True(decision.OffersWithoutSteam);
        Assert.Equal(protection, SteamLaunchDecision.ProtectionOf(title, CleanScan()));
    }

    // A title that an older Paneport downloaded has no facts of Steam's, so nothing rules CEG out.
    [Fact]
    public void ATitleOfAnOlderPaneportIsOfferedAsOneThatIsNotRuledOut()
    {
        var bundled = Bundled(null);
        var title = Title(bundled, Device(false, false));

        var decision = SteamLaunchDecision.Decide(true, false, title, CleanScan());

        Assert.Equal((Verdict.Dock, true), (decision.Verdict, decision.OffersWithoutSteam));
        Assert.Contains(Reason.NoSteamFacts, decision.Reasons);
        Assert.Equal(SteamProtection.NotRuledOut, SteamLaunchDecision.ProtectionOf(title, CleanScan()));
        Assert.Null(SteamLaunchDecision.StartLineOf(title, CleanScan()));
    }

    // The device layer names a program where the bundled entry has another one. It is judged like
    // any other: by the facts and the scan.
    [Fact]
    public void AProgramThatTheDeviceNamesInPlaceOfTheReviewedOneMayBeTried()
    {
        var bundled = Bundled(null);
        var title = Title(bundled, Chosen(Device(true, false, OtherPath)), Read(CegStatus.No));

        var decision = SteamLaunchDecision.Decide(true, false, title, Scan(true, false, certain: true));

        Assert.Equal(Verdict.WithoutSteam, decision.Verdict);
        Assert.True(decision.OffersWithoutSteam);
    }

    // Without a program there is nothing to try.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATitleWithoutAKnownProgramOffersNothing(bool chosen)
    {
        var device = chosen ? Chosen(Device(true, false)) : Device(true, false);
        var title = Title(null, device, Read(CegStatus.No, program: false));

        var decision = SteamLaunchDecision.Decide(true, false, title, Scan(true, false, certain: true));

        Assert.Equal((Verdict.Dock, false, false), (decision.Verdict, decision.OffersWithoutSteam, decision.CanLaunch));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ATitleThatIsNotReadyOffersNothing(bool installed, bool pending)
    {
        var title = Title(Bundled(CegStatus.No), Chosen(Device(true, false)));

        var decision = SteamLaunchDecision.Decide(installed, pending, title, Scan(true, false, certain: true));

        Assert.False(decision.OffersWithoutSteam);
        Assert.False(decision.CanLaunch);
    }

    [Fact]
    public void AFailedScanOffersNothing()
    {
        var title = Title(Bundled(CegStatus.No), Chosen(Device(true, false)));

        var decision = SteamLaunchDecision.Decide(
            true, false, title, new SteamScan(TestEntries.SteamAppId, "build 1", null));

        Check(decision, Verdict.NotClassified, Reason.FilesUnreadable);
        Assert.False(decision.OffersWithoutSteam);
    }

    [Fact]
    public void NoEntryGivesDockWithItsReasonsWhereTheStubIsNotRuledOut()
    {
        var device = Device(false, true);
        var title = Title(null, device);

        Check(
            SteamLaunchDecision.Decide(true, false, title, new SteamScan(
                TestEntries.SteamAppId,
                "build 1",
                new ClassificationResult(
                    device.Drm!,
                    [new(ClassificationMarker.SteamStub, ClassificationReason.NoMainProgram, string.Empty, false)],
                    null))),
            Verdict.Dock,
            Reason.SteamStubNotRuledOut,
            Reason.NoMainProgram,
            Reason.CegUnknown,
            Reason.NoSteamFacts,
            Reason.NeedsDockPath);

        // After a restart there is no scan, and the same device file reads as found.
        Check(
            SteamLaunchDecision.Decide(true, false, title, null),
            Verdict.Dock,
            Reason.SteamStubFound,
            Reason.NoMainProgram,
            Reason.CegUnknown,
            Reason.NoSteamFacts,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void NoEntryAtAllIsNotClassifiedUntilTheDeviceFileExists()
    {
        // No layer: drm is null, which blocks nothing, so the title is not classified yet.
        Check(
            SteamLaunchDecision.Decide(true, false, Title(null, null), null),
            Verdict.NotClassified,
            Reason.NotClassified);
    }

    [Fact]
    public void ReviewedCegNoAndACleanFolderGiveDirect()
    {
        var title = Title(Bundled(CegStatus.No), Device(false, false));

        Check(SteamLaunchDecision.Decide(true, false, title, CleanScan()), Verdict.Direct);
        Check(SteamLaunchDecision.Decide(true, false, title, null), Verdict.Direct);
    }

    [Fact]
    public void ReviewedCegUnknownAndACleanFolderGiveDock()
    {
        var title = Title(Bundled(CegStatus.Unknown), Device(false, false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, CleanScan()),
            Verdict.Dock,
            Reason.CegUnknown,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void ReviewedCegYesGivesDockWithCegYes()
    {
        var title = Title(Bundled(CegStatus.Yes), Device(false, false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, CleanScan()),
            Verdict.Dock,
            Reason.CegYes,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void TheSameCleanFolderWithNoEntryGivesDock()
    {
        var title = Title(null, Device(false, false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, CleanScan()),
            Verdict.Dock,
            Reason.NoMainProgram,
            Reason.CegUnknown,
            Reason.NoSteamFacts,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void WithoutAnEntryTheFactsAndACleanFolderGiveDirect()
    {
        var title = Title(null, Device(false, false), Read(CegStatus.No));

        Check(SteamLaunchDecision.Decide(true, false, title, CleanScan()), Verdict.Direct);
    }

    [Fact]
    public void TheReasonsSayWhatSteamsFactsLeftOpen()
    {
        var title = Title(null, Device(false, false), Read(CegStatus.Unknown, program: false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, CleanScan()),
            Verdict.Dock,
            Reason.NoProgramFromSteam,
            Reason.CegNotRuledOutBySteam,
            Reason.NeedsDockPath);
    }

    // The line of a title that the player cannot try, which is one without a program.
    [Fact]
    public void OnlyATitleWithoutAProgramHasALineOfItsOwn()
    {
        var none = Title(null, Device(true, false), Read(CegStatus.No, program: false));
        var older = Title(null, Device(false, true));
        var known = Title(Bundled(CegStatus.Yes), Device(true, true));

        Assert.Equal(TitlePageTexts.ChooseProgramBelow, SteamLaunchDecision.StartLineOf(none, Listed("game.exe")));
        Assert.Equal(TitlePageTexts.ChooseProgramBelow, SteamLaunchDecision.StartLineOf(older, Listed("a.exe", "b.exe")));
        Assert.Equal(LaunchTexts.NoKnownProgram, SteamLaunchDecision.StartLineOf(none, Listed()));
        Assert.Equal(LaunchTexts.NoKnownProgram, SteamLaunchDecision.StartLineOf(none, null));
        Assert.Null(SteamLaunchDecision.StartLineOf(known, Listed("Orchard.exe")));
        Assert.Null(SteamLaunchDecision.StartLineOf(known, null));
    }

    public static TheoryData<CegStatus?, CegStatus?, bool?, bool, bool?, string> Protections()
    {
        var data = new TheoryData<CegStatus?, CegStatus?, bool?, bool, bool?, string>();
        CegStatus?[] cegs = [null, CegStatus.No, CegStatus.Unknown, CegStatus.Yes];
        bool?[] markers = [false, true, null];
        foreach (var reviewed in cegs)
        {
            foreach (var read in cegs)
            {
                foreach (var reviewedStub in markers)
                {
                    foreach (var reviewedProgram in new[] { false, true })
                    {
                        foreach (var stored in markers)
                        {
                            foreach (var scan in (string[])["none", "clean", "found", "not ruled out"])
                            {
                                data.Add(reviewed, read, reviewedStub, reviewedProgram, stored, scan);
                            }
                        }
                    }
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Protections))]
    public void TheProtectionThatIsToldFollowsWhatIsKnown(
        CegStatus? reviewed, CegStatus? read, bool? reviewedStub, bool reviewedProgram, bool? stored, string files)
    {
        var title = Title(
            Bundled(reviewed, steamStub: reviewedStub),
            Device(false, stored, reviewedProgram ? null : OtherPath),
            read is { } ceg ? Read(ceg, program: false) : null);
        var scan = files switch
        {
            "clean" => CleanScan(),
            "found" => Scan(false, true, certain: true),
            "not ruled out" => Scan(false, true, certain: false),
            _ => null,
        };

        var protection = SteamLaunchDecision.ProtectionOf(title, scan);

        // The reviewed values count while the device runs the reviewed program, and stand before
        // what the phone read and computed.
        var effectiveCeg = (reviewedProgram ? reviewed : null) ?? read ?? CegStatus.Unknown;
        var effectiveStub = (reviewedProgram ? reviewedStub : null) ?? stored;
        var found = effectiveCeg == CegStatus.Yes || files == "found" || (reviewedProgram && reviewedStub == true);
        var none = effectiveCeg == CegStatus.No && effectiveStub != true && stored == false;
        Assert.Equal(
            found ? SteamProtection.Found : none ? SteamProtection.None : SteamProtection.NotRuledOut,
            protection);
    }

    // A file of the Steam API is no copy protection, and neither is one that could not be ruled out.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSteamApiAloneIsNoProtection(bool certain)
    {
        var title = Title(Bundled(CegStatus.No), Device(true, false));

        Assert.Equal(SteamProtection.None, SteamLaunchDecision.ProtectionOf(title, Scan(true, false, certain)));
    }

    [Fact]
    public void ComputedSteamApiGivesDockWithSteamApiFound()
    {
        var title = Title(Bundled(CegStatus.No), Device(true, false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, Scan(true, false, certain: true)),
            Verdict.Dock,
            Reason.SteamApiFound,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void ComputedSteamApiFromAnUncertainFindingOnlyIsNotRuledOut()
    {
        var title = Title(Bundled(CegStatus.No), Device(true, false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, Scan(true, false, certain: false)),
            Verdict.Dock,
            Reason.SteamApiNotRuledOut,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void OneCertainFindingAmongUncertainOnesIsFound()
    {
        var title = Title(Bundled(CegStatus.No), Device(true, false));
        var drm = new DrmClassification { SteamApi = true, SteamStub = false, Ceg = CegStatus.Unknown };
        var scan = new SteamScan(
            TestEntries.SteamAppId,
            "build 1",
            new ClassificationResult(
                drm,
                [
                    new(ClassificationMarker.SteamApi, ClassificationReason.UnreadableProgram, "a.dll", false),
                    new(ClassificationMarker.SteamApi, ClassificationReason.SteamApiImport, "b.dll", true),
                ],
                null));

        Check(
            SteamLaunchDecision.Decide(true, false, title, scan),
            Verdict.Dock,
            Reason.SteamApiFound,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void ComputedStubFoundAndNotRuledOutAreTold()
    {
        var title = Title(Bundled(CegStatus.No), Device(false, true));

        Check(
            SteamLaunchDecision.Decide(true, false, title, Scan(false, true, certain: true)),
            Verdict.Dock,
            Reason.SteamStubFound,
            Reason.NeedsDockPath);
        Check(
            SteamLaunchDecision.Decide(true, false, title, Scan(false, true, certain: false)),
            Verdict.Dock,
            Reason.SteamStubNotRuledOut,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void BothMarkersAreToldInTheOrderOfTheDocument()
    {
        var title = Title(Bundled(CegStatus.Yes), Device(true, true));

        Check(
            SteamLaunchDecision.Decide(true, false, title, Scan(true, true, certain: true)),
            Verdict.Dock,
            Reason.SteamApiFound,
            Reason.SteamStubFound,
            Reason.CegYes,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void ReviewedSteamApiFalseWinsOverComputedTrue()
    {
        var title = Title(Bundled(CegStatus.No, steamApi: false), Device(true, false));

        Check(SteamLaunchDecision.Decide(true, false, title, Scan(true, false, certain: true)), Verdict.Direct);
        Check(SteamLaunchDecision.Decide(true, false, title, Scan(true, false, certain: false)), Verdict.Direct);
    }

    [Fact]
    public void ReviewedBlockerWinsAndIsNeverNotRuledOut()
    {
        // The reviewed entry says true; the scan only could not rule it out, but a reviewed value stands for it.
        var title = Title(Bundled(CegStatus.No, steamStub: true), Device(false, false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, Scan(false, true, certain: false)),
            Verdict.Dock,
            Reason.SteamStubFound,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void ADeviceExecutableOfAnotherPathMakesTheReviewedValuesNotCount()
    {
        var title = Title(Bundled(CegStatus.No), Device(false, false, OtherPath));

        Check(
            SteamLaunchDecision.Decide(true, false, title, CleanScan()),
            Verdict.Dock,
            Reason.CegUnknown,
            Reason.NoSteamFacts,
            Reason.OtherProgram,
            Reason.NeedsDockPath);

        // With what Steam says of the build, the other program is judged like any other, and one
        // that shows no sign of anything starts directly.
        Check(
            SteamLaunchDecision.Decide(
                true, false, Title(Bundled(CegStatus.Yes), Device(false, false, OtherPath), Read(CegStatus.No)), CleanScan()),
            Verdict.Direct);
    }

    [Fact]
    public void ADeviceExecutableOfTheSamePathKeepsTheReviewedValues()
    {
        var title = Title(Bundled(CegStatus.No), Device(false, false, ReviewedPath));

        Check(SteamLaunchDecision.Decide(true, false, title, CleanScan()), Verdict.Direct);
    }

    [Fact]
    public void ReviewedValuesWithoutAProgramGiveDockWithNoMainProgram()
    {
        var title = Title(Bundled(CegStatus.No, path: null), Device(false, false));

        Check(
            SteamLaunchDecision.Decide(true, false, title, CleanScan()),
            Verdict.Dock,
            Reason.NoMainProgram,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void ADeviceEntryCannotMakeADockTitleDirect()
    {
        // A device entry that claims ceg no for a Steam title is rejected by the reader ...
        var claims = Device(false, false, ReviewedPath) with
        {
            Drm = new DrmClassification { SteamApi = false, SteamStub = false, Ceg = CegStatus.No },
        };
        Assert.NotEmpty(TitleEntryJson.Validate(claims, CompatLayer.Device));

        // ... and the merge does not take it either, with a reviewed ceg unknown or none at all.
        foreach (var bundled in new[] { Bundled(CegStatus.Unknown), null })
        {
            var title = Title(bundled, claims);
            Assert.NotEqual(Verdict.Direct, SteamLaunchDecision.Decide(true, false, title, CleanScan()).Verdict);
        }

        Check(
            SteamLaunchDecision.Decide(true, false, Title(Bundled(CegStatus.Unknown), claims), CleanScan()),
            Verdict.Dock,
            Reason.CegUnknown,
            Reason.NeedsDockPath);

        // A device entry that names another program while the reviewed ceg is no stays Dock.
        Check(
            SteamLaunchDecision.Decide(
                true, false, Title(Bundled(CegStatus.No), Device(false, false, OtherPath)), CleanScan()),
            Verdict.Dock,
            Reason.CegUnknown,
            Reason.NoSteamFacts,
            Reason.OtherProgram,
            Reason.NeedsDockPath);
    }

    [Fact]
    public void ReviewedCegNoBeforeTheFirstScanIsNotClassified()
    {
        Check(
            SteamLaunchDecision.Decide(true, false, Title(Bundled(CegStatus.No), null), null),
            Verdict.NotClassified,
            Reason.NotClassified);
    }

    [Fact]
    public void AFailedScanIsFilesUnreadable()
    {
        var failed = new SteamScan(TestEntries.SteamAppId, "build 1", null);

        Check(
            SteamLaunchDecision.Decide(true, false, Title(Bundled(CegStatus.No), Device(false, false)), failed),
            Verdict.NotClassified,
            Reason.FilesUnreadable);
    }

    [Fact]
    public void AScanThatKeptARejectedDeviceFileGivesItsOwnReasonOnlyWhenTheTitleIsUnclassified()
    {
        var unclassified = Title(Bundled(CegStatus.No), null);
        var rejected = CleanScan() with { DeviceEntryRejected = true };

        Check(SteamLaunchDecision.Decide(true, false, unclassified, rejected), Verdict.NotClassified, Reason.DeviceEntryRejected);
        Check(SteamLaunchDecision.Decide(true, false, unclassified, CleanScan()), Verdict.NotClassified, Reason.NotClassified);
        Check(SteamLaunchDecision.Decide(true, false, unclassified, null), Verdict.NotClassified, Reason.NotClassified);
        Check(
            SteamLaunchDecision.Decide(true, false, Title(Bundled(CegStatus.No), Device(false, false)), rejected),
            Verdict.Direct);
    }

    [Fact]
    public void TheRefusalOfADockSteamTitleIsTheLinesOfItsDecision()
    {
        var dock = Title(Bundled(CegStatus.No), Device(true, false));
        var direct = Title(Bundled(CegStatus.No), Device(false, false));
        var expected = SteamLaunchDecision.Decide(true, false, dock, null).Reasons.Select(SteamLaunchDecision.TextOf).ToArray();

        var lines = LaunchRefusal.Reasons(dock);

        Assert.Equal(expected, lines);
        Assert.Contains(SteamLaunchDecision.TextOf(Reason.NeedsDockPath), lines);
        Assert.Contains(SteamLaunchDecision.TextOf(Reason.SteamApiFound), lines);
        Assert.Empty(LaunchRefusal.Reasons(direct));
    }

    [Fact]
    public void TheRefusalOfADecisionMapsEveryReasonThroughItsText()
    {
        var reasons = Enum.GetValues<Reason>();
        var decision = new SteamLaunchDecision(Verdict.Dock, reasons);

        Assert.Equal(reasons.Select(SteamLaunchDecision.TextOf), LaunchRefusal.Reasons(decision));
        Assert.Empty(LaunchRefusal.Reasons(new SteamLaunchDecision(Verdict.Direct, [])));
        Assert.Throws<ArgumentNullException>(() => LaunchRefusal.Reasons((SteamLaunchDecision)null!));
    }

    [Fact]
    public void NotInstalledAndPendingUpdateComeFirst()
    {
        var direct = Title(Bundled(CegStatus.No), Device(false, false));
        var failed = new SteamScan(TestEntries.SteamAppId, "build 1", null);

        Check(SteamLaunchDecision.Decide(false, false, direct, CleanScan()), Verdict.NotInstalled, Reason.NotInstalled);
        Check(SteamLaunchDecision.Decide(false, true, direct, failed), Verdict.NotInstalled, Reason.NotInstalled);
        Check(SteamLaunchDecision.Decide(true, true, direct, CleanScan()), Verdict.UpdatePending, Reason.UpdatePending);
        Check(SteamLaunchDecision.Decide(true, true, direct, failed), Verdict.UpdatePending, Reason.UpdatePending);
        Check(SteamLaunchDecision.Decide(true, true, Title(null, null), null), Verdict.UpdatePending, Reason.UpdatePending);
    }

    [Fact]
    public void AnUpdateThatAddsTheSteamApiMovesAReviewedCegOnlyEntryFromDirectToDock()
    {
        var reviewed = Bundled(CegStatus.No);

        // Before the update: the computed classification is clean.
        Check(
            SteamLaunchDecision.Decide(true, false, Title(reviewed, Device(false, false)), CleanScan()),
            Verdict.Direct);

        // After it, steam_api.dll is in the folder.
        Check(
            SteamLaunchDecision.Decide(
                true, false, Title(reviewed, Device(true, false)), Scan(true, false, certain: true)),
            Verdict.Dock,
            Reason.SteamApiFound,
            Reason.NeedsDockPath);

        // A reviewed steamApi of false keeps the title Direct at the same path.
        Check(
            SteamLaunchDecision.Decide(
                true,
                false,
                Title(Bundled(CegStatus.No, steamApi: false), Device(true, false)),
                Scan(true, false, certain: true)),
            Verdict.Direct);
    }

    [Fact]
    public void ABundledSteamEntryWithReviewedValuesPassesItsChecks()
    {
        Assert.Empty(TitleEntryJson.Validate(Bundled(CegStatus.No, false, false), CompatLayer.Bundled));
        Assert.Empty(TitleEntryJson.Validate(Device(true, null, OtherPath), CompatLayer.Device));
    }

    [Fact]
    public void ALocalTitleIsRefused()
    {
        var local = new CompatTitle(
            TitleEntryResult.Missing,
            TitleEntryResult.Missing,
            CompatPrecedence.Merge(TestEntries.LocalId, null, null));

        Assert.Throws<ArgumentException>(() => SteamLaunchDecision.Decide(true, false, local, null));
        Assert.Throws<ArgumentNullException>(() => SteamLaunchDecision.Decide(true, false, null!, null));
    }

    public static TheoryData<bool?, bool?, int, bool?, int, int, bool, bool> Combinations()
    {
        var data = new TheoryData<bool?, bool?, int, bool?, int, int, bool, bool>();
        bool?[] markers = [false, true, null];
        foreach (var api in markers)
        {
            foreach (var stub in markers)
            {
                // reviewed ceg: 0 none (no bundled entry), 1 no, 2 unknown, 3 yes
                for (var ceg = 0; ceg <= 3; ceg++)
                {
                    // reviewed steamStub, stated only by a bundled entry
                    foreach (var reviewedStub in ceg == 0 ? [null] : markers)
                    {
                        // bundled executable: 0 none, 1 named (only with a bundled entry)
                        for (var bundledProgram = 0; bundledProgram <= (ceg == 0 ? 0 : 1); bundledProgram++)
                        {
                            // device executable: 0 none, 1 another path, 2 the reviewed path
                            for (var deviceProgram = 0; deviceProgram <= 2; deviceProgram++)
                            {
                                foreach (var pending in new[] { false, true })
                                {
                                    foreach (var chosen in new[] { false, true })
                                    {
                                        data.Add(
                                            api, stub, ceg, reviewedStub, bundledProgram, deviceProgram, pending, chosen);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    public void EveryCombinationFollowsTheRuleOfC0008(
        bool? api, bool? stub, int ceg, bool? reviewedStub, int bundledProgram, int deviceProgram, bool pending, bool chosen)
    {
        CegStatus?[] cegs = [null, CegStatus.No, CegStatus.Unknown, CegStatus.Yes];
        var bundled = ceg == 0
            ? null
            : Bundled(cegs[ceg], steamStub: reviewedStub, path: bundledProgram == 1 ? ReviewedPath : null);
        var devicePath = deviceProgram switch { 1 => OtherPath, 2 => ReviewedPath, _ => null };
        var device = Device(api, stub, devicePath) with { WithoutSteam = chosen ? true : null };
        var scan = api is null || stub is null ? null : Scan(api.Value, stub.Value, certain: true);
        var title = Title(bundled, device);

        var decision = SteamLaunchDecision.Decide(true, pending, title, scan);

        // The rule, stated again here. The reviewed values count while the device runs the reviewed
        // program.
        var reviewedCounts = ceg != 0 && (devicePath is null || (bundledProgram == 1 && devicePath == ReviewedPath));
        var effectiveCeg = reviewedCounts ? cegs[ceg] : CegStatus.Unknown;
        var effectiveStub = reviewedCounts ? reviewedStub ?? stub : stub;
        var named = devicePath is not null || (ceg != 0 && bundledProgram == 1);
        var blocked = api == true || effectiveStub == true || effectiveCeg != CegStatus.No;

        // Every title of the Dock path with a program may be tried, whatever is in the way.
        var mayBeTried = !pending && blocked && named;
        Verdict expected;
        if (pending)
        {
            expected = Verdict.UpdatePending;
        }
        else if (mayBeTried && chosen)
        {
            expected = Verdict.WithoutSteam;
        }
        else if (blocked)
        {
            expected = Verdict.Dock;
        }
        else if (api is null || effectiveStub is null)
        {
            expected = Verdict.NotClassified;
        }
        else
        {
            expected = named ? Verdict.Direct : Verdict.Dock;
        }

        Assert.Equal(expected, decision.Verdict);
        Assert.Equal(mayBeTried, decision.OffersWithoutSteam);

        // Nothing starts without a program, and nothing starts directly with a protection or a
        // value that is not known.
        if (decision.CanLaunch)
        {
            Assert.True(named);
        }

        if (expected == Verdict.Direct)
        {
            Assert.Equal((false, CegStatus.No), (effectiveStub, effectiveCeg));
            Assert.Empty(decision.Reasons);
            return;
        }

        if (expected is not (Verdict.Dock or Verdict.WithoutSteam))
        {
            Assert.Single(decision.Reasons);
            return;
        }

        // A start without Steam says the same as the Dock path but that the title needs Steam.
        if (expected == Verdict.Dock)
        {
            Assert.Equal(Reason.NeedsDockPath, decision.Reasons[^1]);
        }
        else
        {
            Assert.DoesNotContain(Reason.NeedsDockPath, decision.Reasons);
        }

        Assert.Equal(api == true, decision.Reasons.Contains(Reason.SteamApiFound));
        Assert.Equal(
            effectiveStub == true || (api == true && stub == true), decision.Reasons.Contains(Reason.SteamStubFound));
        Assert.Equal(!named, decision.Reasons.Contains(Reason.NoMainProgram));
        Assert.Equal(effectiveCeg == CegStatus.Yes, decision.Reasons.Contains(Reason.CegYes));
        Assert.Equal(effectiveCeg == CegStatus.Unknown, decision.Reasons.Contains(Reason.CegUnknown));
        Assert.Equal(
            ceg != 0 && !reviewedCounts, decision.Reasons.Contains(Reason.OtherProgram));

        // These titles have no facts of Steam's, which matters only where no reviewed ceg counts:
        // every bundled entry here states one, and names the program or none at all.
        Assert.Equal(
            !reviewedCounts, decision.Reasons.Contains(Reason.NoSteamFacts));
        Assert.Equal(decision.Reasons.Distinct().Count(), decision.Reasons.Count);
        Assert.Equal(
            decision.Reasons.OrderBy(reason => (int)reason),
            decision.Reasons);
    }

    [Fact]
    public void EveryReasonHasOneLineOfText()
    {
        var texts = new List<string>();
        foreach (var reason in Enum.GetValues<Reason>())
        {
            var text = SteamLaunchDecision.TextOf(reason);
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.EndsWith(".", text, StringComparison.Ordinal);
            Assert.DoesNotContain('\n', text);
            Assert.All(text, character => Assert.True(character < 0x80));
            texts.Add(text);
        }

        Assert.Equal(texts.Count, texts.Distinct().Count());
        Assert.Equal("The game needs Steam's own software to run.", SteamLaunchDecision.TextOf(Reason.NeedsDockPath));
        Assert.Equal(
            "The Steam API could not be ruled out: a file could not be read, a link was not followed, or a program's imports could not be followed.",
            SteamLaunchDecision.TextOf(Reason.SteamApiNotRuledOut));
        Assert.Throws<ArgumentOutOfRangeException>(() => SteamLaunchDecision.TextOf((Reason)999));
    }
}

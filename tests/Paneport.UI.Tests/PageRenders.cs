// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Paneport.Core.About;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Display;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// Saves the pages of M7.1 as pictures, to look at. It does nothing unless the environment variable
// PANEPORT_RENDER_DIR names a folder; then the headless platform draws with Skia (TestAppBuilder),
// and each page and state is saved there as a PNG at 402 by 874 points with scale 2, in the light
// and in the dark theme, and the Library and Downloads pages also at 874 by 402. The file names are
// numbered and say what they show. A file of the same name is replaced and nothing else in the
// folder is touched, so a picture of a state that is gone stays until someone deletes it. The
// pictures use made-up names only.
public sealed class PageRenders
{
    private const uint Id = SteamSamples.FirstId;
    private const double Scale = 2;

    // What looks at each page and state in place of saving pictures of it, or null (ChinesePagesTests).
    private readonly Action<string, Visual>? _inspect;

    public PageRenders()
    {
    }

    internal PageRenders(Action<string, Visual> inspect) => _inspect = inspect;

    // The safe areas of an iPhone held upright and on its side.
    private static readonly Thickness s_portraitSafeArea = new(0, 59, 0, 34);
    private static readonly Thickness s_landscapeSafeArea = new(59, 0, 59, 21);

    public static bool IsEnabled => NamedFolder is not null;

    private static string? NamedFolder
    {
        get
        {
            var folder = Environment.GetEnvironmentVariable("PANEPORT_RENDER_DIR");
            return string.IsNullOrWhiteSpace(folder) ? null : folder;
        }
    }

    // A run that only looks at the pages needs no folder.
    private string? Folder => _inspect is null ? NamedFolder : string.Empty;

    [AvaloniaFact]
    public async Task RendersThePagesToPngFilesWhenAFolderIsNamed()
    {
        if (Folder is not { } folder)
        {
            return;
        }

        CreateFolder(folder);

        var lantern = SteamSamples.Owned(Id, "Lantern Test App", size: 8_100_000_000);
        var harbor = SteamSamples.Installed(Id + 1, "Harbor Test App", 5_300_000_000);
        var quill = SteamSamples.Owned(Id + 2, "Quill Test App", size: 800_000_000);
        var orchard = SteamSamples.WithState(SteamSamples.Owned(Id + 3, "Orchard Test App", size: 3_900_000_000), InstallState.Paused(0.4));
        var beacon = SteamSamples.WithState(SteamSamples.Owned(Id + 4, "Beacon Test App", size: 2_100_000_000), InstallState.Failed(0.1));
        var mango = SteamSamples.WithState(SteamSamples.Installed(Id + 5, "Mango Test App"), InstallState.UpdatePending) with { IsUpdatePending = true };
        var mapping = SteamSamples.Owned(Id + 6, "Mapping Test Tool", "tool", 90_000_000);
        var mixed = new[]
        {
            SteamSamples.WithState(lantern, InstallState.Downloading(0.39)),
            harbor,
            quill,
            orchard,
            beacon,
            mango,
            mapping,
        };
        var compass = SteamSamples.Owned(Id + 7, "Compass Test App", size: 6_200_000_000);
        var meadow = SteamSamples.Owned(Id + 8, "Meadow Test App", size: 1_400_000_000);

        // One download has the same state, size and progress on every page.
        var downloading = Dl(lantern, InstallStatus.Downloading, 0.39);

        // Library
        await Render(folder, "01-library-signed-out", landscape: false, (fakes, _) => fakes.SteamLibrary.Publish(SteamSamples.State([])));
        await Render(folder, "02-library-connecting", landscape: false, (fakes, _) =>
        {
            fakes.Steam.Status = new SteamSessionStatus(SteamSessionState.Connecting, SignInSaved: true, SteamTransport.None, Problem: null);
            fakes.SteamLibrary.Publish(SteamSamples.State([harbor]));
        });
        await Render(folder, "03-library-with-titles", landscape: false, (fakes, _) =>
        {
            SteamPageKit.SignIn(fakes);
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed, downloading));
        });
        await Render(folder, "04-library-syncing", landscape: false, (fakes, _) =>
        {
            SteamPageKit.SignIn(fakes);
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed) with { IsSyncing = true });
        });
        await Render(folder, "05-library-sync-failed", landscape: false, (fakes, _) =>
        {
            SteamPageKit.SignIn(fakes);
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed) with { SyncProblem = LibraryTexts.NotListed });
        });
        await Render(folder, "05a-library-offline", landscape: false, (fakes, _) =>
        {
            fakes.Steam.Status = new SteamSessionStatus(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: null);
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed));
        });
        await Render(folder, "05b-library-empty-signed-in", landscape: false, (fakes, _) =>
        {
            SteamPageKit.SignIn(fakes);
            fakes.ImportedTitles = new FakeLibraryService([]);
            fakes.SteamLibrary.Publish(SteamSamples.State([]));
        });
        await Render(folder, "06-library-filtered-no-match", landscape: false, async (fakes, harness) =>
        {
            SteamPageKit.SignIn(fakes);
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed, downloading));
            harness.Flush();
            SteamPageKit.Named<TextBox>(harness.Page<LibraryPage>(), "Search").Text = "zebra";
            await Task.CompletedTask;
        });
        await Render(folder, "07-library-paused-downloads", landscape: false, (fakes, _) =>
        {
            SteamPageKit.SignIn(fakes);
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed, Dl(orchard, InstallStatus.Paused, 0.4), Dl(beacon, InstallStatus.Failed, 0.1)));
        });
        await Render(folder, "08-library-with-titles", landscape: true, (fakes, _) =>
        {
            SteamPageKit.SignIn(fakes);
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed, downloading));
        });
        await Render(folder, "09-library-signed-out", landscape: true, (fakes, _) => fakes.SteamLibrary.Publish(SteamSamples.State([])));

        // Title details
        await Render(folder, "10-title-not-installed", landscape: false, (fakes, harness) => Title(fakes, harness, lantern));
        await Render(folder, "11-title-no-space", landscape: false, async (fakes, harness) =>
        {
            fakes.SteamLibrary.InstallAnswer = InstallAnswer.Refused(DownloadTexts.NoSpace) with { SpaceNeeded = 10_247_483_648, SpaceFree = 9_100_000_000 };
            await Title(fakes, harness, lantern);
            harness.Click(SteamPageKit.Button(harness.Page<SteamTitleDetailsPage>(), "Install"));
        });
        await Render(folder, "12-title-cannot-install", landscape: false, (fakes, harness) => Title(fakes, harness, lantern with { InstallProblem = LibraryTexts.NoDepot }));
        await Render(folder, "13-title-downloading", landscape: false, (fakes, harness) => Title(fakes, harness, mixed[0], downloading));
        await Render(folder, "14-title-paused", landscape: false, (fakes, harness) => Title(fakes, harness, orchard, Dl(orchard, InstallStatus.Paused, 0.4)));
        await Render(folder, "15-title-cancel-question", landscape: false, async (fakes, harness) =>
        {
            await Title(fakes, harness, orchard, Dl(orchard, InstallStatus.Paused, 0.4));
            harness.Click(SteamPageKit.Button(harness.Page<SteamTitleDetailsPage>(), "CancelDownload"));
        });
        await Render(folder, "16-title-failed", landscape: false, (fakes, harness) => Title(fakes, harness, beacon, Dl(beacon, InstallStatus.Failed, 0.1) with { Note = DownloadTexts.DamagedData }));
        await Render(folder, "17-title-installed", landscape: false, (fakes, harness) => Title(fakes, harness, harbor));
        await Render(folder, "18-title-update-pending", landscape: false, (fakes, harness) => Title(fakes, harness, mango));
        await Render(folder, "19-title-removal-question", landscape: false, async (fakes, harness) =>
        {
            await Title(fakes, harness, harbor);
            harness.Click(SteamPageKit.Button(harness.Page<SteamTitleDetailsPage>(), "Remove"));
        });

        // Title launch states (M7.2): the five states of steam-classification.md section 11 and the desktop's.
        using var compat = new SteamCompatFiles();
        var cedar = SteamSamples.Installed(Id + 10, "Cedar Test App");
        var dune = SteamSamples.Installed(Id + 11, "Dune Test App");
        var ember = SteamSamples.Installed(Id + 12, "Ember Test App");
        var fjord = SteamSamples.WithState(SteamSamples.Installed(Id + 13, "Fjord Test App"), InstallState.UpdatePending) with { IsUpdatePending = true };
        var glade = SteamSamples.Owned(Id + 14, "Glade Test App", size: 2_300_000_000);
        var heath = SteamSamples.Installed(Id + 15, "Heath Test App");
        await compat.DirectAsync(cedar.AppId);
        await compat.DockAsync(dune.AppId);
        await compat.DirectAsync(fjord.AppId);
        await Render(folder, "35-title-launch-direct", landscape: false, (fakes, harness) => LaunchTitle(fakes, harness, compat, cedar, classifies: true));
        await Render(folder, "36-title-launch-dock", landscape: false, (fakes, harness) => LaunchTitle(fakes, harness, compat, dune, classifies: true));
        await Render(folder, "37-title-launch-not-classified", landscape: false, (fakes, harness) => LaunchTitle(fakes, harness, compat, ember, classifies: true));
        await Render(folder, "38-title-launch-update-pending", landscape: false, (fakes, harness) => LaunchTitle(fakes, harness, compat, fjord, classifies: true));
        await Render(folder, "39-title-launch-not-installed", landscape: false, (fakes, harness) => LaunchTitle(fakes, harness, compat, glade, classifies: true));
        await Render(folder, "40-title-launch-desktop-not-classified", landscape: false, (fakes, harness) => LaunchTitle(fakes, harness, compat, heath, classifies: false));

        // Title launch states of the review (M7.2): a check that runs, a launch that waits for JIT, one that
        // is under way, one that was refused, files that could not be read, and a long list of reasons.
        var ivory = SteamSamples.Installed(Id + 20, "Ivory Test App");
        var jasper = SteamSamples.Installed(Id + 21, "Jasper Test App");
        var kestrel = SteamSamples.Installed(Id + 22, "Kestrel Test App");
        var linden = SteamSamples.Installed(Id + 23, "Linden Test App");
        var marble = SteamSamples.Installed(Id + 24, "Marble Test App");
        var nectar = SteamSamples.Installed(Id + 25, "Nectar Test App");
        foreach (var direct in new[] { ivory, jasper, kestrel, linden, marble })
        {
            await compat.DirectAsync(direct.AppId);
        }

        compat.Bundled(nectar.AppId, CegStatus.Unknown);
        await compat.DeviceAsync(nectar.AppId, steamApi: true, steamStub: true, program: "Launcher.exe");
        await RenderGames(folder, "41-title-launch-checking", landscape: false, async (games, fakes, harness) =>
        {
            await LaunchTitle(fakes, harness, compat, ivory, classifies: true);
            fakes.SteamClassification.SetScanning(ivory.AppId, true);
        });
        await RenderGames(folder, "42-title-launch-needs-jit", landscape: false, async (games, fakes, harness) =>
        {
            games.Fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
            await games.Steam.SetDirectAsync(jasper.AppId, compat.Database, Path.Combine(games.Workspace.Root, "steam-installs", "jasper"));
            await LaunchTitle(fakes, harness, compat, jasper, classifies: true, jitPage: true);
            TapPlay(harness);
            WaitFor(harness, () => games.Controller.Phase == GameLaunchPhase.NeedsJit);
        });
        await RenderGames(folder, "43-title-launch-status", landscape: false, async (games, fakes, harness) =>
        {
            games.Prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await games.Steam.SetDirectAsync(kestrel.AppId, compat.Database, Path.Combine(games.Workspace.Root, "steam-installs", "kestrel"));
            await LaunchTitle(fakes, harness, compat, kestrel, classifies: true);
            TapPlay(harness);
            WaitFor(harness, () => games.Controller.Phase == GameLaunchPhase.Preparing);
        });
        await RenderGames(folder, "44-title-launch-refused", landscape: false, async (games, fakes, harness) =>
        {
            // The memory check refuses a game that does not fit; the decision does not cover it.
            games.Fakes.Host.Budget = new MemoryBudget(
                limitBytes: 900 * FakeRuntimeHost.BytesPerMegabyte,
                availableBytes: 100 * FakeRuntimeHost.BytesPerMegabyte,
                footprintBytes: 800 * FakeRuntimeHost.BytesPerMegabyte,
                gameModeLevelReached: true);
            await compat.Database.Device.UpdateAsync(TitleId.Steam(linden.AppId), entry => entry! with { MemoryEstimateMiB = 4000 }, CancellationToken.None);
            await games.Steam.SetDirectAsync(linden.AppId, compat.Database, Path.Combine(games.Workspace.Root, "steam-installs", "linden"));
            await LaunchTitle(fakes, harness, compat, linden, classifies: true);
            TapPlay(harness);
            WaitFor(harness, () => games.Controller.Phase == GameLaunchPhase.Refused);
        });
        await RenderGames(folder, "45-title-launch-files-unreadable", landscape: false, async (games, fakes, harness) =>
        {
            fakes.SteamClassification.SetLatest(marble.AppId, new SteamScan(marble.AppId, "content", null));
            await LaunchTitle(fakes, harness, compat, marble, classifies: true);
        });
        await RenderGames(folder, "46-title-launch-long-reasons", landscape: false, async (games, fakes, harness) =>
        {
            var finding = new ClassificationFinding(ClassificationMarker.SteamStub, ClassificationReason.UnreadableMainProgram, "Launcher.exe", false);
            fakes.SteamClassification.SetLatest(
                nectar.AppId,
                new SteamScan(nectar.AppId, "content", new ClassificationResult(new DrmClassification { SteamApi = true, SteamStub = true }, [finding], null)));
            await LaunchTitle(fakes, harness, compat, nectar, classifies: true);
        });
        await RenderGames(folder, "47-title-launch-dock", landscape: true, (games, fakes, harness) => LaunchTitle(fakes, harness, compat, dune, classifies: true));

        // Downloads
        var queue = new[]
        {
            downloading,
            Dl(compass, InstallStatus.Queued, 0) with { IsUpdate = true },
            Dl(meadow, InstallStatus.Queued, 0),
            Dl(orchard, InstallStatus.Paused, 0.4),
            Dl(beacon, InstallStatus.Failed, 0.1) with { Note = DownloadTexts.DamagedData },
        };
        await Render(folder, "20-downloads", landscape: false, (fakes, harness) => Downloads(fakes, harness, SteamSamples.State([], queue)));
        await Render(folder, "21-downloads-finishing", landscape: false, (fakes, harness) =>
            Downloads(fakes, harness, SteamSamples.State([], Dl(lantern, InstallStatus.Downloading, 1) with { IsFinishing = true })));
        await Render(folder, "22-downloads-held-by-a-game", landscape: false, (fakes, harness) =>
            Downloads(fakes, harness, SteamSamples.State([], queue[3], queue[1]) with { HoldReason = DownloadTexts.WaitingForGame, RunsInBackground = false }));
        await Render(folder, "23-downloads-empty", landscape: false, (fakes, harness) => Downloads(fakes, harness, SteamSamples.State([])));
        await Render(folder, "24-downloads-cancel-question", landscape: false, async (fakes, harness) =>
        {
            await Downloads(fakes, harness, SteamSamples.State([], queue[3]));
            harness.Click(harness.Page<DownloadsPage>().GetVisualDescendantsOf<Button>().First(button => Equals(button.Content, CommonTexts.Cancel) && button.IsEffectivelyVisible));
        });
        await Render(folder, "25-downloads", landscape: true, (fakes, harness) => Downloads(fakes, harness, SteamSamples.State([], queue)));

        // Sign-in
        await Render(folder, "26-sign-in-start", landscape: false, (fakes, harness) => SignIn(fakes, harness, signingIn: false));
        await Render(folder, "27-sign-in-waiting-for-approval", landscape: false, async (fakes, harness) =>
        {
            await SignIn(fakes, harness, signingIn: true);
            fakes.Steam.LastAttempt!.Show(new SignInProgress(SignInStage.WaitingForApproval));
        });
        await Render(folder, "28-sign-in-code", landscape: false, async (fakes, harness) =>
        {
            await SignIn(fakes, harness, signingIn: true);
            fakes.Steam.LastAttempt!.Show(new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Authenticator));
        });
        await Render(folder, "29-sign-in-wrong-code", landscape: false, async (fakes, harness) =>
        {
            await SignIn(fakes, harness, signingIn: true);
            fakes.Steam.LastAttempt!.Show(new SignInProgress(SignInStage.WaitingForCode, SteamCodeKind.Email, CodeWasWrong: true));
        });
        await Render(folder, "30-sign-in-qr-code", landscape: false, async (fakes, harness) =>
        {
            await SignIn(fakes, harness, signingIn: false);
            harness.Click(SteamPageKit.Button(harness.Page<SignInPage>(), "UseQrCode"));
            fakes.Steam.LastAttempt!.Show(new SignInProgress(SignInStage.ShowingQrCode, QrChallenge: "https://example.invalid/qr/placeholder-challenge-text"));
        });
        await Render(folder, "31-sign-in-error", landscape: false, async (fakes, harness) =>
        {
            await SignIn(fakes, harness, signingIn: true);
            fakes.Steam.LastAttempt!.End(new SignInResult(SignInOutcome.Failed, TimeSpan.FromSeconds(2), TimeSpan.Zero, SignInTexts.WrongPassword));
            SpinWait.SpinUntil(() => { harness.Flush(); return SteamPageKit.IsShown(harness.Page<SignInPage>(), "Form"); }, TimeSpan.FromSeconds(10));
        });

        // Settings
        await Render(folder, "32-settings-signed-in", landscape: false, (fakes, harness) =>
        {
            SteamPageKit.SignIn(fakes);
            harness.OpenSection(ShellSection.Settings);
            return Task.CompletedTask;
        }, signedIn: true);
        await Render(folder, "33-settings-sign-out-question", landscape: false, (fakes, harness) =>
        {
            harness.OpenSection(ShellSection.Settings);
            harness.Click(SteamPageKit.Button(harness.Page<SettingsPage>(), "SignOutOfSteam"));
            return Task.CompletedTask;
        }, signedIn: true);
        await Render(folder, "34-settings-signed-out", landscape: false, (fakes, harness) =>
        {
            harness.OpenSection(ShellSection.Settings);
            return Task.CompletedTask;
        });

        AssertSaved(folder, "*.png");
    }

    // The About section and the open-source licenses screen of S9.0.1 and S9.0.2, over the sample
    // notices of made-up components. Run it on its own to keep its pictures apart from M7.1's.
    [AvaloniaFact]
    public async Task RendersTheAboutAndLicensesPagesToPngFilesWhenAFolderIsNamed()
    {
        if (Folder is not { } folder)
        {
            return;
        }

        CreateFolder(folder);
        await Render(folder, "40-settings-about", landscape: false, static (fakes, harness) =>
        {
            harness.OpenSection(ShellSection.Settings);
            var about = SteamPageKit.Named<StackPanel>(harness.Page<SettingsPage>(), "About");
            about.BringIntoView();
            harness.Settle();
        });
        foreach (var (name, version) in new (string, AppVersion)[]
        {
            ("40-settings-about-ci-build", new AppVersion("0.1.0", "439", "0123456789abcdef0123456789abcdef01234567", RunUrl: "https://github.com/recelilious/Paneport/actions/runs/49514158747")),
            ("40-settings-about-local-build", new AppVersion("0.1.0", "1", "Not recorded: a local build")),
        })
        {
            await Render(folder, name, landscape: false, static (fakes, harness) =>
            {
                harness.OpenSection(ShellSection.Settings);
                harness.Page<SettingsPage>().GetVisualDescendantsOf<ScrollViewer>().First().ScrollToEnd();
                harness.Settle();
                return Task.CompletedTask;
            }, version: version);
        }

        await Render(folder, "41-licenses", landscape: false, static (fakes, harness) =>
            FromSettings(harness, new LicensesViewModel(FakeNoticeSource.Sample(), harness.Shell, fakes.Log)));
        await Render(folder, "41-licenses", landscape: true, static (fakes, harness) =>
            FromSettings(harness, new LicensesViewModel(FakeNoticeSource.Sample(), harness.Shell, fakes.Log)));
        await Render(folder, "42-license-text", landscape: false, static async (fakes, harness) =>
        {
            var notices = FakeNoticeSource.Sample();
            var index = NoticeIndex.Parse(FakeNoticeSource.SampleIndex)!;
            await FromSettings(harness, new LicenseTextViewModel(index.Components[2], notices, fakes.Log));
        });
        await Render(folder, "43-licenses-missing", landscape: false, static (fakes, harness) =>
        {
            var notices = FakeNoticeSource.Sample();
            notices.Remove(NoticeIndex.Path);
            return FromSettings(harness, new LicensesViewModel(notices, harness.Shell, fakes.Log));
        });
        await Render(folder, "44-licenses-placeholder", landscape: false, static (fakes, harness) =>
            FromSettings(harness, new LicensesViewModel(null, harness.Shell, fakes.Log)));

        AssertSaved(folder, "4*.png");
    }

    // The Input check page (input.md section 11): its row in Settings, no controller, and two of them
    // with a keyboard, a mouse and a finger. It has a run of its own for the same reason.
    [AvaloniaFact]
    public async Task RendersTheInputCheckPageToPngFilesWhenAFolderIsNamed()
    {
        if (Folder is not { } folder)
        {
            return;
        }

        CreateFolder(folder);
        await Render(folder, "50-settings-input-check", landscape: false, static (fakes, harness) =>
        {
            harness.OpenSection(ShellSection.Settings);
            SteamPageKit.Named<StackPanel>(harness.Page<SettingsPage>(), "Input").BringIntoView();
            harness.Settle();
        });
        await Render(folder, "51-input-check-no-controller", landscape: false, static (fakes, harness) => InputCheck(fakes, harness, connected: false));
        await Render(folder, "52-input-check", landscape: false, static (fakes, harness) => InputCheck(fakes, harness, connected: true));
        await Render(folder, "52-input-check", landscape: true, static (fakes, harness) => InputCheck(fakes, harness, connected: true));

        AssertSaved(folder, "5*.png");
    }

    // The Settings page further down, the graphics page of a game and the overlay over a running one
    // (S8.5.1). It has a run of its own, as the pages above have.
    [AvaloniaFact]
    public async Task RendersTheSettingsGraphicsAndOverlayToPngFilesWhenAFolderIsNamed()
    {
        if (Folder is not { } folder)
        {
            return;
        }

        CreateFolder(folder);
        await Render(folder, "32a-settings-custom-heat", landscape: false, static (fakes, harness) =>
        {
            harness.OpenSection(ShellSection.Settings);
            harness.Page<SettingsPage>().FindControl<ListBox>("HeatPresetChoice")!.SelectedItem = HeatPresetOption.Find(HeatPreset.Custom);
            harness.Settle();
            SteamPageKit.Named<StackPanel>(harness.Page<SettingsPage>(), "CustomHeat").BringIntoView();
            harness.Settle();
        });
        await Render(folder, "32b-settings-saves", landscape: false, static (fakes, harness) =>
        {
            fakes.SaveExporter = new FakeSaveExporter();
            harness.OpenSection(ShellSection.Settings);
            SteamPageKit.Named<StackPanel>(harness.Page<SettingsPage>(), "Saves").BringIntoView();
            harness.Settle();
        });

        using var compat = new SteamCompatFiles();
        foreach (var (name, end) in new[] { ("60-graphics", false), ("61-graphics-end", true) })
        {
            await Render(folder, name, landscape: false, async (fakes, harness) =>
            {
                await SteamPageKit.PushAsync(
                    harness, new GameGraphicsViewModel(TitleId.Steam(Id), "Lantern Test App", compat.Database, 120, fakes.Log));
                if (end)
                {
                    harness.Page<GameGraphicsPage>().GetVisualDescendantsOf<ScrollViewer>().First().ScrollToEnd();
                    harness.Settle();
                }
            });
        }

        await RenderOverlay(folder, "70-overlay-menu", static (game, overlay, keyboard) => overlay.OpenMenuCommand.Execute(null));
        await RenderOverlay(folder, "71-overlay-hud-limit-by-heat", static (game, overlay, keyboard) =>
        {
            Heat(game, ThermalState.Serious);
            game.Frames.Limit = new FrameLimit(30, 30);
            overlay.ToggleMeasurementCommand.Execute(null);
            overlay.ToggleHudCommand.Execute(null);
            Play(game);
        });
        await RenderOverlay(folder, "72-overlay-menu-while-measuring", static (game, overlay, keyboard) =>
        {
            overlay.ToggleMeasurementCommand.Execute(null);
            overlay.ToggleHudCommand.Execute(null);
            overlay.ToggleGamepadCommand.Execute(null);
            keyboard.Open();
            Play(game);
            overlay.OpenMenuCommand.Execute(null);
        });
        await RenderOverlay(folder, "73-overlay-hud-measured", static (game, overlay, keyboard) =>
        {
            game.Frames.Limit = new FrameLimit(60, 0);
            overlay.ToggleMeasurementCommand.Execute(null);
            Play(game);
            overlay.ToggleMeasurementCommand.Execute(null);
            overlay.ToggleHudCommand.Execute(null);
        });
        await RenderOverlay(folder, "74-overlay-very-hot", static (game, overlay, keyboard) =>
        {
            Heat(game, ThermalState.Critical);
            Play(game);
        });
        await RenderOverlay(folder, "75-overlay-memory-nearly-full", static (game, overlay, keyboard) =>
        {
            game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Critical, 0, 0));
            Play(game);
        });
        await RenderOverlay(folder, "76-overlay-no-picture-yet", static (game, overlay, keyboard) =>
        {
            game.Fakes.Time.Advance(SessionMonitor.PictureWait);
            game.Monitor.Tick();
            game.Monitor.Tick();
        });
        await RenderOverlay(folder, "77-overlay-keyboard-refused", static (game, overlay, keyboard) =>
        {
            keyboard.Open();
            keyboard.Insert("中");
        });

        await RenderOverlay(folder, "78-overlay-hud-interrupted-without-frames", static (game, overlay, keyboard) =>
        {
            overlay.ToggleMeasurementCommand.Execute(null);
            game.Monitor.NotePresence(AppPresence.Inactive);
            game.Monitor.NotePresence(AppPresence.Active);
            overlay.ToggleHudCommand.Execute(null);
        });
        await RenderOverlay(
            folder,
            "79-overlay-hud-own-rate",
            static (game, overlay, keyboard) =>
            {
                overlay.ToggleHudCommand.Execute(null);

                // The game presents at 60 for 62 s: the trial finds it, and the cap of 40 is raised to 60.
                for (var tick = 0; tick < 124; tick++)
                {
                    game.Frames.PresentMany(30, 1000.0 / 60);
                    game.Monitor.Tick();
                }

                game.Frames.Limit = new FrameLimit(60, 60);
                game.Monitor.Tick();
                game.Monitor.Tick();
            },
            static game =>
            {
                game.Session.RefreshRate = 120;
                Heat(game, ThermalState.Serious);
            });
        await RenderOverlay(
            folder,
            "7a-overlay-hud-preset-limit",
            static (game, overlay, keyboard) =>
            {
                overlay.ToggleHudCommand.Execute(null);
                Heat(game, ThermalState.Fair);
                game.Frames.Limit = new FrameLimit(60, 60);
                game.Monitor.Tick();
                game.Monitor.Tick();
            },
            static game => game.Session.RefreshRate = 120);
        await RenderOverlay(
            folder,
            "7b-overlay-hud-memory-not-read",
            static (game, overlay, keyboard) => overlay.ToggleHudCommand.Execute(null),
            static game => game.Fakes.Host.FailReads = true);

        // The messages of the Settings page and of the graphics page.
        await Render(folder, "32c-settings-not-saved", landscape: false, static (fakes, harness) =>
        {
            fakes.UserDefaults.SaveFailure = new IOException("A full disk.");
            harness.OpenSection(ShellSection.Settings);
            harness.Page<SettingsPage>().FindControl<ListBox>("TouchModeChoice")!.SelectedItem = TouchModeOption.Find(TouchMouseMode.Off);
            harness.Settle();
        });
        await Render(folder, "33a-settings-sign-out-failed", landscape: false, static (fakes, harness) =>
        {
            fakes.SteamLibrary.Failure = new InvalidOperationException("A keychain that refuses.");
            harness.OpenSection(ShellSection.Settings);
            harness.Click(SteamPageKit.Button(harness.Page<SettingsPage>(), "SignOutOfSteam"));
            harness.Click(SteamPageKit.Button(harness.Page<SettingsPage>(), "ConfirmSignOut"));
        }, signedIn: true);
        await RenderGames(folder, "62-graphics-not-saved", landscape: false, static async (games, fakes, harness) =>
        {
            var (id, record) = await ImportedAsync(games);

            // A limit that the screen's rate cannot be divided by, and a folder where the store writes its
            // temporary file, so that the next save fails.
            await games.Workspace.Compat.Device.UpdateAsync(
                id, entry => entry! with { Graphics = new GraphicsSettings { FrameRateCap = 50 } }, CancellationToken.None);
            var page = new GameGraphicsViewModel(id, "Orchard Test App", games.Workspace.Compat, 120, fakes.Log);
            await SteamPageKit.PushAsync(harness, page);
            Directory.CreateDirectory(record + ".tmp");
            page.Upscales = !page.Upscales;
            await page.Saved;
            harness.Settle();
        });
        await RenderGames(folder, "63-graphics-record-unreadable", landscape: false, static async (games, fakes, harness) =>
        {
            var (id, record) = await ImportedAsync(games);
            await File.WriteAllTextAsync(record, "not a record");
            await SteamPageKit.PushAsync(harness, new GameGraphicsViewModel(id, "Orchard Test App", games.Workspace.Compat, 120, fakes.Log));
        });

        AssertSaved(folder, "7*.png");
    }

    // An imported program, and the file that keeps its record on the device.
    private static async Task<(TitleId Id, string Record)> ImportedAsync(GameFixture games)
    {
        var id = await games.PlayableAsync();
        var folder = games.Workspace.Storage.PathOf(StorageLayout.Compat);
        return (id, Directory.GetFiles(folder, "local-*.json", SearchOption.AllDirectories).Single());
    }

    private static void Heat(GameFixture game, ThermalState state)
    {
        game.Fakes.Host.Thermal = state;
        game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.ThermalStateChanged, (long)state, 0, 0));
    }

    // Some seconds of a game that draws a frame every 33 ms.
    private static void Play(GameFixture game)
    {
        for (var tick = 0; tick < 8; tick++)
        {
            for (var frame = 0; frame < 15; frame++)
            {
                game.Frames.Present(33);
            }

            game.Fakes.Time.Advance(TimeSpan.FromMilliseconds(500));
            game.Monitor.Tick();
        }
    }

    // The overlay over a running game, held sideways, on a plain background in the game's place.
    private async Task RenderOverlay(string folder, string name, Action<GameFixture, GameOverlayViewModel, GameKeyboard> arrange, Action<GameFixture>? before = null)
    {
        using var game = new GameFixture();
        before?.Invoke(game);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        var router = new GameInputRouter(new GameOverlayKeyboardTests.NoSink(), game.Fakes.Time, static (_, _) => new GameOverlayKeyboardTests.NoTimer())
        {
            IsActive = true,
        };
        var keyboard = new GameKeyboard(router, new FakeKeyboardPanel(), static (_, _) => new GameOverlayKeyboardTests.NoTimer());
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, router, keyboard);
        var view = new GameOverlayView { DataContext = overlay };
        var window = new Window
        {
            Width = SteamPageKit.PhoneHeight,
            Height = SteamPageKit.PhoneWidth,
            Content = new Panel { Children = { new Border { Background = Brushes.DarkSlateGray }, view } },
        };
        window.Show();
        arrange(game, overlay, keyboard);
        settle();

        if (_inspect is not null)
        {
            _inspect(name, window);
        }
        else
        {
            foreach (var (theme, label) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
            {
                window.RequestedThemeVariant = theme;
                settle();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Save(window, window.Width, window.Height, Path.Combine(folder, $"{name}-{label}.png"));
            }
        }

        window.Close();

        void settle()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static async Task InputCheck(FakeServices fakes, ShellHarness harness, bool connected)
    {
        var source = new FakeInputCheckSource();
        var page = new InputCheckViewModel(source, fakes.Log);
        await FromSettings(harness, page);
        source.Answer();
        if (connected)
        {
            var pad = source.PlugIn("Sample controller");
            source.PlugIn(null);
            source.Connect(keyboard: true, mouse: true);
            source.Press(pad, new PadReading { A = true, DPadLeft = true, LeftX = 0.6f, LeftY = 0.7f, LeftTrigger = 1, RightTrigger = 0.4f, View = true });
            source.Router.Key(225, true);
            source.Router.Key(26, true);
            source.Router.MouseMove(-12, 30);
            page.Touch(1, TouchPhase.Began, 0.25, 0.5);
        }

        harness.Settle();
    }

    // Opens a page of the About section from Settings, as its button does.
    private static Task FromSettings(ShellHarness harness, PageViewModel page)
    {
        harness.OpenSection(ShellSection.Settings);
        return SteamPageKit.PushAsync(harness, page);
    }

    // A download of a title, with the title's own size.
    private static SteamDownload Dl(SteamTitle title, InstallStatus status, double progress) =>
        new(title.AppId, title.Name, status)
        {
            TotalBytes = title.Size,
            WrittenBytes = (long)(title.Size!.Value * progress),
            BytesPerSecond = status == InstallStatus.Downloading ? 12_400_000 : 0,
        };

    private static async Task Title(FakeServices fakes, ShellHarness harness, SteamTitle title, params SteamDownload[] downloads)
    {
        SteamPageKit.SignIn(fakes);
        fakes.SteamLibrary.Publish(SteamSamples.State([title], downloads));
        await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(title.AppId, title.Name, fakes.ToSteamLibraryServices()!, fakes.Log));
    }

    // The title page with the classification and the launch flow of a head that starts Steam games, or
    // with neither, as the desktop head has it; with a JIT setup page when the test taps Play for it.
    private static async Task LaunchTitle(
        FakeServices fakes, ShellHarness harness, SteamCompatFiles compat, SteamTitle title, bool classifies, bool jitPage = false)
    {
        fakes.UseSteamClassification = classifies;
        fakes.Compat = compat.Database;
        SteamPageKit.SignIn(fakes);
        fakes.SteamLibrary.Publish(SteamSamples.State([title]));
        await SteamPageKit.PushAsync(
            harness,
            new SteamTitleDetailsViewModel(
                title.AppId,
                title.Name,
                fakes.ToSteamLibraryServices()!,
                fakes.Log,
                jitPage ? harness.Shell : null,
                jitPage ? () => new JitSetupViewModel(fakes.Jit, fakes.Device, fakes.Memory, fakes.Log) : null));
    }

    private static void TapPlay(ShellHarness harness) =>
        SteamPageKit.Tap(harness, SteamPageKit.Button(harness.Page<SteamTitleDetailsPage>(), "Play"));

    // Lets the UI thread run until the state is reached.
    private static void WaitFor(ShellHarness harness, Func<bool> reached) =>
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                harness.Flush();
                return reached();
            },
            TimeSpan.FromSeconds(10)));

    private static async Task Downloads(FakeServices fakes, ShellHarness harness, SteamLibraryState state)
    {
        SteamPageKit.SignIn(fakes);
        fakes.SteamLibrary.Publish(state);
        await SteamPageKit.PushAsync(harness, new DownloadsViewModel(fakes.ToSteamLibraryServices()!, harness.Shell, fakes.Log));
    }

    private static async Task SignIn(FakeServices fakes, ShellHarness harness, bool signingIn)
    {
        await SteamPageKit.PushAsync(harness, new SignInViewModel(fakes.Steam, fakes.Dispatcher, harness.Shell, fakes.Log));
        if (signingIn)
        {
            var page = harness.Page<SignInPage>();
            SteamPageKit.Named<TextBox>(page, "AccountName").Text = "sample-account";
            SteamPageKit.Named<TextBox>(page, "Password").Text = "placeholder";
            harness.Click(SteamPageKit.Button(page, "SignIn"));
        }
    }

    private Task Render(string folder, string name, bool landscape, Action<FakeServices, ShellHarness> arrange, bool signedIn = false) =>
        Render(
            folder,
            name,
            landscape,
            (fakes, harness) =>
            {
                arrange(fakes, harness);
                return Task.CompletedTask;
            },
            signedIn);

    // Shows the shell with a state that the arrangement makes, and saves it in both themes.
    private Task Render(string folder, string name, bool landscape, Func<FakeServices, ShellHarness, Task> arrange, bool signedIn = false, AppVersion? version = null) =>
        RenderGames(folder, name, landscape, (_, fakes, harness) => arrange(fakes, harness), signedIn, version);

    // The same with the game services at hand, whose launch flow has a Steam side.
    private async Task RenderGames(string folder, string name, bool landscape, Func<GameFixture, FakeServices, ShellHarness, Task> arrange, bool signedIn = false, AppVersion? version = null)
    {
        // The game services of a head, so that the Library offers "Add a game".
        using var games = new GameFixture(steamSource: true);
        var fakes = games.Fakes;
        if (version is not null)
        {
            fakes.About = fakes.About with { Version = version };
        }

        fakes.UseSteamLibrary = true;
        fakes.InputCheck = new FakeInputCheckSource();
        if (signedIn)
        {
            SteamPageKit.SignIn(fakes);
        }

        var width = landscape ? SteamPageKit.PhoneHeight : SteamPageKit.PhoneWidth;
        var height = landscape ? SteamPageKit.PhoneWidth : SteamPageKit.PhoneHeight;
        using var harness = SteamPageKit.Show(fakes, width, height);
        harness.Window.Content = null;
        var screen = new Border { Child = harness.View, Padding = landscape ? s_landscapeSafeArea : s_portraitSafeArea };
        screen.Classes.Add("shell");
        harness.Window.Content = screen;
        harness.Settle();

        await arrange(games, fakes, harness);
        harness.Flush();

        if (_inspect is not null)
        {
            _inspect(name, harness.Window);
            return;
        }

        foreach (var (theme, label) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            harness.Window.RequestedThemeVariant = theme;
            harness.Settle();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var suffix = landscape ? "-landscape" : string.Empty;
            Save(harness.Window, width, height, Path.Combine(folder, $"{name}{suffix}-{label}.png"));
        }
    }

    private void CreateFolder(string folder)
    {
        if (_inspect is null)
        {
            Directory.CreateDirectory(folder);
        }
    }

    private void AssertSaved(string folder, string pattern)
    {
        if (_inspect is null)
        {
            Assert.NotEmpty(Directory.EnumerateFiles(folder, pattern));
        }
    }

    private static void Save(Window window, double width, double height, string path)
    {
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)(width * Scale), (int)(height * Scale)),
            new Vector(96 * Scale, 96 * Scale));
        bitmap.Render(window);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Paneport.Core.About;
using Paneport.Core.Library;
using Paneport.Core.Steam;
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

    // The safe areas of an iPhone held upright and on its side.
    private static readonly Thickness s_portraitSafeArea = new(0, 59, 0, 34);
    private static readonly Thickness s_landscapeSafeArea = new(59, 0, 59, 21);

    public static bool IsEnabled => Folder is not null;

    private static string? Folder
    {
        get
        {
            var folder = Environment.GetEnvironmentVariable("PANEPORT_RENDER_DIR");
            return string.IsNullOrWhiteSpace(folder) ? null : folder;
        }
    }

    [AvaloniaFact]
    public async Task RendersThePagesToPngFilesWhenAFolderIsNamed()
    {
        if (Folder is not { } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);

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
            fakes.SteamLibrary.Publish(SteamSamples.State(mixed) with { SyncProblem = "Steam did not answer." });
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
            fakes.SteamLibrary.InstallAnswer = InstallAnswer.Refused("There is not enough space.") with { SpaceNeeded = 10_247_483_648, SpaceFree = 9_100_000_000 };
            await Title(fakes, harness, lantern);
            harness.Click(SteamPageKit.Button(harness.Page<SteamTitleDetailsPage>(), "Install"));
        });
        await Render(folder, "12-title-cannot-install", landscape: false, (fakes, harness) => Title(fakes, harness, lantern with { InstallProblem = "This game has no files for Windows that Paneport can install." }));
        await Render(folder, "13-title-downloading", landscape: false, (fakes, harness) => Title(fakes, harness, mixed[0], downloading));
        await Render(folder, "14-title-paused", landscape: false, (fakes, harness) => Title(fakes, harness, orchard, Dl(orchard, InstallStatus.Paused, 0.4)));
        await Render(folder, "15-title-cancel-question", landscape: false, async (fakes, harness) =>
        {
            await Title(fakes, harness, orchard, Dl(orchard, InstallStatus.Paused, 0.4));
            harness.Click(SteamPageKit.Button(harness.Page<SteamTitleDetailsPage>(), "CancelDownload"));
        });
        await Render(folder, "16-title-failed", landscape: false, (fakes, harness) => Title(fakes, harness, beacon, Dl(beacon, InstallStatus.Failed, 0.1) with { Note = "Steam's servers sent damaged data." }));
        await Render(folder, "17-title-installed", landscape: false, (fakes, harness) => Title(fakes, harness, harbor));
        await Render(folder, "18-title-update-pending", landscape: false, (fakes, harness) => Title(fakes, harness, mango));
        await Render(folder, "19-title-removal-question", landscape: false, async (fakes, harness) =>
        {
            await Title(fakes, harness, harbor);
            harness.Click(SteamPageKit.Button(harness.Page<SteamTitleDetailsPage>(), "Remove"));
        });

        // Downloads
        var queue = new[]
        {
            downloading,
            Dl(compass, InstallStatus.Queued, 0) with { IsUpdate = true },
            Dl(meadow, InstallStatus.Queued, 0),
            Dl(orchard, InstallStatus.Paused, 0.4),
            Dl(beacon, InstallStatus.Failed, 0.1) with { Note = "Steam's servers sent damaged data." },
        };
        await Render(folder, "20-downloads", landscape: false, (fakes, harness) => Downloads(fakes, harness, SteamSamples.State([], queue)));
        await Render(folder, "21-downloads-finishing", landscape: false, (fakes, harness) =>
            Downloads(fakes, harness, SteamSamples.State([], Dl(lantern, InstallStatus.Downloading, 1) with { IsFinishing = true })));
        await Render(folder, "22-downloads-held-by-a-game", landscape: false, (fakes, harness) =>
            Downloads(fakes, harness, SteamSamples.State([], queue[3], queue[1]) with { HoldReason = "Downloads wait while a game is running.", RunsInBackground = false }));
        await Render(folder, "23-downloads-empty", landscape: false, (fakes, harness) => Downloads(fakes, harness, SteamSamples.State([])));
        await Render(folder, "24-downloads-cancel-question", landscape: false, async (fakes, harness) =>
        {
            await Downloads(fakes, harness, SteamSamples.State([], queue[3]));
            harness.Click(harness.Page<DownloadsPage>().GetVisualDescendantsOf<Button>().First(button => Equals(button.Content, "Cancel") && button.IsEffectivelyVisible));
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
            fakes.Steam.LastAttempt!.End(new SignInResult(SignInOutcome.Failed, TimeSpan.FromSeconds(2), TimeSpan.Zero, "The password was not accepted"));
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

        Assert.NotEmpty(Directory.EnumerateFiles(folder, "*.png"));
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

        Directory.CreateDirectory(folder);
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

        Assert.NotEmpty(Directory.EnumerateFiles(folder, "4*.png"));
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

    private static Task Render(string folder, string name, bool landscape, Action<FakeServices, ShellHarness> arrange, bool signedIn = false) =>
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
    private static async Task Render(string folder, string name, bool landscape, Func<FakeServices, ShellHarness, Task> arrange, bool signedIn = false, AppVersion? version = null)
    {
        // The game services of a head, so that the Library offers "Add a game".
        using var games = new GameFixture();
        var fakes = games.Fakes;
        if (version is not null)
        {
            fakes.About = fakes.About with { Version = version };
        }

        fakes.UseSteamLibrary = true;
        if (signedIn)
        {
            SteamPageKit.SignIn(fakes);
        }

        var width = landscape ? SteamPageKit.PhoneHeight : SteamPageKit.PhoneWidth;
        var height = landscape ? SteamPageKit.PhoneWidth : SteamPageKit.PhoneHeight;
        using var harness = SteamPageKit.Show(fakes, width, height);
        harness.Window.Content = null;
        harness.Window.Content = new ScreenView(harness.View) { SafeArea = landscape ? s_landscapeSafeArea : s_portraitSafeArea };
        harness.Settle();

        await arrange(fakes, harness);
        harness.Flush();

        foreach (var (theme, label) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            harness.Window.RequestedThemeVariant = theme;
            harness.Settle();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var suffix = landscape ? "-landscape" : string.Empty;
            Save(harness.Window, width, height, Path.Combine(folder, $"{name}{suffix}-{label}.png"));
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

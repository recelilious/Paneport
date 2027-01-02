// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Tests.Controls;
using Paneport.Core.Tests.Saves;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// The native page of a Steam title (docs/design/native-pages.md section 11), over the page model that keeps
// the rules, the real launch flow and Dock checks, and made-up titles.
public sealed partial class SteamTitlePageTests : IDisposable
{
    [Theory]
    [InlineData("gone", TitleAction.None, "", false)]
    [InlineData("finishing", TitleAction.Finish, "Checking the files", false)]
    [InlineData("queued", TitleAction.ShowDownload, "50%", true)]
    [InlineData("downloading", TitleAction.ShowDownload, "50%", true)]
    [InlineData("updating", TitleAction.ShowDownload, "50%", true)]
    [InlineData("paused", TitleAction.Resume, "Resume", true)]
    [InlineData("failed", TitleAction.Retry, "Try again", true)]
    [InlineData("update failed", TitleAction.Retry, "Try again", true)]
    [InlineData("absent", TitleAction.Download, "Download (5.0 GB)", true)]
    [InlineData("size unknown", TitleAction.Download, "Download", true)]
    [InlineData("not offered", TitleAction.Download, "Download", false)]
    [InlineData("update known", TitleAction.Update, "Update", true)]
    public async Task TheButtonAndItsLineFollowTheDownload(string state, TitleAction action, string text, bool canAct)
    {
        var absent = SteamSamples.Owned(Id, Name, size: 5_000_000_000);
        SteamDownload download(InstallStatus status) => SteamSamples.Download(Id, Name, status);
        var (title, running, line) = state switch
        {
            "gone" => (null, null, TitleTexts.NotInLibrary),
            "finishing" => (absent, download(InstallStatus.Downloading) with { IsFinishing = true }, string.Empty),
            "queued" => (absent, download(InstallStatus.Queued), TitleTexts.Queued),
            "downloading" => (absent, download(InstallStatus.Downloading), DownloadTexts.Downloading),
            "updating" => (Updated, download(InstallStatus.Downloading) with { IsUpdate = true }, ShelfTexts.Updating),
            "paused" => (absent, download(InstallStatus.Paused) with { Note = "A note." },
                TitleTexts.Paused(50) + Environment.NewLine + "A note."),
            "failed" => (absent, download(InstallStatus.Failed), TitleTexts.DownloadFailed),
            "update failed" => (Updated, download(InstallStatus.Failed) with { IsUpdate = true }, TitleTexts.UpdateFailed),
            "absent" => (absent, null, string.Empty),
            "size unknown" => (absent with { Size = null }, null, string.Empty),
            "not offered" => (absent with { Size = null, InstallProblem = "Not offered." }, null, "Not offered."),
            _ => ((SteamTitle?)Updated, (SteamDownload?)null, TitleTexts.UpdateNeeded),
        };
        _fixture.SignedIn();
        _fixture.Library.Publish(SteamSamples.State(title is null ? [] : [title], running is null ? [] : [running]));

        var page = await OpenAsync(starts: false);

        Assert.Equal((action, text, canAct, line), (page.Action, page.ActionText, page.CanAct, page.Line));
        Assert.Equal(state is "finishing", page.IsBusy);
        Assert.Equal(action == TitleAction.ShowDownload ? 0.5 : null, page.Progress);
    }

    // What was written still shows, and the menu keeps both ways to stop.
    [Theory]
    [InlineData(DownloadWait.Connection, false, TitleAction.ShowDownload, "50%", "Connecting to Steam")]
    [InlineData(DownloadWait.NewTry, false, TitleAction.Retry, "Try again", "Not connected to Steam. Check your connection, then try again.")]
    [InlineData(DownloadWait.SignIn, false, TitleAction.SignIn, "Sign in to Steam", "Sign in to Steam again, and the download goes on.")]
    [InlineData(DownloadWait.SignIn, true, TitleAction.SignIn, "Sign in to Steam", "Sign in to Steam again, and the update goes on.")]
    [InlineData(DownloadWait.Wifi, false, TitleAction.ShowDownload, "50%", "Waiting for Wi-Fi")]
    public async Task ADownloadThatWaitsOffersWhatItLacks(
        DownloadWait wait, bool update, TitleAction action, string text, string line)
    {
        foreach (var status in (InstallStatus[])[InstallStatus.Queued, InstallStatus.Downloading])
        {
            var download = SteamSamples.Waiting(SteamSamples.Download(Id, Name, status) with { IsUpdate = update }, wait);
            _fixture.Library.Publish(SteamSamples.State(
                [update ? Updated : SteamSamples.Owned(Id, Name, size: 5_000_000_000)], download));

            var page = await OpenAsync();

            Assert.Equal(
                (action, text, true, line, 0.5),
                (page.Action, page.ActionText, page.CanAct, page.Line, page.Progress));
            Assert.Equal(
                ["Pause", update ? "Cancel update" : "Cancel download"], page.Menu[0].Select(entry => entry.Text));
        }
    }

    // docs/design/native-pages.md section 15.
    [Fact]
    public async Task TheDeveloperModeAddsHowTheTitleStarts()
    {
        await DirectAsync();
        Assert.Empty((await OpenAsync()).Facts);
        _fixture.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };

        var direct = await OpenAsync();
        Assert.Equal(
            [("App ID", Id.ToString(CultureInfo.InvariantCulture)), ("Launch path", "Direct")],
            direct.Facts.Select(fact => (fact.Name, fact.Value)));
        var facts = direct.Facts;
        _fixture.Library.Publish(SteamSamples.State([Updated]));
        _fixture.Dispatcher.RunPending();
        Assert.Equal(TitleAction.Update, direct.Action);
        Assert.Same(facts, direct.Facts);

        await DockAsync();
        var dock = await OpenAsync();
        Assert.Equal(["App ID", "Launch path", "Reasons"], dock.Facts.Select(fact => fact.Name));
        Assert.Equal("Dock", dock.Facts[1].Value);
        Assert.NotEmpty(dock.Facts[2].Detail);
    }

    [Fact]
    public async Task ADirectTitleStartsUnlessTheHeadCannotWhichTheLineSays()
    {
        await DirectAsync();

        var page = await OpenAsync();
        Assert.Equal((TitleAction.Start, true, string.Empty), (page.Action, page.CanAct, page.Line));
        Assert.Equal(("Start " + Name, "Steam · 5.0 GB", true), (page.ActionLabel, page.SourceLine, page.HasSettings));

        var without = await OpenAsync(starts: false);
        Assert.Equal((TitleAction.Start, false, TitleTexts.StartsNoGames), (without.Action, without.CanAct, without.Line));
        Assert.False(without.HasSettings);
    }

    [Theory]
    [InlineData("jit", true, false)]
    [InlineData("live", false, true)]
    public async Task ALaunchShowsOnTheButton(string state, bool canAct, bool busy)
    {
        await DirectAsync();
        var page = await OpenAsync();
        _games.Prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (state == "jit")
        {
            _games.JitOff();
        }

        var launch = page.ActCommand.ExecuteAsync(null);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (_games.Controller.Phase is not (GameLaunchPhase.NeedsJit or GameLaunchPhase.Preparing))
        {
            await Task.Delay(5, timeout.Token);
        }

        _games.Dispatcher.RunPending();
        Assert.Equal(
            (TitleAction.Start, canAct, busy, _games.Controller.Message),
            (page.Action, page.CanAct, page.IsBusy, page.Line));

        _games.Prefixes.Gate.SetResult();
        await launch;
        if (state == "jit")
        {
            _games.JitOn();
            Assert.Equal((TitleAction.Start, true, string.Empty), (page.Action, page.CanAct, page.Line));
        }
    }

    [Fact]
    public async Task ALaunchTakesTheAnswerToAnEarlierRequestAway()
    {
        await _games.Files.DirectAsync(Id);
        await _games.PrepareAsync(Id, new SteamLaunchDecision(SteamLaunchVerdict.UpdatePending, [SteamLaunchReason.UpdatePending]));
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        _fixture.Library.RemoveFailure = new IOException("private");
        var page = await OpenAsync();
        page.Menu.Single().Single().Command.Execute(null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.Question!.Yes).ExecuteAsync(null);
        Assert.Equal(TitleTexts.RemovalFailed, page.Line);

        await page.ActCommand.ExecuteAsync(null);

        Assert.Equal(TitleTexts.NotStarted + Environment.NewLine + LaunchTexts.UpdatePending, page.Line);
    }

    [Fact]
    public async Task AfterARefusedLaunchAndAfterASessionTheLineSaysHowItWent()
    {
        await _games.Files.DirectAsync(Id);
        await _games.PrepareAsync(Id, new SteamLaunchDecision(SteamLaunchVerdict.UpdatePending, [SteamLaunchReason.UpdatePending]));
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var page = await OpenAsync();

        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal((TitleAction.Start, true), (page.Action, page.CanAct));
        Assert.Equal(TitleTexts.NotStarted + Environment.NewLine + LaunchTexts.UpdatePending, page.Line);

        await _games.PrepareDirectAsync(Id);
        await page.ActCommand.ExecuteAsync(null);
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        _games.Dispatcher.RunPending();

        Assert.False(page.CanAct);
        Assert.Equal(_games.Controller.Message + Environment.NewLine + TitleTexts.SessionUsed, page.Line);
    }

    [Fact]
    public async Task ADockTitleAsksForTheSignInThenForSteamsSoftwareAndThenStarts()
    {
        await DockAsync();
        _games.Dock!.Tokens.SignIn = null;
        var page = await OpenAsync();
        Assert.Equal((TitleAction.SignIn, true, DockTexts.NotSignedIn), (page.Action, page.CanAct, page.Line));
        await page.ActCommand.ExecuteAsync(null);
        Assert.IsType<SignInViewModel>(Assert.Single(_fixture.Navigator.Pushed));

        _games.Dock.Tokens.SignIn = new("made-up", new("made-up-token"));
        _games.Dock.PackageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var offered = await OpenAsync();
        Assert.Equal((TitleAction.GetSteamSoftware, "Download (3.1 MB)", true), (offered.Action, offered.ActionText, offered.CanAct));
        Assert.Equal(DockTexts.Offer(FakeDock.PackageSize), offered.Line);

        var download = SoftwareDownloadEnds();
        offered.ActCommand.Execute(null);
        Assert.Equal((TitleAction.GetSteamSoftware, "0%", false), (offered.Action, offered.ActionText, offered.CanAct));
        Assert.Equal((0d, DockTexts.Downloading), (offered.Progress, offered.Line));
        Assert.Equal(CommonTexts.CancelDownload, offered.Menu[0].Single().Text);
        _games.Dock.PackageGate.SetResult();
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);
        _games.Dispatcher.RunPending();

        Assert.Equal((TitleAction.Start, true), (offered.Action, offered.CanAct));
    }

    // The sign-in can go while the page is open, when Steam refuses the saved token at a later logon.
    [Fact]
    public async Task AStartRefusedForALostSignInSaysThatNobodyIsSignedIn()
    {
        await DockAsync();
        _games.Dock!.StorePackage();
        var page = await OpenAsync();
        Assert.Equal((TitleAction.Start, true), (page.Action, page.CanAct));

        _games.Dock.Tokens.SignIn = null;
        await page.ActCommand.ExecuteAsync(null);

        Assert.Equal(
            (TitleAction.SignIn, true, TitleTexts.NotStarted + Environment.NewLine + DockTexts.NotSignedIn),
            (page.Action, page.CanAct, page.Line));
    }

    [Theory]
    [InlineData(false, TitleAction.Update)]
    [InlineData(true, TitleAction.Download)]
    public async Task WhileSteamsSoftwareDownloadsAButtonThatChangedStillWorks(bool removed, TitleAction action)
    {
        await DockAsync();
        _games.Dock!.PackageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = await OpenAsync();
        var download = SoftwareDownloadEnds();
        page.ActCommand.Execute(null);

        _fixture.Publish(SteamSamples.State([removed ? SteamSamples.Owned(Id, Name, size: 5_000_000_000) : Updated]));

        Assert.True(_games.Dock.Services.Download.IsRunning);
        Assert.Equal((action, true, true), (page.Action, page.CanAct, page.ActCommand.CanExecute(null)));
        page.ActCommand.Execute(null);
        Assert.Contains($"install {Id}", _fixture.Library.Calls);

        _games.Dock.PackageGate.SetResult();
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);
    }

    [Fact]
    public async Task WhileACheckRunsAnUpdateThatBecomesKnownCanBeTapped()
    {
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var page = await OpenAsync();
        await page.OpenCheck;
        var check = _classification.Hold();
        page.ActCommand.Execute(null);

        _fixture.Publish(SteamSamples.State([Updated]));

        Assert.Equal((TitleAction.Update, true, true), (page.Action, page.CanAct, page.ActCommand.CanExecute(null)));
        page.ActCommand.Execute(null);
        Assert.Contains($"install {Id}", _fixture.Library.Calls);
    }

    // A tap on Start on the shelf waits for the open check, so the check for the line belongs to it.
    [Fact]
    public async Task TheOpenCheckLastsAsLongAsTheCheckForTheLine()
    {
        _games.Files.Bundled(Id, CegStatus.Unknown, program: null);
        await _games.Files.DeviceAsync(Id, steamApi: true, steamStub: false);
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var check = _classification.Hold();

        var page = await OpenAsync(starts: false);

        Assert.False(page.OpenCheck.IsCompleted);
        check.SetResult();
        await page.OpenCheck;
        Assert.Equal([Id], _classification.Calls);
    }

    [Fact]
    public async Task TheDownloadOfSteamsSoftwareTakesTheAnswerToAnEarlierRequestAway()
    {
        await DockAsync();
        _games.Dock!.PackageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _games.Dock.Failures["Package"] = new ClientPackageNotServedException();
        _fixture.Library.RemoveFailure = new IOException("private");
        var page = await OpenAsync();
        page.Menu[^1].Single().Command.Execute(null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.Question!.Yes).ExecuteAsync(null);
        Assert.Equal((TitleAction.GetSteamSoftware, TitleTexts.RemovalFailed), (page.Action, page.Line));

        var download = SoftwareDownloadEnds();
        page.ActCommand.Execute(null);
        Assert.Equal(DockTexts.Downloading, page.Line);

        _games.Dock.PackageGate.SetResult();
        await download.WaitAsync(TimeSpan.FromSeconds(10), Token);
        _games.Dispatcher.RunPending();

        Assert.Equal(DockTexts.NoLongerServed, page.Line);
    }

    [Theory]
    [InlineData(InstallStatus.Downloading)]
    [InlineData(InstallStatus.Paused)]
    [InlineData(InstallStatus.Failed)]
    public async Task TheGreyLineKeepsTheGamesSizeWhileAnUpdateIsUnfinished(InstallStatus status)
    {
        var update = SteamSamples.Download(Id, Name, status) with { IsUpdate = true, TotalBytes = 300_000_000 };
        _fixture.Library.Publish(SteamSamples.State([Updated], update));

        var page = await OpenAsync(starts: false);

        Assert.Equal("Steam · 5.0 GB", page.SourceLine);
    }

    [Fact]
    public async Task TheGreyLineOfAFirstDownloadShowsWhatItDownloads()
    {
        _fixture.Library.Publish(SteamSamples.State(
            [SteamSamples.Owned(Id, Name, size: 5_000_000_000)],
            SteamSamples.Download(Id, Name, InstallStatus.Downloading)));

        var page = await OpenAsync(starts: false);

        Assert.Equal("Steam · 8.1 GB", page.SourceLine);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnderCheckAgainTheLineSaysWhyACheckCameToNothing(bool entryRejected)
    {
        var drm = new DrmClassification { SteamApi = false, SteamStub = false };
        _classification.SetLatest(Id, entryRejected
            ? new SteamScan(Id, "content", new ClassificationResult(drm, [], null)) { DeviceEntryRejected = true }
            : new SteamScan(Id, "content", null));
        _fixture.Library.Publish(SteamSamples.State([Installed]));

        var page = await OpenAsync();
        await page.OpenCheck;

        var why = entryRejected ? LaunchTexts.DeviceEntryRejected : LaunchTexts.FilesUnreadable;
        Assert.Equal((TitleAction.CheckAgain, true, why), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public async Task WithAClassifierThatDidNotStartTheLineUnderTheGreyStartSaysWhatHelps()
    {
        _fixture.Library.Publish(SteamSamples.State([Installed]));

        var page = await OpenAsync(classifierFailed: true);

        Assert.Equal((TitleAction.Start, false, TitleTexts.ClassifierFailed), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public async Task WhileAnotherGameIsStartingTheLineUnderStartSaysSo()
    {
        const uint Other = Id + 1;
        await DirectAsync();
        await _games.Files.DirectAsync(Other);
        await _games.PrepareDirectAsync(Other);
        _games.Prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = _games.Controller.LaunchAsync(TitleId.Steam(Other), Token);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (_games.Controller.Phase != GameLaunchPhase.Preparing)
        {
            await Task.Delay(5, timeout.Token);
        }

        var page = await OpenAsync();

        Assert.Equal(
            (TitleAction.Start, false, TitlePageTexts.AnotherIsStarting), (page.Action, page.CanAct, page.Line));

        _games.Prefixes.Gate.SetResult();
        await launch;
        _games.Dispatcher.RunPending();

        Assert.Equal((TitleAction.Start, false, TitleTexts.SessionUsed), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public async Task WhileWhatDockNeedsIsReadThePageSaysThatItChecks()
    {
        await DockAsync();
        _games.Dock!.Tokens.ReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var page = await OpenAsync();

        Assert.Equal((TitleAction.Start, false, true, TitleTexts.Checking), (page.Action, page.CanAct, page.IsBusy, page.Line));
    }

    [Fact]
    public async Task TheAnswerToARequestTakesThePlaceOfTheLine()
    {
        _fixture.Library.Publish(SteamSamples.State([SteamSamples.Owned(Id, Name, size: 5_000_000_000)]));
        _fixture.Library.InstallAnswer = InstallAnswer.Refused("Not enough.");
        var page = await OpenAsync(starts: false);

        await page.ActCommand.ExecuteAsync(null);

        Assert.Equal("Not enough.", page.Line);
        Assert.Equal([$"install {Id}"], _fixture.Library.Calls);
    }

    // The download may be started elsewhere, such as on the Downloads tab.
    [Theory]
    [InlineData("running")]
    [InlineData("waits for Wi-Fi")]
    [InlineData("failed")]
    public async Task ARefusedRequestNoLongerStandsOverADownloadThatChanged(string later)
    {
        var title = SteamSamples.Owned(Id, Name, size: 5_000_000_000);
        var paused = SteamSamples.Download(Id, Name, InstallStatus.Paused);
        _fixture.SignedIn();
        _fixture.Library.Publish(SteamSamples.State([title], paused));
        _fixture.Library.InstallAnswer = InstallAnswer.Refused("Not enough.");
        var page = await OpenAsync(starts: false);

        await page.ActCommand.ExecuteAsync(null);
        _fixture.Publish(SteamSamples.State([title], paused));
        Assert.Equal((TitleAction.Resume, "Not enough."), (page.Action, page.Line));

        var (download, action, line) = later switch
        {
            "running" => (SteamSamples.Download(Id, Name, InstallStatus.Downloading),
                TitleAction.ShowDownload, DownloadTexts.Downloading),
            "waits for Wi-Fi" => (
                SteamSamples.Waiting(SteamSamples.Download(Id, Name, InstallStatus.Queued), DownloadWait.Wifi),
                TitleAction.ShowDownload, "Waiting for Wi-Fi"),
            _ => (SteamSamples.Download(Id, Name, InstallStatus.Failed), TitleAction.Retry, TitleTexts.DownloadFailed),
        };
        _fixture.Publish(SteamSamples.State([title], download));

        Assert.Equal((action, line), (page.Action, page.Line));
    }

    // The first entry pauses, and the second one cancels: nothing was written, so it does not ask.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task APauseOrACancelThatWorksTakesTheAnswerToAFailedOneAway(int entry)
    {
        _fixture.Library.Publish(SteamSamples.State(
            [SteamSamples.Owned(Id, Name)],
            SteamSamples.Download(Id, Name, InstallStatus.Downloading) with { WrittenBytes = 0 }));
        var page = await OpenAsync(starts: false);
        var command = page.Menu[0][entry].Command;

        _fixture.Library.Failure = new InvalidOperationException("private");
        command.Execute(null);
        Assert.Equal(SteamTitleTexts.DidNotWork, page.Line);

        _fixture.Library.Failure = null;
        command.Execute(null);
        Assert.Equal(DownloadTexts.Downloading, page.Line);
    }

    [Fact]
    public async Task APageChecksATitleThatWasNeverCheckedByItselfAndOnlyOnce()
    {
        _fixture.Library.Publish(SteamSamples.State([Installed]));

        var page = await OpenAsync();
        await page.OpenCheck;
        await page.LoadAsync(Token);

        Assert.Equal([Id], _classification.Calls);
        Assert.Equal((TitleAction.CheckAgain, true, TitleTexts.FilesNotFound), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public async Task APageDoesNotCheckATitleThatIsChecked()
    {
        await DirectAsync();

        var page = await OpenAsync();
        await page.OpenCheck;

        Assert.Empty(_classification.Calls);
    }

    // The player tapped Start on the shelf, which opens the page of the title.
    [Theory]
    [InlineData("stays", true)]
    [InlineData("leaves", false)]
    [InlineData("comes back", false)]
    [InlineData("is asked", false)]
    [InlineData("was asked", false)]
    [InlineData("is elsewhere", false)]
    public async Task AStartOnTheShelfWaitsForTheCheckAndIsGivenUpByAnythingElse(string player, bool starts)
    {
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        _classification.OnClassify = async _ =>
        {
            await _games.Files.DirectAsync(Id);
            await _games.PrepareDirectAsync(Id);
        };
        var check = _classification.Hold();
        var page = await OpenAsync(mayStart: () => player != "is elsewhere");
        Assert.True(page.IsBusy);
        Assert.Empty(_games.Session.Calls);

        switch (player)
        {
            case "leaves":
                page.NotifyHidden();
                break;
            case "comes back":
                page.NotifyHidden();
                page.NotifyShown();
                break;
            case "is asked":
                page.Menu[^1].Single().Command.Execute(null);
                Assert.NotNull(page.Question);
                break;
            case "was asked":
                page.Menu[^1].Single().Command.Execute(null);
                page.Question!.No.Execute(null);
                Assert.Null(page.Question);
                break;
            default:
                break;
        }

        check.SetResult();
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(starts ? GameLaunchPhase.Running : GameLaunchPhase.Idle, _games.Controller.Phase);
    }

    [Fact]
    public async Task AStartOnTheShelfWaitsForACheckThatRunsAlready()
    {
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        _classification.SetScanning(Id, true);
        var page = await OpenAsync(mayStart: () => true);
        Assert.True(page.IsBusy);
        Assert.Empty(_classification.Calls);

        // As the classifier ends a check: its result is there first, and the page reads the entries again.
        await DirectAsync();
        _classification.SetLatest(Id, new SteamScan(Id, "content", new ClassificationResult(
            new DrmClassification { SteamApi = false, SteamStub = false }, [], null)));
        _classification.SetScanning(Id, false);
        _classification.Raise(Id);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!page.StartFromTheShelf.IsCompleted)
        {
            _fixture.Dispatcher.RunPending();
            await Task.Delay(5, timeout.Token);
        }

        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
    }

    [Fact]
    public async Task AStartOnTheShelfOfATitleThatCannotStartOnlyShowsWhy()
    {
        await DockAsync();

        var page = await OpenAsync(mayStart: () => true);
        await page.StartFromTheShelf;

        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
        Assert.NotEqual(TitleAction.Start, page.Action);
    }

    [Theory]
    [InlineData("downloading", "Pause, Cancel download!")]
    [InlineData("paused update", "Cancel update!|Remove from this iPhone!")]
    [InlineData("installed", "Remove from this iPhone!")]
    public async Task TheMenuHoldsWhatIsNeededRarely(string state, string entries)
    {
        var (title, download) = state switch
        {
            "downloading" => (SteamSamples.Owned(Id, Name), SteamSamples.Download(Id, Name, InstallStatus.Downloading)),
            "paused update" => (Updated, SteamSamples.Download(Id, Name, InstallStatus.Paused) with { IsUpdate = true }),
            _ => (Installed, null),
        };
        _fixture.Library.Publish(SteamSamples.State([title], download is null ? [] : [download]));

        var page = await OpenAsync(starts: false);

        Assert.Equal(
            entries,
            string.Join('|', page.Menu.Select(section =>
                string.Join(", ", section.Select(entry => entry.Text + (entry.IsDestructive ? "!" : string.Empty))))));
    }

    [Theory]
    [InlineData(false, "Cancel this download?", "Cancel download", "The 4.0 GB that was written is deleted.")]
    [InlineData(true, "Cancel this update?", "Cancel update", "The 4.0 GB that was written is deleted. The installed game stays.")]
    public async Task CancellingAsksFirstAndTheQuestionStaysWhileTheDownloadGoesOn(
        bool update, string heading, string yes, string text)
    {
        var title = update ? Updated : SteamSamples.Owned(Id, Name);
        var download = SteamSamples.Download(Id, Name, InstallStatus.Downloading) with
        {
            IsUpdate = update,
            WrittenBytes = 4_000_000_000,
        };
        _fixture.Library.Publish(SteamSamples.State([title], download));
        var page = await OpenAsync(starts: false);
        var menu = page.Menu;

        menu[0].Single(entry => entry.Text == yes).Command.Execute(null);
        var question = page.Question!;
        _fixture.Publish(SteamSamples.State([title], download with { WrittenBytes = 5_000_000_000 }));

        Assert.Equal((heading, text, yes, "Keep downloading", true),
            (question.Title, question.Text, question.YesText, question.NoText, question.IsDestructive));
        Assert.Same(question, page.Question);
        Assert.Same(menu, page.Menu);

        question.Yes.Execute(null);
        Assert.Null(page.Question);
        Assert.Equal([$"cancel {Id}"], _fixture.Library.Calls);
    }

    [Fact]
    public async Task RemovingAsksFirstAndANoChangesNothing()
    {
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var page = await OpenAsync(starts: false);

        page.Menu[^1].Single().Command.Execute(null);
        Assert.Equal((TitlePageTexts.RemoveQuestion(Name), "Remove", true),
            (page.Question!.Title, page.Question.YesText, page.Question.IsDestructive));
        page.Question.No.Execute(null);
        Assert.Null(page.Question);
        Assert.Empty(_fixture.Library.Calls);

        page.Menu[^1].Single().Command.Execute(null);
        Assert.Null(page.Question!.OtherText);
        page.Question.Yes.Execute(null);
        Assert.Null(page.Question);
        Assert.Equal([$"remove {Id}"], _fixture.Library.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WindowsFilesOfItsOwnStayOrGoAsTheAnswerSays(bool filesGoToo)
    {
        var id = TitleId.Steam(Id);
        var save = _games.AddOwnFiles(id);
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var page = await OpenAsync();
        await page.OpenCheck;
        page.Menu[^1].Single().Command.Execute(null);
        var question = page.Question!;
        Assert.Equal(
            ($"{TitlePageTexts.RemoveExplainedWithOwnFiles} {TitlePageTexts.NothingComesBack}", TitlePageTexts.RemoveOnlyGame, TitlePageTexts.RemoveWindowsFilesToo, true),
            (question.Text, question.OtherText, question.YesText, question.IsDestructive));

        await RunAsync(filesGoToo ? question.Yes : question.Other!);

        Assert.Equal([$"remove {Id}"], _fixture.Library.Calls);
        Assert.Equal(!filesGoToo, File.Exists(save));
        Assert.False(_games.Controller.IsRemovingWindowsFiles(id));
        Assert.False(page.IsBusy);

        // The entry stays, and says where the title's saves were, so that no later look moves it to
        // the shared files.
        var entry = (await _games.Workspace.Device.LoadAsync(id, Token)).Entry;
        Assert.Equal(filesGoToo ? PrefixMode.Isolated : null, entry?.Prefix);
    }

    [Fact]
    public async Task WindowsFilesThatCannotBeSetAsideKeepTheTitleAndThePageSaysSo()
    {
        var save = _games.AddOwnFiles(TitleId.Steam(Id));
        _games.Prefixes.Files = _games.Remover(new WatchedPrefixFiles(failMove: 1));
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var page = await OpenAsync();
        await page.OpenCheck;
        page.Menu[^1].Single().Command.Execute(null);

        await RunAsync(page.Question!.Yes);

        Assert.Empty(_fixture.Library.Calls);
        Assert.True(File.Exists(save));
        Assert.Equal((TitleTexts.RemovalFailed, false), (page.Line, page.IsBusy));
        Assert.NotEmpty(page.Menu);
    }

    [Fact]
    public async Task WhileTheWindowsFilesOfASteamTitleGoThePageOffersNothing()
    {
        var id = TitleId.Steam(Id);
        _games.AddOwnFiles(id);
        await DirectAsync();
        var page = await OpenAsync();
        Assert.True(page.CanAct);
        page.Menu[^1].Single().Command.Execute(null);
        _games.Prefixes.DeletionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var removal = RunAsync(page.Question!.Yes);

        Assert.Equal((true, false, TitleTexts.Removing), (page.IsBusy, page.CanAct, page.Line));
        Assert.Empty(page.Menu);
        Assert.True(_games.Controller.IsRemovingWindowsFiles(id));
        var start = _games.Controller.LaunchAsync(id, Token);
        Assert.Equal((GameLaunchPhase.Idle, true), (_games.Controller.Phase, start.IsCompleted));
        Assert.Empty(_fixture.Library.Calls);

        // The player went back and opened the title again.
        var later = await OpenAsync();
        Assert.Equal((true, false, TitleTexts.Removing), (later.IsBusy, later.CanAct, later.Line));
        Assert.Empty(later.Menu);

        _games.Prefixes.DeletionGate.SetResult();
        await removal;

        Assert.Equal([$"remove {Id}"], _fixture.Library.Calls);
        Assert.False(_games.Controller.IsRemovingWindowsFiles(id));
        Assert.Equal((false, false), (page.IsBusy, later.IsBusy));
    }

    [Fact]
    public async Task WhileFilesAreExportedTheWindowsFilesOfASteamTitleStay()
    {
        var save = _games.AddOwnFiles(TitleId.Steam(Id));
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        var page = await OpenAsync();
        await page.OpenCheck;
        page.Menu[^1].Single().Command.Execute(null);
        using (await _games.FileGate.ReadAsync(Token))
        {
            await RunAsync(page.Question!.Yes);
        }

        Assert.Equal((TitleTexts.FilesAreRead, false), (page.Line, page.IsBusy));
        Assert.Empty(_fixture.Library.Calls);
        Assert.True(File.Exists(save));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASteamTitleThatStaysWithoutItsWindowsFilesSaysThatTheyAreGone(bool fileFailure)
    {
        var save = _games.AddOwnFiles(TitleId.Steam(Id));
        _fixture.Library.Publish(SteamSamples.State([Installed]));
        _fixture.Library.RemoveFailure = fileFailure ? new IOException("private") : new InvalidOperationException("private");
        var page = await OpenAsync();
        await page.OpenCheck;
        page.Menu[^1].Single().Command.Execute(null);

        await RunAsync(page.Question!.Yes);

        Assert.False(File.Exists(save));
        Assert.Equal((TitleTexts.OnlyWindowsFilesRemoved, false), (page.Line, page.IsBusy));
    }

    // They apply again once the title is downloaded again (C-0008 section 7), so the question does not name them.
    [Fact]
    public async Task ARemovalLeavesTheTitlesControlPresets()
    {
        await DirectAsync();
        var preset = new OwnPreset(ControlPresetNames.NewOwn(), TitleId.Steam(Id), TestPresets.Orchard);
        await _games.Workspace.Presets.SaveAsync(preset, Token);
        var page = await OpenAsync();

        page.Menu[^1].Single().Command.Execute(null);

        Assert.Equal(TitlePageTexts.RemoveExplained, page.Question!.Text);
        page.Question.Yes.Execute(null);
        Assert.Equal([$"remove {Id}"], _fixture.Library.Calls);
        Assert.NotNull(await _games.Workspace.Presets.FindAsync(preset.Id, TitleId.Steam(Id), Token));
    }

    // It stays until the player takes it back (C-0008 section 5).
    [Fact]
    public async Task ARemovalLeavesTheChoiceToStartWithoutSteam()
    {
        await DirectAsync();
        await _games.Files.Database.ChooseWithoutSteamAsync(TitleId.Steam(Id), chosen: true, Token);
        var page = await OpenAsync();

        page.Menu[^1].Single().Command.Execute(null);
        page.Question!.Yes.Execute(null);

        Assert.Equal([$"remove {Id}"], _fixture.Library.Calls);
        Assert.True((await _games.Files.Database.Device.LoadAsync(TitleId.Steam(Id), Token)).Entry!.WithoutSteam);
    }

    [Fact]
    public async Task APageFollowsATitleThatIsUpdatedOrRemovedWhileItIsOpen()
    {
        await DirectAsync();
        var page = await OpenAsync();

        _fixture.Publish(SteamSamples.State([Updated]));
        Assert.Equal(TitleAction.Update, page.Action);

        _fixture.Publish(SteamSamples.State([SteamSamples.Owned(Id, Name, size: 5_000_000_000)]));
        Assert.Equal((TitleAction.Download, false, 0), (page.Action, page.HasSettings, page.Menu.Count));
        Assert.Empty(_fixture.Navigator.Left);
    }

    [Fact]
    public async Task ATapOnThePercentageShowsTheDownloads()
    {
        _fixture.Library.Publish(SteamSamples.State(
            [SteamSamples.Owned(Id, Name)], SteamSamples.Download(Id, Name, InstallStatus.Downloading)));
        var page = await OpenAsync(starts: false);

        await page.ActCommand.ExecuteAsync(null);

        Assert.Equal(1, _downloadsShown);
        Assert.Equal(TitlePageTexts.PercentOpensDownloads(50), page.ActionLabel);
    }
}

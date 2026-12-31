// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.2.4: the launch state on the page of a Steam title (docs/design/steam-classification.md sections
// 8 and 11): the text and reasons of each verdict, the buttons that fit it, the check that runs again
// on demand, and the following of the classifier's word while the page is shown.
public sealed class SteamTitleLaunchTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;

    private readonly SteamCompatFiles _files = new();
    private readonly SteamPageFixture _fixture = new();
    private readonly FakeSteamClassification _classification = new();

    public void Dispose() => _files.Dispose();

    private static SteamTitle Installed => SteamSamples.Installed(Id, "Lantern Test App");

    private SteamLibraryServices Services(bool classifies = true) =>
        new(_fixture.Library, _fixture.Dispatcher, _files.Database, _fixture.Time)
        {
            Classification = classifies ? _classification : null,
        };

    private async Task<SteamTitleDetailsViewModel> OpenAsync(SteamTitle title, bool classifies = true)
    {
        _fixture.Library.Publish(SteamSamples.State([title]));
        return await _fixture.ShowAsync(new SteamTitleDetailsViewModel(Id, title.Name, Services(classifies), _fixture.Fakes.Log));
    }

    private static string[] Lines(SteamTitleDetailsViewModel page) =>
        page.LaunchReasons.Length == 0 ? [] : page.LaunchReasons.Split(Environment.NewLine);

    [Fact]
    public async Task ADirectTitleSaysItStartsDirectlyWithNoReasons()
    {
        await _files.DirectAsync(Id);

        var page = await OpenAsync(Installed);

        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        Assert.Equal(SteamLaunchVerdict.Direct, page.Decision!.Verdict);
        Assert.Equal(SteamTitleDetailsViewModel.StartsNoGames, page.LaunchReasons);
        Assert.False(page.CanLaunch);
        Assert.False(page.CanCheckAgain);
    }

    [Fact]
    public async Task ADockTitleListsTheDecisionsLinesWithoutTheOneTheHeadlineSays()
    {
        await _files.DockAsync(Id);

        var page = await OpenAsync(Installed);

        Assert.Equal(SteamTitleDetailsViewModel.NeedsDock, page.LaunchText);
        Assert.Equal(
            [
                SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound),
                SteamLaunchDecision.TextOf(SteamLaunchReason.CegUnknown),
            ],
            Lines(page));
        Assert.DoesNotContain(
            SteamLaunchDecision.TextOf(SteamLaunchReason.NeedsDockPath),
            page.LaunchReasons,
            StringComparison.Ordinal);
        Assert.False(page.CanLaunch || page.CanCheckAgain);
    }

    [Fact]
    public async Task ATitleWithNoClassificationIsNotClassifiedYetAndOffersCheckAgain()
    {
        var page = await OpenAsync(Installed);

        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
        Assert.Empty(Lines(page));
        Assert.True(page.CanCheckAgain);
        Assert.False(page.CanLaunch);
    }

    [Fact]
    public async Task ANotInstalledTitleAndOneWithAnUpdatePendingGiveNoLaunchText()
    {
        var notInstalled = await OpenAsync(SteamSamples.Owned(Id, "Lantern Test App"));

        Assert.Equal(string.Empty, notInstalled.LaunchText);
        Assert.Equal(string.Empty, notInstalled.LaunchReasons);
        Assert.False(notInstalled.CanLaunch || notInstalled.CanCheckAgain);

        var pending = await OpenAsync(SteamSamples.WithState(Installed, InstallState.UpdatePending) with { IsUpdatePending = true });

        Assert.Equal(string.Empty, pending.LaunchText);
        Assert.Equal(SteamTitleDetailsViewModel.UpdateNeeded, pending.UpdateText);
        Assert.False(pending.CanLaunch || pending.CanCheckAgain);
    }

    [Fact]
    public async Task WithoutAClassificationANotClassifiedTitleSaysSoAndOffersNoButton()
    {
        var page = await OpenAsync(Installed, classifies: false);

        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
        Assert.Equal([SteamTitleDetailsViewModel.DoesNotClassify], Lines(page));
        Assert.False(page.CanCheckAgain);
        Assert.False(page.CanLaunch);
    }

    [Fact]
    public async Task WithoutAClassificationEvenAReviewedDirectTitleHasNoPlayButton()
    {
        await _files.DirectAsync(Id);

        var page = await OpenAsync(Installed, classifies: false);

        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        Assert.Equal([SteamTitleDetailsViewModel.DoesNotClassify], Lines(page));
        Assert.False(page.CanLaunch);
    }

    [Fact]
    public async Task CheckAgainScansOnceShowsCheckingMeanwhileAndThenTheNewDecision()
    {
        var page = await OpenAsync(Installed);
        var hold = _classification.Hold();
        _classification.OnClassify = async _ => await _files.DockAsync(Id);

        var running = page.CheckAgainCommand.ExecuteAsync(null);
        await _classification.Entered.Task;

        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.True(page.IsChecking);
        Assert.False(page.CanCheckAgain);

        hold.SetResult();
        await running;

        Assert.Equal([Id], _classification.Calls);
        Assert.False(page.IsChecking);
        Assert.Equal(SteamTitleDetailsViewModel.NeedsDock, page.LaunchText);
        Assert.Equal(2, Lines(page).Length);
        Assert.False(page.CanCheckAgain);
    }

    [Fact]
    public async Task ACheckThatFailsShowsAShortTextAndLogsTheTypeOnly()
    {
        var page = await OpenAsync(Installed);
        _classification.Failure = new InvalidOperationException("detail that must not show");

        await page.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal("That did not work. Try again.", page.AnswerText);
        Assert.False(page.IsChecking);
        Assert.True(page.CanCheckAgain);
        Assert.DoesNotContain(_fixture.Fakes.Log.Lines, line => line.Message.Contains("detail that must not show", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AClassifiedEventOfThisTitleOffTheUiThreadUpdatesThePage()
    {
        var page = await OpenAsync(Installed);
        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
        await _files.DockAsync(Id);

        _classification.RaiseOffThread(Id);

        // Nothing changed before the UI thread ran what was queued.
        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
        await RunUntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.NeedsDock);
    }

    [Fact]
    public async Task AClassifiedEventOfAnotherTitleDoesNotReloadThePage()
    {
        var page = await OpenAsync(Installed);
        await _files.DockAsync(Id);
        var reads = _classification.Reads;

        _classification.RaiseOffThread(Id + 1);
        _fixture.Dispatcher.RunPending();

        Assert.Equal(0, _fixture.Dispatcher.Pending);
        Assert.Equal(reads, _classification.Reads);
        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);
    }

    [Fact]
    public async Task ThePageListensToTheClassifierOnlyWhileItIsShown()
    {
        var page = await OpenAsync(Installed);
        Assert.Equal(1, _classification.Subscribers);

        page.NotifyHidden();
        Assert.Equal(0, _classification.Subscribers);

        await _files.DockAsync(Id);
        _classification.RaiseOffThread(Id);
        _fixture.Dispatcher.RunPending();
        Assert.Equal(SteamTitleDetailsViewModel.NotClassifiedYet, page.LaunchText);

        page.NotifyShown();
        Assert.Equal(1, _classification.Subscribers);
    }

    [Fact]
    public async Task ThePageHasTheFilesCheckedOnceBeforeItSaysWhyATitleCannotStart()
    {
        await NoProgramAsync();
        var hold = _classification.Hold();

        var page = await OpenAsync(Installed);
        await _classification.Entered.Task;

        Assert.Equal(SteamTitleDetailsViewModel.Checking, page.LaunchText);
        Assert.True(page.IsChecking);
        hold.SetResult();
        await page.LineCheck;
        Assert.Equal(LaunchTexts.NoKnownProgram, page.LaunchText);

        // Once for a page, also when the library tells more.
        _fixture.Publish(SteamSamples.State([Installed with { Size = 1 }]));
        page.NotifyHidden();
        page.NotifyShown();
        await page.LineCheck;
        Assert.Equal([Id], _classification.Calls);
    }

    [Fact]
    public async Task ACheckForTheLineThatTheUserLeftRunsAgain()
    {
        await NoProgramAsync();
        var hold = _classification.Hold();
        var page = await OpenAsync(Installed);
        await _classification.Entered.Task;

        page.NotifyHidden();
        await page.LineCheck;
        page.NotifyShown();
        await page.ShownRead.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        hold.SetResult();
        await page.LineCheck;

        Assert.Equal([Id, Id], _classification.Calls);
        Assert.Equal(LaunchTexts.NoKnownProgram, page.LaunchText);
    }

    [Fact]
    public async Task ATitleThatThisRunHasScannedIsNotCheckedAgainForItsLine()
    {
        await NoProgramAsync();
        var drm = new DrmClassification { SteamApi = false, SteamStub = false };
        _classification.SetLatest(
            Id, new SteamScan(Id, "content", new ClassificationResult(drm, [], null)) { Programs = ["Tool.exe"] });

        var page = await OpenAsync(Installed);
        await page.LineCheck;

        Assert.Empty(_classification.Calls);
        Assert.Equal(TitlePageTexts.ChooseProgramBelow, page.LaunchText);
    }

    // A download of an older Paneport kept nothing of Steam's: without a program of a reviewed entry
    // none is known, and the page says so as for any other title.
    [Fact]
    public async Task ADownloadThatKeptNothingOfSteamsHasNoLineOfItsOwn()
    {
        await _files.DeviceAsync(Id, steamApi: false, steamStub: true);

        var page = await OpenAsync(Installed);
        await page.LineCheck;

        Assert.Equal(LaunchTexts.NoKnownProgram, page.LaunchText);
        Assert.Contains(SteamLaunchDecision.TextOf(SteamLaunchReason.NoSteamFacts), Lines(page));
    }

    [Fact]
    public async Task ATitleThatStartsAsksForNoCheckOfItsOwn()
    {
        await _files.DirectAsync(Id);

        await OpenAsync(Installed);

        Assert.Empty(_classification.Calls);
    }

    // A title of the Dock path whose program nothing names.
    private async Task NoProgramAsync()
    {
        _files.Bundled(Id, CegStatus.Unknown, program: null);
        await _files.DeviceAsync(Id, steamApi: true, steamStub: false);
    }

    // The reload after a Classified event reads files, so the test lets the queue run until it
    // ends.
    private async Task RunUntilAsync(Func<bool> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done())
        {
            _fixture.Dispatcher.RunPending();
            await Task.Yield();
            timeout.Token.ThrowIfCancellationRequested();
        }
    }
}

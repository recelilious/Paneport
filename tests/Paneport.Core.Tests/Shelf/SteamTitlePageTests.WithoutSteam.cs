// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// What the page offers a game that may be tried without Steam (docs/design/start-without-steam.md
// section 6), row by row of its table, over the real decision and launch flow.
public sealed partial class SteamTitlePageTests
{
    private static SteamTitle NotInTheList => Installed with { IsOwned = false };

    // A copy protection that was found or could not be ruled out is warned of, on the page and
    // before the start, and does not take the try away.
    [Theory]
    [InlineData("ceg", true)]
    [InlineData("stub found", true)]
    [InlineData("older download", false)]
    [InlineData("ceg not ruled out", false)]
    [InlineData("stub not ruled out", false)]
    public async Task AGameWithACopyProtectionMayBeTriedAndIsToldSo(string way, bool found)
    {
        AsShipped();
        var stub = way is "stub found" or "stub not ruled out";
        if (way != "older download")
        {
            var ceg = way == "ceg" ? CegStatus.Yes : way == "ceg not ruled out" ? CegStatus.Unknown : CegStatus.No;
            _games.Files.Bundled(Id, ceg);
        }

        await _games.Files.DeviceAsync(Id, steamApi: true, steamStub: stub, way == "older download" ? "Orchard.exe" : null,
            TitleArchitecture.X64);
        ClassificationFinding[] findings = way == "stub found"
            ? [new(ClassificationMarker.SteamStub, ClassificationReason.WrapperSection, "Orchard.exe", Certain: true)]
            : [];
        Scanned(stub, findings);
        _fixture.Library.Publish(SteamSamples.State([Installed]));

        var page = await OpenAsync();

        var line = found ? LaunchTexts.ProtectedCanBeTried : LaunchTexts.MaybeProtectedCanBeTried;
        Assert.Equal((TitleAction.Start, true, line), (page.Action, page.CanAct, page.Line));
        Assert.Equal((true, true, false), (page.HasSection, page.OffersSwitch, page.IsSwitchOn));
        await page.ActCommand.ExecuteAsync(null);
        var warning = found ? LaunchTexts.ProtectedQuestion : LaunchTexts.MaybeProtectedQuestion;
        Assert.Equal(
            (TitlePageTexts.TryWithoutSteamQuestion, warning + " " + TitlePageTexts.TryWithoutSteamExplained, "Try it"),
            (page.Question!.Title, page.Question.Text, page.Question.YesText));
    }

    // What the page shows of a download, an update or a check stays as it is.
    [Theory]
    [InlineData("absent", TitleAction.Download)]
    [InlineData("downloading", TitleAction.ShowDownload)]
    [InlineData("update", TitleAction.Update)]
    [InlineData("check", TitleAction.Start)]
    public async Task AGameThatIsNotReadyShowsNoSwitch(string state, TitleAction action)
    {
        await TriableAsync(chosen: true);
        var page = await OpenAsync();
        Assert.True(page.HasSection);

        switch (state)
        {
            case "absent":
                _fixture.Publish(SteamSamples.State([SteamSamples.Owned(Id, Name)]));
                break;
            case "downloading":
                _fixture.Publish(SteamSamples.State(
                    [Updated], SteamSamples.Download(Id, Name, InstallStatus.Downloading) with { IsUpdate = true }));
                break;
            case "update":
                _fixture.Publish(SteamSamples.State([Updated]));
                break;
            default:
                _classification.SetScanning(Id, true);
                _fixture.Dispatcher.RunPending();
                break;
        }

        Assert.Equal((action, false, false), (page.Action, page.HasSection, page.OffersSwitch));
    }

    // No Steam file and nothing in the way.
    [Fact]
    public async Task AGameWithoutASteamFileShowsNoSwitchAndStartsWithoutAQuestion()
    {
        await DirectAsync();

        var page = await OpenAsync();

        Assert.Equal((TitleAction.Start, true, string.Empty), (page.Action, page.CanAct, page.Line));
        Assert.False(page.HasSection);
        await page.ActCommand.ExecuteAsync(null);
        Assert.Null(page.Question);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
    }

    // A signed-in player whose list was read, with the choice off and on. It can be taken back without
    // the game being in the list.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AGameThatIsNotInTheListDoesNotStart(bool chosen)
    {
        await TriableAsync(chosen);
        _fixture.SignedIn();
        _fixture.Library.Publish(SteamSamples.State([NotInTheList]));

        var page = await OpenAsync();

        Assert.Equal(
            (TitleAction.Start, false, LaunchTexts.NotInSteamLibrary), (page.Action, page.CanAct, page.Line));
        Assert.Equal((chosen, chosen, chosen), (page.HasSection, page.OffersSwitch, page.IsSwitchOn));
        await page.ActCommand.ExecuteAsync(null);
        Assert.Null(page.Question);
        if (chosen)
        {
            await page.SwitchCommand.ExecuteAsync(false);
            Assert.Equal((false, false, LaunchTexts.NotInSteamLibrary), (page.HasSection, await ChosenAsync(), page.Line));
        }
    }

    // After a sign-out an installed game that was started without Steam asks for a sign-in, and the
    // question before the sign-out says so.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterASignOutAGameStartedWithoutSteamAsksForASignInAsTheQuestionSaid(bool chinese)
    {
        await TriableAsync(chosen: true);
        _fixture.SignedIn();
        var before = await OpenAsync();
        Assert.Equal((TitleAction.Start, true), (before.Action, before.CanAct));

        // What a sign-out leaves: nobody signed in, and the installed title without its place in the list.
        _fixture.Steam.SignInState = SteamSignInState.SignedOut;
        _fixture.Steam.Status = new SteamSessionStatus(
            SteamSessionState.SignedOut, SignInSaved: false, SteamTransport.None, Problem: null);
        _fixture.Library.Publish(SteamSamples.State([NotInTheList]));
        var after = await OpenAsync();
        Assert.Equal((TitleAction.SignIn, TitlePageTexts.SignInToTry), (after.Action, after.Line));

        using var language = chinese ? EnglishTexts.Chinese() : null;
        Assert.Contains(chinese ? "启动" : "start", SettingsTexts.SignOutQuestion, StringComparison.Ordinal);
    }

    // The choice is off.
    [Fact]
    public async Task StartAsksBeforeAGameIsTriedAndCancelLeavesAllAsItWas()
    {
        await TriableAsync();

        var page = await OpenAsync();

        Assert.Equal(
            (TitleAction.Start, true, LaunchTexts.CanBeTriedWithoutSteam), (page.Action, page.CanAct, page.Line));
        Assert.Equal(
            (true, "How it starts", true, false, true, TitlePageTexts.WithoutSteamSwitch, TitlePageTexts.WithoutSteamWhileOff),
            (page.HasSection, page.SectionHeader, page.OffersSwitch, page.IsSwitchOn, page.CanSwitch, page.SwitchText, page.SwitchNote));

        await page.ActCommand.ExecuteAsync(null);

        var question = page.Question!;
        Assert.Equal(
            (TitlePageTexts.TryWithoutSteamQuestion, TitlePageTexts.TryWithoutSteamExplained, "Try it", "Cancel", false),
            (question.Title, question.Text, question.YesText, question.NoText, question.IsDestructive));
        question.No.Execute(null);
        Assert.Null(page.Question);
        Assert.Equal((false, GameLaunchPhase.Idle, false), (await ChosenAsync(), _games.Controller.Phase, page.IsSwitchOn));
    }

    // The old lines say that the game needs Steam, which nobody knows of a game that may be tried.
    [Fact]
    public async Task AGameThatMayBeTriedDoesNotSayThatItNeedsSteam()
    {
        await TriableAsync();
        _fixture.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };

        var page = await OpenAsync();

        var said = string.Join(Environment.NewLine, page.Facts.Select(fact => fact.Detail).Append(page.Line));
        Assert.DoesNotContain(LaunchTexts.NeedsSteamSoftware, said, StringComparison.Ordinal);
        Assert.DoesNotContain(DockTexts.NoSupportedBuild, said, StringComparison.Ordinal);
        Assert.Contains(LaunchTexts.SteamApiFound, said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryItSavesTheChoiceAndStartsTheGame()
    {
        await TriableAsync();
        var page = await OpenAsync();
        await page.ActCommand.ExecuteAsync(null);

        await RunAsync(page.Question!.Yes);
        _games.Dispatcher.RunPending();

        Assert.Null(page.Question);
        Assert.True(await ChosenAsync());
        Assert.Equal((GameLaunchPhase.Running, 1), (_games.Controller.Phase, _games.Source.Prepares));
        Assert.False(page.HasSection);
    }

    [Fact]
    public async Task TurnOnOnlySavesTheChoiceAndTurningItOffAsksNothing()
    {
        await TriableAsync();
        var page = await OpenAsync();
        var redrawn = 0;
        page.PropertyChanged += (_, change) => redrawn += change.PropertyName == nameof(page.IsSwitchOn) ? 1 : 0;

        await page.SwitchCommand.ExecuteAsync(true);

        // The switch goes back until the question is answered.
        Assert.Equal((false, 1), (page.IsSwitchOn, redrawn));
        Assert.Equal(("Turn on", TitlePageTexts.TryWithoutSteamQuestion), (page.Question!.YesText, page.Question.Title));

        await RunAsync(page.Question.Yes);

        Assert.Null(page.Question);
        Assert.Equal((true, true, GameLaunchPhase.Idle), (await ChosenAsync(), page.IsSwitchOn, _games.Controller.Phase));
        Assert.Equal(
            (TitleAction.Start, true, string.Empty, TitlePageTexts.WithoutSteamWhileOn),
            (page.Action, page.CanAct, page.Line, page.SwitchNote));

        await page.SwitchCommand.ExecuteAsync(false);

        Assert.Null(page.Question);
        Assert.Equal((false, false, LaunchTexts.CanBeTriedWithoutSteam), (await ChosenAsync(), page.IsSwitchOn, page.Line));
    }

    // The choice is on.
    [Fact]
    public async Task WithTheChoiceOnAGameStartsWithoutAQuestion()
    {
        await TriableAsync(chosen: true);

        var page = await OpenAsync();
        Assert.Equal((TitleAction.Start, true, string.Empty), (page.Action, page.CanAct, page.Line));
        Assert.Equal((true, true, true), (page.HasSection, page.IsSwitchOn, page.CanSwitch));
        await page.ActCommand.ExecuteAsync(null);
        _games.Dispatcher.RunPending();

        Assert.Null(page.Question);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);
        Assert.Equal((true, false), (page.IsBusy, page.HasSection));
    }

    [Theory]
    [InlineData(SteamStartRefusalKind.FilesNotAsSent)]
    [InlineData(SteamStartRefusalKind.NotInLibrary)]
    public async Task ARefusedStartSaysWhyUnderTheButtonAndKeepsTheSwitch(SteamStartRefusalKind kind)
    {
        await TriableAsync(chosen: true);
        var refusal = new SteamStartRefusal(kind, kind == SteamStartRefusalKind.FilesNotAsSent ? "extra.dll" : string.Empty);
        _games.Source.Preparation = _games.Source.Preparation! with { WithoutSteam = null, Refusal = refusal };
        var page = await OpenAsync();

        await page.ActCommand.ExecuteAsync(null);
        _games.Dispatcher.RunPending();

        Assert.Equal(TitleTexts.NotStarted + Environment.NewLine + refusal.Text, page.Line);
        Assert.Equal((true, true, true), (page.CanAct, page.HasSection, page.IsSwitchOn));
    }

    // A 32-bit game is like the others here: no way through Steam is planned for it.
    [Fact]
    public async Task A32BitGameMayBeTried()
    {
        AsShipped();
        _games.Files.Bundled(Id, CegStatus.No, architecture: TitleArchitecture.X86);
        await _games.Files.DeviceAsync(Id, steamApi: true, steamStub: false);
        Scanned(stub: false);
        _fixture.Library.Publish(SteamSamples.State([Installed]));

        var page = await OpenAsync();

        Assert.Equal((true, LaunchTexts.CanBeTriedWithoutSteam, true), (page.CanAct, page.Line, page.OffersSwitch));
    }

    // With a client build the game goes through Steam as before; the choice that was made stays,
    // and can be taken back.
    [Fact]
    public async Task WithASupportedBuildThePageOffersNoSwitchUntilTheChoiceIsOn()
    {
        _games.Files.Bundled(Id, CegStatus.No);
        await _games.Files.DeviceAsync(Id, steamApi: true, steamStub: false);
        Scanned(stub: false);
        _fixture.Library.Publish(SteamSamples.State([Installed]));

        var off = await OpenAsync();
        Assert.False(off.HasSection);

        await _games.Files.Database.ChooseWithoutSteamAsync(TitleId.Steam(Id), chosen: true, Token);
        var on = await OpenAsync();
        Assert.Equal((true, true, TitleAction.Start, true), (on.HasSection, on.IsSwitchOn, on.Action, on.CanAct));
    }

    [Fact]
    public async Task AHeadThatStartsNoGamesOffersNoSwitch()
    {
        await TriableAsync();

        var page = await OpenAsync(starts: false);

        Assert.False(page.HasSection);
        Assert.Null(page.Question);
    }

    // Where no game can start now, the line says why, and the switch can still be set.
    [Fact]
    public async Task WhereNoGameCanStartNowTheSwitchCanStillBeSet()
    {
        await TriableAsync();
        _games.Session.Unavailable = "Not now.";

        var page = await OpenAsync();

        Assert.Equal((TitleAction.Start, false, "Not now."), (page.Action, page.CanAct, page.Line));
        await page.SwitchCommand.ExecuteAsync(true);
        await RunAsync(page.Question!.Yes);
        Assert.Equal((true, true, GameLaunchPhase.Idle), (await ChosenAsync(), page.IsSwitchOn, _games.Controller.Phase));
    }

    [Theory]
    [InlineData("a newer entry")]
    [InlineData("a file that cannot be written")]
    public async Task AChoiceThatCannotBeSavedSaysSoAndNothingStarts(string why)
    {
        await TriableAsync();
        var page = await OpenAsync();
        await page.ActCommand.ExecuteAsync(null);
        var file = Path.Combine(_games.Workspace.Storage.PathOf(StorageLayout.Compat), $"steam-{Id}.json");
        if (why == "a newer entry")
        {
            await File.WriteAllTextAsync(file, """{"somethingNewer":1}""", Token);
        }
        else
        {
            // The save writes beside the file first, which a folder of that name stops.
            Directory.CreateDirectory(file + ".tmp");
        }

        await RunAsync(page.Question!.Yes);
        _games.Dispatcher.RunPending();

        Assert.Equal(SettingsTexts.SaveFailed, page.Line);
        Assert.Equal((GameLaunchPhase.Idle, 0, false), (_games.Controller.Phase, _games.Source.Prepares, page.IsSwitchOn));
        if (why != "a newer entry")
        {
            var line = Assert.Single(_fixture.Fakes.Log.Lines, line => line.Message.StartsWith("Saving the choice", StringComparison.Ordinal));
            Assert.Equal("Saving the choice to start without Steam failed with UnauthorizedAccessException.", line.Message);
        }
    }

    [Fact]
    public async Task ADoubleTapAsksOnceAndStartsOnce()
    {
        await TriableAsync();
        var page = await OpenAsync();

        await page.ActCommand.ExecuteAsync(null);
        var question = page.Question;
        await page.ActCommand.ExecuteAsync(null);
        Assert.Same(question, page.Question);

        var first = ((IAsyncRelayCommand)question!.Yes).ExecuteAsync(null);
        var second = ((IAsyncRelayCommand)question.Yes).ExecuteAsync(null);
        await Task.WhenAll(first, second);

        Assert.Equal(1, _games.Source.Prepares);
    }

    // "Try it" starts the game only while the player is still on the page.
    [Fact]
    public async Task APageThatIsLeftWhileTheChoiceIsSavedStartsNothing()
    {
        await TriableAsync();
        var page = await OpenAsync();
        await page.ActCommand.ExecuteAsync(null);
        await using var store = await BusyStoreAsync();

        var run = RunAsync(page.Question!.Yes);
        page.NotifyHidden();
        await store.DisposeAsync();
        await run;

        Assert.Equal(
            (GameLaunchPhase.Idle, 0, true),
            (_games.Controller.Phase, _games.Source.Prepares, await ChosenAsync()));
    }

    // The model still has the old choice until the new one is saved.
    [Fact]
    public async Task WhileTheChoiceIsTakenBackTheSwitchShowsOffAndNothingStarts()
    {
        await TriableAsync(chosen: true);
        var page = await OpenAsync();
        await using var store = await BusyStoreAsync();

        var run = page.SwitchCommand.ExecuteAsync(false);

        Assert.Equal((false, false, false, true), (page.IsSwitchOn, page.CanSwitch, page.CanAct, page.IsBusy));
        var tap = page.ActCommand.ExecuteAsync(null);
        await store.DisposeAsync();
        await Task.WhenAll(run, tap);
        Assert.Equal((0, false), (_games.Source.Prepares, await ChosenAsync()));
    }

    // A session starts one game. The page of a game that may be tried says so also once its choice
    // is taken back, where the model offers no start of its own.
    [Fact]
    public async Task AfterAGameRanAGameThatMayBeTriedSaysThatTheSessionIsUsed()
    {
        await TriableAsync(chosen: true);
        var page = await OpenAsync();
        await page.ActCommand.ExecuteAsync(null);
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        _games.Dispatcher.RunPending();

        await page.SwitchCommand.ExecuteAsync(false);

        Assert.Equal((TitleAction.Start, false, TitleTexts.SessionUsed), (page.Action, page.CanAct, page.Line));
    }

    [Fact]
    public async Task WhileTheWindowsFilesOfAChosenGameGoThereIsNoSwitch()
    {
        await TriableAsync(chosen: true);
        _games.AddOwnFiles(TitleId.Steam(Id));
        var page = await OpenAsync();
        Assert.True(page.HasSection);
        page.Menu[^1].Single().Command.Execute(null);
        _games.Prefixes.DeletionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var removal = RunAsync(page.Question!.Yes);

        Assert.Equal((TitleTexts.Removing, false, false), (page.Line, page.HasSection, page.OffersSwitch));
        _games.Prefixes.DeletionGate.SetResult();
        await removal;
    }

    [Fact]
    public async Task APageThatIsLeftWhileItAsksForgetsTheQuestion()
    {
        await TriableAsync();
        var page = await OpenAsync();
        await page.ActCommand.ExecuteAsync(null);
        var question = page.Question!;

        page.NotifyHidden();
        Assert.Null(page.Question);

        // A tap on the alert that was still there.
        await RunAsync(question.Yes);
        Assert.Equal((false, GameLaunchPhase.Idle), (await ChosenAsync(), _games.Controller.Phase));
    }

    [Fact]
    public async Task AListThatLosesTheGameTakesTheQuestionAway()
    {
        await TriableAsync();
        _fixture.SignedIn();
        var page = await OpenAsync();
        await page.ActCommand.ExecuteAsync(null);
        var question = page.Question!;

        _fixture.Publish(SteamSamples.State([NotInTheList]));

        Assert.Equal((null, LaunchTexts.NotInSteamLibrary, false), (page.Question, page.Line, page.HasSection));
        await RunAsync(question.Yes);
        Assert.False(await ChosenAsync());

        _fixture.Publish(SteamSamples.State([Installed]));
        Assert.Equal((null, true), (page.Question, page.HasSection));
    }

    [Fact]
    public async Task AnUpdateThatArrivesWhileTheChoiceIsOnHidesTheSwitchAndKeepsTheChoice()
    {
        await TriableAsync(chosen: true);
        var page = await OpenAsync();

        _fixture.Publish(SteamSamples.State([Updated]));
        Assert.Equal((TitleAction.Update, false), (page.Action, page.HasSection));

        _fixture.Publish(SteamSamples.State([Installed]));
        Assert.Equal((TitleAction.Start, true, true), (page.Action, page.HasSection, page.IsSwitchOn));
        Assert.True(await ChosenAsync());
    }

    // A tap on Start on the shelf opens the page, which then asks.
    [Fact]
    public async Task AStartFromTheShelfAsksOnThePage()
    {
        await TriableAsync();

        var page = await OpenAsync(mayStart: () => true);
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal("Try it", page.Question?.YesText);
        Assert.Equal(GameLaunchPhase.Idle, _games.Controller.Phase);
    }

    [Fact]
    public async Task TheDeveloperModeSaysThatAChosenGameStartsWithoutSteam()
    {
        await TriableAsync(chosen: true);
        _fixture.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };

        var page = await OpenAsync();

        Assert.Equal(TitleTexts.WithoutSteam, page.Facts.Single(fact => fact.Name == TitleTexts.LaunchPath).Value);
    }

    // The app as it ships: it has the Dock path and pins no build of Valve's client.
    private void AsShipped()
    {
        _games.Dispose();
        _games = new SteamGameFixture(dock: true, pinned: false);
    }

    // A game that only its Steam files keep from the Direct path, with a start whose checks pass.
    private async Task TriableAsync(bool chosen = false)
    {
        AsShipped();
        _games.Files.Bundled(Id, CegStatus.No);
        await _games.Files.DeviceAsync(Id, steamApi: true, steamStub: false);
        Scanned(stub: false);
        if (chosen)
        {
            await _games.Files.Database.ChooseWithoutSteamAsync(TitleId.Steam(Id), chosen: true, Token);
        }

        await _games.PrepareWithoutSteamAsync(Id);
        _fixture.Library.Publish(SteamSamples.State([Installed]));
    }

    // The result of a scan of this run, without which the page would have the files checked first.
    private void Scanned(bool stub, params ClassificationFinding[] findings) =>
        _classification.SetLatest(
            Id,
            new SteamScan(Id, "build 1", new ClassificationResult(
                new DrmClassification { SteamApi = true, SteamStub = stub, Ceg = CegStatus.Unknown }, findings, null)));

    private async Task<bool> ChosenAsync() =>
        (await _games.Files.Database.Device.LoadAsync(TitleId.Steam(Id), Token)).Entry?.WithoutSteam == true;

    // Keeps the device layer's store busy with another title, so that a choice made meanwhile is
    // still being saved, until the result is disposed.
    private async Task<IAsyncDisposable> BusyStoreAsync()
    {
        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var free = new TaskCompletionSource();
        var other = Task.Run(
            () => _games.Files.Database.Device.UpdateAsync(
                TitleId.Steam(Id + 1),
                _ =>
                {
                    // The store is busy while it asks, and writes nothing where no entry comes.
                    busy.SetResult();
                    free.Task.Wait();
                    return null;
                },
                CancellationToken.None),
            Token);
        await busy.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        return new BusyStore(free, other);
    }

    private sealed class BusyStore(TaskCompletionSource free, Task other) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            free.TrySetResult();
            return new(other);
        }
    }
}

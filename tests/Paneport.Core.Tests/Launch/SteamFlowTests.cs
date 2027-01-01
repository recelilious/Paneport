// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// Stage M7.2 over M7.1 and M6.5: a Steam title from the sync to the launch request, with the real
// library manager, classifier, launch source, launch flow and title page joined as the iOS head joins
// them (SteamFlow). Each part has tests of its own; these look for faults between them.
public sealed class SteamFlowTests : IAsyncDisposable
{
    private const uint AppId = SteamFlow.AppId;
    private const uint OtherAppId = 4_100_000_200;

    private readonly SteamFlow _flow = new();

    // As in the app, the page works on one thread. On two, an older drawing could end after a newer one and stay.
    public SteamFlowTests() => _flow.Dispatcher.KeepsAwaits = true;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() => await _flow.DisposeAsync();

    [Fact]
    public async Task ACleanTitleGoesFromTheSyncToTheLaunchRequest()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        var run = await _flow.StartAsync();
        var page = await OpenAsync(run);
        Assert.False(page.IsKnown);

        _flow.LogOn();
        await UntilAsync(() => page.CanInstall, "the synced title");
        await page.InstallCommand.ExecuteAsync(null);
        await UntilAsync(() => page.CanLaunch, "a title that can start");

        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        Assert.Equal("Direct", page.LaunchPathText);
        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Running, run.Controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], run.Session.Calls);
        var config = run.Session.Config!;
        Assert.Equal(_flow.InstallFolder, config.ProgramFolder);
        Assert.Equal(SteamFlow.EntryProgram, config.Program);
        Assert.Equal(["-windowed"], config.Arguments);
        Assert.Equal("100", config.GameBuild);
        Assert.DoesNotContain(config.Environment, pair => DirectLaunchRequest.IsSteamVariable(pair.Key));
        Assert.True(File.Exists(Path.Combine(config.ProgramFolder, config.Program)));

        // A reviewed title needs nothing of what Steam said of it, so a download without it starts
        // too.
        Assert.False(File.Exists(FactsFile));
    }

    [Fact]
    public async Task ATitleWithoutASteamFileOrAnEntryStartsDirectlyAfterItsDownload()
    {
        _flow.Offer(Unmarked(), build: 100, facts: Facts());
        var run = await _flow.StartAsync();
        var page = await OpenAsync(run);

        _flow.LogOn();
        await UntilAsync(() => page.CanInstall, "the synced title");
        await page.InstallCommand.ExecuteAsync(null);
        await UntilAsync(() => page.CanLaunch, "a title that can start");

        Assert.Equal(SteamTitleDetailsViewModel.StartsDirectly, page.LaunchText);
        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Running, run.Controller.Phase);
        var config = run.Session.Config!;
        Assert.Equal(SteamFlow.EntryProgram, config.Program);
        Assert.Empty(config.Arguments);
        Assert.DoesNotContain(config.Environment, pair => DirectLaunchRequest.IsSteamVariable(pair.Key));

        // The folder of the option, and nothing of the program in the device's own entry.
        Assert.Equal("data", config.WorkingFolder);
        var device = (await _flow.Workspace.Device.LoadAsync(TitleId.Steam(AppId), Token)).Entry!;
        Assert.Null(device.Executable);
        Assert.Equal(CegStatus.Unknown, device.Drm!.Ceg);
    }

    [Fact]
    public async Task AnUpdateThatBringsAFileMarkedForCegTakesPlayAway()
    {
        _flow.Offer(Unmarked(), build: 100, facts: Facts());
        _flow.LogOn();
        var run = await InstalledAsync();
        var page = await OpenAsync(run);
        await UntilAsync(() => page.CanLaunch, "a title that can start");

        var marked = SteamFlow.Clean(manifestId: 2);
        marked.HasCustomExecutable = true;
        _flow.Offer(marked, build: 101, facts: Facts());
        await run.Library.SyncAsync(Token);
        await UntilAsync(() => page.CanUpdate, "the pending update");
        await page.InstallCommand.ExecuteAsync(null);
        await UntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.NeedsDock, "the refusal");

        Assert.False(page.ShowsPlay);
        await RefusedAsync(run, SteamLaunchReason.CegYes);
    }

    // S8.6.4 over the real parts: the list that says who owns the title, the manifests that the
    // download wrote, the holds of the queue and the launch flow.
    [Fact]
    public async Task ATitleWithASteamFileStartsWithoutSteamOnlyByChoiceAndWithSteamsOwnFiles()
    {
        var depot = SteamFlow.WithSteamApi(manifestId: 1);
        depot.HasCustomExecutable = false;
        _flow.Offer(depot, build: 100, facts: Facts());
        _flow.LogOn();
        var run = await InstalledAsync();

        await RefusedAsync(run, SteamLaunchReason.SteamApiFound);
        var id = TitleId.Steam(AppId);
        Assert.True(await _flow.Workspace.Compat.ChooseWithoutSteamAsync(id, chosen: true, Token));
        var page = await OpenAsync(run);
        await UntilAsync(() => page.CanLaunch, "a title that may be tried");
        Assert.Equal("Without Steam", page.LaunchPathText);

        // A file that Steam did not send stands in the way, and the page names it.
        var added = Path.Combine(_flow.InstallFolder, "bin", "extra.dll");
        await File.WriteAllBytesAsync(added, SteamFlow.Image(isDll: true), Token);
        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Refused, run.Controller.Phase);
        Assert.Equal(new SteamStartRefusal(SteamStartRefusalKind.FilesNotAsSent, "bin/extra.dll"), run.Controller.StartRefusal);
        Assert.Equal(SteamTitleDetailsViewModel.NotStarted, page.LaunchText);
        Assert.Contains("bin/extra.dll", page.LaunchStatus, StringComparison.Ordinal);
        Assert.Empty(run.Session.Calls);

        File.Delete(added);
        await UntilAsync(() => page.CanLaunch, "a second try");
        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal((GameLaunchPhase.Running, ""), (run.Controller.Phase, run.Controller.Message));
        Assert.Equal(["Show", "Start", "Launch"], run.Session.Calls);
        Assert.DoesNotContain(run.Session.Config!.Environment, pair => DirectLaunchRequest.IsSteamVariable(pair.Key));
        // One line for the refused start and one for the started one, and neither names the file.
        var said = _flow.Workspace.Log.Lines
            .Select(line => line.Message)
            .Where(message => message.Contains("without Steam", StringComparison.Ordinal))
            .ToList();
        Assert.Collection(
            said,
            line => Assert.StartsWith("A start without Steam was refused by the check FilesNotAsSent.", line),
            line => Assert.StartsWith("A game was started without Steam.", line));
        Assert.DoesNotContain(said, line => line.Contains("extra.dll", StringComparison.Ordinal));
    }

    // S8.6.6: Steam's own program has a shape that leaves a protection not ruled out. A choice of
    // another program, one that Steam never sent, takes neither the question nor the checks away.
    [Fact]
    public async Task AnotherProgramOpensNothingThatSteamsOwnKeepsClosed()
    {
        var depot = new SyntheticDepot(SyntheticDepot.DefaultDepotId, 1) { HasCustomExecutable = false };
        depot.AddFile(SteamFlow.DepotProgram, new SyntheticImage { WritableCode = true }.Build(), SteamFlow.ChunkSize)
            .AddFile("data\\a.pak", SteamFlow.ChunkSize, seed: 1, chunkSize: SteamFlow.ChunkSize);
        _flow.Offer(depot, build: 100, facts: Facts());
        _flow.LogOn();
        var run = await InstalledAsync();
        var id = TitleId.Steam(AppId);
        Assert.Equal(SteamFlow.EntryProgram, (await _flow.Workspace.Compat.LoadAsync(id, Token)).Effective.Executable?.Path);
        await RefusedAsync(run, SteamLaunchReason.SteamStubNotRuledOut);

        await File.WriteAllBytesAsync(Path.Combine(_flow.InstallFolder, "mine.exe"), SteamFlow.Image(isDll: false), Token);
        Assert.True(await _flow.Workspace.Compat.ChooseProgramAsync(id, "mine.exe", Token));
        await RefusedAsync(run, SteamLaunchReason.SteamStubNotRuledOut);

        Assert.True(await _flow.Workspace.Compat.ChooseWithoutSteamAsync(id, chosen: true, Token));
        await run.Controller.LaunchAsync(id, Token);

        Assert.Equal(new SteamStartRefusal(SteamStartRefusalKind.FilesNotAsSent, "mine.exe"), run.Controller.StartRefusal);
        Assert.Empty(run.Session.Calls);
    }

    private string FactsFile => Path.Combine(_flow.Folders.InstalledManifestsOf(AppId), "facts.json");

    // A version of the title whose manifest says that no file of it is marked for CEG.
    private static SyntheticDepot Unmarked()
    {
        var depot = SteamFlow.Clean();
        depot.HasCustomExecutable = false;
        return depot;
    }

    // What Steam says of the title: nothing of CEG, and one way to start it, from another folder.
    private static SteamAppFacts Facts() =>
        SteamFactsSamples.Facts(SteamFactsSamples.Option(SteamFlow.DepotProgram, workingDirectory: "data"));

    [Fact]
    public async Task DownloadsOfOtherTitlesWaitFromTheLaunchOn()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.Offer(new SyntheticDepot(OtherAppId + 1).AddFile("other.pak", 5000), build: 7, OtherAppId, "Copper Orchard");
        _flow.LogOn();
        var run = await InstalledAsync();
        var hold = _flow.Server.HoldFrom(_flow.Server.ChunkCalls + 1);
        Assert.True((await run.Library.InstallAsync(OtherAppId, Token)).IsAccepted);
        await hold.WhenEnteredAsync(1, Token);

        await run.Controller.LaunchAsync(TitleId.Steam(AppId), Token);
        await run.Hold.Idle;

        Assert.Equal(GameLaunchPhase.Running, run.Controller.Phase);
        Assert.NotNull(run.Library.State.HoldReason);
        Assert.Equal(InstallStatus.Queued, Assert.Single(run.Library.State.Downloads).Status);
        hold.Release();
    }

    [Fact]
    public async Task APendingUpdateRefusesTheStartUntilItHasFinished()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        var run = await InstalledAsync();
        var page = await OpenAsync(run);
        await UntilAsync(() => page.CanLaunch, "a title that can start");

        _flow.Offer(SteamFlow.Clean(manifestId: 2), build: 101);
        _flow.Source.RaiseLicensesChanged();
        await UntilAsync(() => page.CanUpdate, "the pending update");
        Assert.False(page.ShowsPlay);
        await RefusedAsync(run, SteamLaunchReason.UpdatePending);

        // While the update downloads, while it is paused, and after it was cancelled.
        var hold = _flow.Server.HoldFrom(_flow.Server.ChunkCalls + 1);
        await page.InstallCommand.ExecuteAsync(null);
        await hold.WhenEnteredAsync(1, Token);
        await RefusedAsync(run, SteamLaunchReason.UpdatePending);
        await page.PauseCommand.ExecuteAsync(null);
        await RefusedAsync(run, SteamLaunchReason.UpdatePending);
        await run.Library.CancelAsync(AppId);
        await RefusedAsync(run, SteamLaunchReason.UpdatePending);

        hold.Release();
        await UntilAsync(() => page.CanUpdate, "the offer of the update");
        await page.InstallCommand.ExecuteAsync(null);
        await UntilAsync(() => page.CanLaunch, "a title that can start again");
        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Running, run.Controller.Phase);
        Assert.Equal("101", run.Session.Config!.GameBuild);
    }

    [Fact]
    public async Task AnUpdateThatAddsTheSteamApiMovesTheTitleToTheDockPath()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        var run = await InstalledAsync();
        var page = await OpenAsync(run);
        await UntilAsync(() => page.CanLaunch, "a title that can start");

        _flow.Offer(SteamFlow.WithSteamApi(), build: 101);
        await run.Library.SyncAsync(Token);
        await UntilAsync(() => page.CanUpdate, "the pending update");
        await page.InstallCommand.ExecuteAsync(null);
        await UntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.NeedsDock, "the Dock path");

        Assert.False(page.ShowsPlay);
        Assert.Equal([SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound)], page.LaunchReasonItems);
        Assert.True(File.Exists(Path.Combine(_flow.InstallFolder, "bin", "plugins", "steam_api64.dll")));
        await RefusedAsync(run, SteamLaunchReason.SteamApiFound);
    }

    [Fact]
    public async Task ARestartResumesTheDownloadAndTheTitleStartsAfterIt()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        var first = await _flow.StartAsync();
        var hold = _flow.Server.HoldFrom(4);
        await UntilAsync(() => first.Library.State.Titles.Count == 1, "the synced title");
        Assert.True((await first.Library.InstallAsync(AppId, Token)).IsAccepted);
        await hold.WhenEnteredAsync(1, Token);
        await UntilAsync(() => first.Library.Queue.Snapshot().Any(view => view.Written >= 3 * SteamFlow.ChunkSize), "three written chunks");
        await RefusedAsync(first, SteamLaunchReason.NotInstalled);
        var started = _flow.Clock.GetUtcNow();
        await EndAsync(first);
        hold.Release();
        var asked = _flow.Server.ChunkCalls;
        _flow.Clock.Advance(TimeSpan.FromHours(3));

        var second = await _flow.StartAsync();
        var page = await OpenAsync(second);
        await UntilAsync(() => page.CanLaunch, "a title that can start");
        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Running, second.Controller.Phase);
        var chunks = SteamFlow.Clean().Manifest().Files.SelectMany(file => file.Chunks).ToList();
        Assert.All(chunks, chunk => Assert.Equal(SteamFlow.ChunkSize, (int)chunk.UncompressedLength));
        Assert.Equal(chunks.Count, chunks.DistinctBy(chunk => chunk.IdText).Count());
        Assert.Equal(chunks.Count - 3, _flow.Server.ChunkCalls - asked);

        // The download began in the first run of the app and ended in this one.
        Assert.Equal(new DownloadTimes(started, started.AddHours(3)), second.Session.Config!.LastDownload);
        Assert.Equal(second.Classifier.LatestOf(AppId)!.Cost, second.Session.Config.ScanCost);
        Assert.True(second.Session.Config.ScanCost is { Files: 3, BytesRead: > 0 });
        var text = await File.ReadAllTextAsync(
            await second.Services.Games!.Records.ExportAsync(
                Assert.Single(second.Services.Games.Records.List()), second.Services.Games.CreateRedactor(), Token),
            Token);
        Assert.Contains("""
            "download":{"startedUtc":"2026-12-13T12:00:00Z","finishedUtc":"2026-12-13T15:00:00Z"}
            """, text, StringComparison.Ordinal);
    }

    // Nothing keeps the times past the run in which the download ended, and the scan is made again.
    [Fact]
    public async Task ALaunchInALaterRunKnowsTheScanAndNotTheDownload()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        await EndAsync(await InstalledAsync());

        var second = await _flow.StartAsync();
        await second.Controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Running, second.Controller.Phase);
        Assert.Null(second.Session.Config!.LastDownload);
        Assert.NotNull(second.Session.Config.ScanCost);
    }

    [Fact]
    public async Task AnUpdateWhoseScanTheEndOfTheAppCutOffIsScannedBeforeTheStart()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        var first = await InstalledAsync();
        await UpdateWithoutScanAsync(first, SteamFlow.WithSteamApi(), build: 101);
        await EndAsync(first);

        var second = await _flow.StartAsync();
        await RefusedAsync(second, SteamLaunchReason.SteamApiFound);
    }

    [Fact]
    public async Task ATitleThatTheNextVersionOfTheAppReviewsCanStart()
    {
        // No entry names a main program, so the scan cannot rule a SteamStub wrapper out.
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        var first = await InstalledAsync();
        await RefusedAsync(first, SteamLaunchReason.NoMainProgram);
        await EndAsync(first);

        _flow.Review();
        var second = await _flow.StartAsync();
        var page = await OpenAsync(second);
        await UntilAsync(() => page.CanLaunch, "a title that can start");
        await page.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Running, second.Controller.Phase);
    }

    [Fact]
    public async Task AnUpdateThatTakesTheSteamApiOutCountsAfterARestartToo()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.WithSteamApi(), build: 101);
        _flow.LogOn();
        var first = await InstalledAsync();
        await RefusedAsync(first, SteamLaunchReason.SteamApiFound);
        await UpdateWithoutScanAsync(first, SteamFlow.Clean(manifestId: 3), build: 102);
        await EndAsync(first);

        var second = await _flow.StartAsync();
        var page = await OpenAsync(second);
        await UntilAsync(() => page.CanLaunch, "a title that can start");
    }

    [Fact]
    public async Task ARemovedAndInstalledTitleIsClassifiedAgain()
    {
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        var run = await InstalledAsync();
        var page = await OpenAsync(run);
        await UntilAsync(() => page.CanLaunch, "a title that can start");

        page.AskRemovalCommand.Execute(null);
        await page.RemoveCommand.ExecuteAsync(null);
        await UntilAsync(() => page.CanInstall, "the removed title");
        await RefusedAsync(run, SteamLaunchReason.NotInstalled);
        _flow.Offer(SteamFlow.WithSteamApi(), build: 101);
        await page.InstallCommand.ExecuteAsync(null);
        await UntilAsync(() => page.LaunchText == SteamTitleDetailsViewModel.NeedsDock, "the Dock path");

        await RefusedAsync(run, SteamLaunchReason.SteamApiFound);
    }

    // Starts the app and installs the title, up to the end of its scan.
    private async Task<SteamFlowRun> InstalledAsync()
    {
        var run = await _flow.StartAsync();
        await UntilAsync(() => run.Library.State.Titles.Any(title => title.AppId == AppId), "the synced title");
        Assert.True((await run.Library.InstallAsync(AppId, Token)).IsAccepted);
        await UntilAsync(() => run.Classifier.LatestOf(AppId) is { Failed: false } && !run.Classifier.IsScanning(AppId), "the scan");
        return run;
    }

    // Updates the title with a classifier that is gone before the update has finished, as when the app
    // ends between the two.
    private async Task UpdateWithoutScanAsync(SteamFlowRun run, SyntheticDepot depot, uint build)
    {
        _flow.Offer(depot, build);
        await run.Library.SyncAsync(Token);
        run.Classifier.Dispose();
        Assert.True((await run.Library.InstallAsync(AppId, Token)).IsAccepted);
        await UntilAsync(
            () => run.Library.State is { Downloads.Count: 0 } state && state.Titles.Single(title => title.AppId == AppId) is { IsUpdatePending: false },
            "the finished update");
    }

    // The title's page, shown, with the reads of its entries ended.
    private async Task<SteamTitleDetailsViewModel> OpenAsync(SteamFlowRun run)
    {
        var page = new SteamTitleDetailsViewModel(AppId, SteamFlow.Name, run.Services, _flow.Workspace.Log);
        page.NotifyShown();

        // Without a UI thread the read that showing started and the load's own read would run side by side.
        await page.ShownRead.WaitAsync(Token);
        await page.LoadAsync(Token);
        Pump();
        return page;
    }

    // Asks for the start as another part of the app could, whatever the page offers, and expects the
    // refusal with the reason and a session that heard nothing.
    private static async Task RefusedAsync(SteamFlowRun run, SteamLaunchReason reason)
    {
        await run.Controller.LaunchAsync(TitleId.Steam(AppId), Token);
        Assert.Equal(GameLaunchPhase.Refused, run.Controller.Phase);
        Assert.Contains(SteamLaunchDecision.TextOf(reason), run.Controller.Message, StringComparison.Ordinal);
        Assert.Empty(run.Session.Calls);
    }

    // Ends a run as iOS ends an app: nothing is saved any more.
    private static async Task EndAsync(SteamFlowRun run)
    {
        await run.Library.AbandonAsync();
        await run.DisposeAsync();
    }

    private void Pump() => _flow.Dispatcher.RunPending();

    // Runs what the parts posted to the UI thread until the condition holds. The time only ends a test
    // that would never finish.
    private async Task UntilAsync(Func<bool> condition, string what)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        while (true)
        {
            Pump();
            if (condition())
            {
                return;
            }

            try
            {
                await Task.Delay(5, timeout.Token);
            }
            catch (OperationCanceledException) when (!Token.IsCancellationRequested)
            {
                throw new TimeoutException($"The flow never showed {what}.");
            }
        }
    }
}

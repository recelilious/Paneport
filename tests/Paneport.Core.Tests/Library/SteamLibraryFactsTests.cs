// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Launch;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S8.6.1: what Steam said of a title is kept beside its manifests from the install to the removal,
// and a look at the library says in the log how much of it came.
public sealed class SteamLibraryFactsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SteamAppFacts Facts(string executable = "Bin\\GAME.exe") =>
        SteamFactsSamples.Facts(SteamFactsSamples.Option(executable)) with
        {
            Keys = new SteamCegKeys(SteamKeyState.Found, SteamKeyState.NotFound, SteamKeyState.NotFound),
        };

    private static SteamOwnedApp Offer(LibraryWorkspace workspace, SyntheticDepot depot, SteamAppFacts? facts, uint build = 100)
    {
        var app = workspace.Offer(depot, build: build) with { Facts = facts };
        workspace.Source.Apps = [app];
        return app;
    }

    private static async Task<SteamLibrary> InstallAsync(LibraryWorkspace workspace, StateWatcher watcher, SteamLibrary library)
    {
        await library.InstallAsync(AppId, CancellationToken.None);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        return library;
    }

    private static Task<InstalledSteamFacts?> ReadAsync(LibraryWorkspace workspace) =>
        InstalledSteamFactsFile.ReadAsync(new PhysicalFileSystem(), workspace.Folders.InstalledManifestsOf(AppId), Token);

    private static string FileOf(LibraryWorkspace workspace) =>
        Path.Combine(workspace.Folders.InstalledManifestsOf(AppId), InstalledSteamFactsFile.FileName);

    [Fact]
    public async Task TheFactsLieBesideTheManifestsFromTheInstallThroughAnUpdateToTheRemoval()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        depot.HasCustomExecutable = true;
        Offer(workspace, depot, Facts());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await InstallAsync(workspace, watcher, library);

        var installed = await ReadAsync(workspace);

        Assert.NotNull(installed);
        Assert.Equal(new InstalledSteamDepot(depot.DepotId, 1, true), Assert.Single(installed.Depots));
        Assert.Equal(Facts().Keys, installed.Steam.Keys);
        Assert.Equal("Bin\\GAME.exe", Assert.Single(installed.Steam.Launch).Executable);
        Assert.Equal(["bin/game.exe"], installed.Programs);
        Assert.Empty(installed.Folders);
        var choice = SteamProgramRule.Choose(installed.Steam.Launch, installed.Installed);
        Assert.Equal(new SteamProgram("bin/game.exe", "bin"), choice.Program);

        // The update has no file with the flag, and Steam says something else by then.
        Offer(workspace, Game(manifestId: 2, seed: 5), Facts("data\\a.pak"), build: 200);
        await library.SyncAsync(Token);
        await InstallAsync(workspace, watcher, library);
        var updated = await ReadAsync(workspace);

        Assert.NotNull(updated);
        Assert.Equal(new InstalledSteamDepot(depot.DepotId, 2, false), Assert.Single(updated.Depots));
        Assert.Equal("data\\a.pak", Assert.Single(updated.Steam.Launch).Executable);

        await library.RemoveAsync(AppId, Token);
        Assert.False(File.Exists(FileOf(workspace)));
    }

    // The queue saves its own copy of a download at a pause, so what the run took from Steam has to
    // reach it, or the commit would write the older facts beside the newer manifests.
    [Fact]
    public async Task ADownloadThatTookNewerManifestsKeepsWhatSteamSaidWithThemThroughAPause()
    {
        await using var workspace = new LibraryWorkspace();
        var older = Game();
        var newer = Game(manifestId: 2, seed: 5);
        newer.HasCustomExecutable = true;
        Offer(workspace, older, Facts());
        workspace.SetSession(SteamSessionState.Offline);
        var first = await workspace.StartAsync();
        await first.InstallAsync(AppId, Token);

        // By the time the download runs, Steam has a newer build and gives the older manifest no more.
        Offer(workspace, newer, Facts("data\\a.pak"), build: 200);
        workspace.Server.RefuseManifest(older.DepotId, 1, DepotContentFailure.NotGranted);
        var hold = workspace.Server.HoldFrom(3);
        workspace.LogOn();
        await hold.WhenEnteredAsync(1, Token);
        await first.PauseAsync(AppId);
        await first.AbandonAsync();
        hold.Release();

        var second = await workspace.StartAsync();
        using var watcher = new StateWatcher(second);
        await second.ResumeAsync(AppId, Token);
        await watcher.WhenAsync(state => state.IsFinished(AppId));
        var facts = await ReadAsync(workspace);

        Assert.NotNull(facts);
        Assert.Equal(new InstalledSteamDepot(newer.DepotId, 2, true), Assert.Single(facts.Depots));
        Assert.Equal("data\\a.pak", Assert.Single(facts.Steam.Launch).Executable);
    }

    [Theory]
    [InlineData(false, "ReplaceManifests")]
    [InlineData(false, "SteamFacts")]
    [InlineData(false, "AppManifest")]
    [InlineData(true, "ReplaceManifests")]
    [InlineData(true, "SteamFacts")]
    [InlineData(true, "AppManifest")]
    public async Task ACommitThatIsFinishedAtTheNextStartHasTheFactsToo(bool update, string stepName)
    {
        var step = Enum.Parse<CommitStep>(stepName);
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        if (update)
        {
            Offer(workspace, depot, Facts("bin\\old.exe"));
            workspace.LogOn();
            var before = await workspace.StartAsync();
            using var watcher = new StateWatcher(before);
            await InstallAsync(workspace, watcher, before);
            await before.DisposeAsync();
            depot = Game(manifestId: 2, seed: 5);
        }

        depot.HasCustomExecutable = true;
        Offer(workspace, depot, Facts(), build: 200);
        workspace.LogOn();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var killed = await workspace.StartAsync(async (at, token) =>
        {
            if (at == step)
            {
                reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });
        await killed.InstallAsync(AppId, Token);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(60), Token);
        await killed.AbandonAsync();

        workspace.SetSession(SteamSessionState.Offline);
        var second = await workspace.StartAsync();
        var facts = await ReadAsync(workspace);

        Assert.True(second.State.IsFinished(AppId));
        Assert.NotNull(facts);
        Assert.Equal(new InstalledSteamDepot(depot.DepotId, depot.ManifestId, true), Assert.Single(facts.Depots));
        Assert.Equal("Bin\\GAME.exe", Assert.Single(facts.Steam.Launch).Executable);
    }

    [Fact]
    public async Task ADownloadWithoutFactsGetsNoFileAlsoWhenItIsFinishedLater()
    {
        await using var workspace = new LibraryWorkspace();
        var depot = Game();
        Offer(workspace, depot, facts: null);
        workspace.LogOn();
        var hold = workspace.Server.HoldFrom(3);
        var first = await workspace.StartAsync();
        await first.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);
        await first.AbandonAsync();
        hold.Release();

        // The later version reads the facts, but the download had begun without them.
        Offer(workspace, depot, Facts());
        var second = await workspace.StartAsync();
        using var watcher = new StateWatcher(second);
        await watcher.WhenAsync(state => state.IsFinished(AppId));

        Assert.False(File.Exists(FileOf(workspace)));
        Assert.Null(await ReadAsync(workspace));
    }

    [Fact]
    public async Task AnUpdateWithoutFactsDeletesTheFileOfTheOlderManifests()
    {
        await using var workspace = new LibraryWorkspace();
        Offer(workspace, Game(), Facts());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await InstallAsync(workspace, watcher, library);
        Assert.True(File.Exists(FileOf(workspace)));

        Offer(workspace, Game(manifestId: 2, seed: 5), facts: null, build: 200);
        await library.SyncAsync(Token);
        await InstallAsync(workspace, watcher, library);
        await watcher.WhenAsync(state => !state.TitleOf(AppId)!.IsUpdatePending);

        Assert.False(File.Exists(FileOf(workspace)));
    }

    [Fact]
    public async Task ALookAtTheLibraryLogsThreeLinesWithoutANameOrAPath()
    {
        await using var workspace = new LibraryWorkspace();
        Offer(workspace, Game(), Facts("secret\\Lantern.exe"));
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);

        var lines = workspace.Log.Lines.Where(line => line.Message.Contains("launch options", StringComparison.Ordinal)
            || line.Message.StartsWith("Steam on ", StringComparison.Ordinal)).ToList();

        Assert.Equal(3, lines.Count);
        Assert.All(lines, line =>
        {
            Assert.Equal(Paneport.Core.Logging.LogLevel.Information, line.Level);
            Assert.DoesNotContain("Lantern", line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret", line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("4100000", line.Message, StringComparison.Ordinal);
        });
        Assert.StartsWith("Steam on 1 apps: 1 came whole", lines[0].Message, StringComparison.Ordinal);

        // The kept list does not hold the facts, so the next start says nothing of them.
        var cache = await File.ReadAllTextAsync(Directory.GetFiles(workspace.CacheFolder, "*", SearchOption.AllDirectories).Single(), Token);
        Assert.DoesNotContain("cegPublicKey", cache, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Lantern.exe", cache, StringComparison.Ordinal);
    }
}

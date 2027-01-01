// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S8.6.6: what the library answers to an install, an update or a resume while the session is not logged on. Only
// where no sign-in is kept does it ask for one (docs/design/library-and-downloads.md section 15).
public sealed class SteamLibrarySignInTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A library that is logged on, with one title that is not on the phone and a paused download of another.
    private static async Task<(SteamLibrary Library, StateWatcher Watcher)> WithAPausedDownloadAsync(LibraryWorkspace workspace)
    {
        workspace.Offer(Game());
        workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "Second Test App");
        workspace.LogOn();
        var library = await workspace.StartAsync();
        var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);
        await library.PauseAsync(OtherAppId);
        hold.Release();
        return (library, watcher);
    }

    private static async Task<SteamDownload> WaitingAsync(StateWatcher watcher, DownloadWait waitsFor) =>
        (await watcher.WhenAsync(state => state.DownloadOf(OtherAppId)?.WaitsFor == waitsFor)).DownloadOf(OtherAppId)!;

    // As the library source of Paneport.Steam does without a session.
    private static void CutOff(LibraryWorkspace workspace, SteamSessionState state, bool? saved)
    {
        workspace.Source.AppFailure = SteamStepException.Of(() => SteamTexts.SignInFirst);
        workspace.Steam.Status = new(state, saved, SteamTransport.None, Problem: null);
    }

    [Theory]
    [InlineData(SteamSessionState.SignedOut)]
    [InlineData(SteamSessionState.Offline)]
    public async Task WithoutAKeptSignInARequestNeedsOneAndNothingIsQueued(SteamSessionState state)
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        CutOff(workspace, state, saved: false);

        var install = await library.InstallAsync(AppId, Token);
        var resume = await library.ResumeAsync(OtherAppId, Token);

        Assert.Equal((false, SteamNeed.SignIn, LibraryTexts.NotSignedIn), (install.IsAccepted, install.Needs, install.Message));
        Assert.Equal(install, resume);
        Assert.Null(library.State.DownloadOf(AppId));
        Assert.Equal(InstallStatus.Paused, library.State.DownloadOf(OtherAppId)!.Status);
    }

    // The last one is an app that starts and has yet to look for a kept sign-in. A resume waits in the queue.
    [Theory]
    [InlineData(SteamSessionState.Connecting, true)]
    [InlineData(SteamSessionState.Reconnecting, true)]
    [InlineData(SteamSessionState.Offline, true)]
    [InlineData(SteamSessionState.SignedOut, null)]
    public async Task WithAKeptSignInAnInstallNeedsTheConnectionAndAResumeWaitsForIt(SteamSessionState state, bool? saved)
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        CutOff(workspace, state, saved);

        var install = await library.InstallAsync(AppId, Token);
        var resume = await library.ResumeAsync(OtherAppId, Token);

        Assert.Equal((false, SteamNeed.Connection, LibraryTexts.SteamNotReached), (install.IsAccepted, install.Needs, install.Message));
        Assert.Equal(InstallAnswer.Accepted with { Needs = SteamNeed.Connection }, resume);
        Assert.Equal(InstallStatus.Queued, library.State.DownloadOf(OtherAppId)!.Status);
    }

    public static TheoryData<SteamSessionState, bool?, string?, DownloadWait, string> Waits => new()
    {
        // The app has yet to look for a kept sign-in, or connects with it.
        { SteamSessionState.SignedOut, null, null, DownloadWait.Connection, "Connecting to Steam" },
        { SteamSessionState.Connecting, true, null, DownloadWait.Connection, "Connecting to Steam" },
        { SteamSessionState.LoggingOn, true, null, DownloadWait.Connection, "Connecting to Steam" },
        { SteamSessionState.Reconnecting, true, "Made up.", DownloadWait.Connection, "Connecting to Steam" },

        // The player signs in anew already.
        { SteamSessionState.SigningIn, true, null, DownloadWait.Connection, "Connecting to Steam" },

        // It gave up, another client took the session, or the player left a new sign-in.
        { SteamSessionState.Offline, true, "Made up.", DownloadWait.NewTry, "Not connected to Steam" },
        { SteamSessionState.SignedOut, true, "Made up.", DownloadWait.NewTry, "Not connected to Steam" },
        { SteamSessionState.SignedOut, true, null, DownloadWait.NewTry, "Not connected to Steam" },

        // Steam refused the sign-in that was kept, or it could not be read.
        { SteamSessionState.SignedOut, false, "Made up.", DownloadWait.SignIn, "Sign in to Steam again" },
        { SteamSessionState.Offline, false, "Made up.", DownloadWait.SignIn, "Sign in to Steam again" },
        { SteamSessionState.SigningIn, false, null, DownloadWait.SignIn, "Sign in to Steam again" },

        // A sign-out is under way.
        { SteamSessionState.SigningOut, true, null, DownloadWait.SignIn, "Sign in to Steam again" },
    };

    [Theory]
    [MemberData(nameof(Waits))]
    public async Task ADownloadInTheQueueSaysWhatOfTheSessionItWaitsFor(
        SteamSessionState state, bool? saved, string? problem, DownloadWait waitsFor, string note)
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        workspace.SetSession(SteamSessionState.Connecting);
        await library.ResumeAsync(OtherAppId, Token);

        workspace.Steam.Status = new(state, saved, SteamTransport.None, problem);
        var waiting = await WaitingAsync(watcher, waitsFor);
        Assert.Equal((InstallStatus.Queued, note), (waiting.Status, waiting.Note));

        // A game that runs is the nearer reason.
        await using (await library.HoldAsync("Made up.", Token))
        {
            Assert.Equal("Made up.", (await WaitingAsync(watcher, DownloadWait.None)).Note);
        }

        await WaitingAsync(watcher, waitsFor);
    }

    // What Steam granted the download before still arrives.
    [Theory]
    [InlineData(SteamSessionState.Reconnecting, true, DownloadWait.Connection)]
    [InlineData(SteamSessionState.Offline, true, DownloadWait.NewTry)]
    [InlineData(SteamSessionState.SignedOut, false, DownloadWait.SignIn)]
    public async Task ARunningDownloadWaitsForTheSessionOnceAFetchNeedsIt(
        SteamSessionState state, bool saved, DownloadWait waitsFor)
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, CancellationToken.None);
        await hold.WhenEnteredAsync(ChunkFetcher.Workers, Token);

        workspace.Steam.Status = new(state, saved, SteamTransport.None, "Made up.");
        var before = (await watcher.WhenQueueAsync(static views => views.Count == 1))[0];
        workspace.Server.GoOffline();
        hold.Release();

        // All of them: one that fails only after the logon waits for the clock instead.
        await watcher.WhenQueueAsync(static views => views[0].Waiters == ChunkFetcher.Workers);
        var waiting = (await watcher.WhenAsync(state => state.DownloadOf(AppId)?.WaitsFor == waitsFor)).DownloadOf(AppId)!;
        workspace.Server.ComeBack();
        workspace.LogOn();
        await watcher.WhenAsync(static state => state.IsFinished(AppId), "the end after the logon");

        Assert.Equal((DownloadWait.None, null), (before.WaitsFor, before.Note));
        Assert.Equal(
            (InstallStatus.Downloading, DownloadTexts.WaitingFor(waitsFor)), (waiting.Status, waiting.Note));
    }

    // Steam refused the sign-in that was kept while two downloads waited, and the player signs in for one of them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterTheSignInAllOfTheAccountGoOnAndOfAnotherAccountOnlyTheOneThatWasTapped(bool another)
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(AppId, Token);
        await hold.WhenEnteredAsync(1, Token);
        await library.PauseAsync(AppId);
        hold.Release();
        workspace.SetSession(SteamSessionState.Connecting);
        await library.ResumeAsync(AppId, Token);
        await library.ResumeAsync(OtherAppId, Token);
        workspace.Steam.Status = new(SteamSessionState.SignedOut, SignInSaved: false, SteamTransport.None, "Made up.");

        Assert.Equal(SteamNeed.SignIn, (await library.ResumeAsync(AppId, Token)).Needs);
        workspace.SetSession(SteamSessionState.LoggingOn);
        if (another)
        {
            workspace.Steam.RaiseAccountChanged();
        }

        workspace.LogOn();
        Assert.Equal(InstallAnswer.Accepted, await library.ResumeAsync(AppId, Token));

        await watcher.WhenAsync(static state => state.IsFinished(AppId));
        if (another)
        {
            var left = library.State.DownloadOf(OtherAppId)!;
            Assert.Equal((InstallStatus.Paused, "Signed out of Steam"), (left.Status, left.Note));
        }
        else
        {
            await watcher.WhenAsync(static state => state.IsFinished(OtherAppId));
        }
    }

    [Fact]
    public async Task ASessionThatIsLoggedOnKeepsWhatSteamSaysOfAFailure()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        workspace.Source.AppFailure = new SteamStepException("Made up.");

        Assert.Equal(InstallAnswer.Refused("Made up."), await library.InstallAsync(AppId, Token));
    }

    // The player signs in with another account from the page of a download: what the last account left is still
    // being forgotten when the download goes on.
    [Fact]
    public async Task ARequestThatComesWithALogonWaitsUntilTheLastAccountIsForgotten()
    {
        await using var workspace = new LibraryWorkspace();
        var files = new FailingFileSystem();
        workspace.Files = files;
        var (library, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        using var reached = new ManualResetEventSlim();
        using var goesOn = new ManualResetEventSlim();
        files.BeforeDelete = path =>
        {
            if (Path.GetFileName(path) == SteamLibraryCache.FileName)
            {
                reached.Set();
                goesOn.Wait(TimeSpan.FromSeconds(30));
            }
        };
        workspace.SetSession(SteamSessionState.LoggingOn);
        workspace.Steam.RaiseAccountChanged();
        workspace.LogOn();
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Token));

        var resuming = library.ResumeAsync(OtherAppId, Token);
        var installing = library.InstallAsync(AppId, Token);
        Assert.False(resuming.IsCompleted || installing.IsCompleted);
        goesOn.Set();

        Assert.Equal((InstallAnswer.Accepted, InstallAnswer.Accepted), (await resuming, await installing));
    }

    // What the last account left is still in the queue when the next one is logged on.
    [Fact]
    public async Task NoDownloadOfTheLastAccountBeginsWithTheNextOne()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        workspace.SetSession(SteamSessionState.LoggingOn);
        await library.ResumeAsync(OtherAppId, Token);
        using var reached = new ManualResetEventSlim();
        using var goesOn = new ManualResetEventSlim();
        var stopped = 0;
        library.Changed += (_, _) =>
        {
            if (Interlocked.Exchange(ref stopped, 1) == 0)
            {
                reached.Set();
                goesOn.Wait(TimeSpan.FromSeconds(30));
            }
        };
        var hold = workspace.Server.HoldFrom(1);

        workspace.Steam.RaiseAccountChanged();
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Token));
        workspace.LogOn();

        await Assert.ThrowsAsync<TimeoutException>(
            () => hold.WhenEnteredAsync(1, Token).WaitAsync(TimeSpan.FromMilliseconds(300), Token));
        goesOn.Set();
        var left = (await watcher.WhenAsync(
            static state => state.DownloadOf(OtherAppId) is { Status: InstallStatus.Paused })).DownloadOf(OtherAppId)!;
        Assert.Equal("Signed out of Steam", left.Note);
        hold.Release();
    }

    // A page hears of the logon in the same moment as the library does, and may be the first.
    [Fact]
    public async Task ARequestBeforeTheLibraryHasHeardOfTheLogonIsAccepted()
    {
        await using var workspace = new LibraryWorkspace();
        SteamLibrary? library = null;
        Task<InstallAnswer>? resuming = null;
        workspace.Steam.StatusChanged += (_, _) =>
        {
            if (library is not null && workspace.Steam.Status.State == SteamSessionState.LoggedOn)
            {
                resuming = library.ResumeAsync(OtherAppId, CancellationToken.None);
            }
        };
        var (started, watcher) = await WithAPausedDownloadAsync(workspace);
        using var _ = watcher;
        await started.SignOutAsync(Token);
        workspace.SetSession(SteamSessionState.SignedOut);
        library = started;

        workspace.LogOn();

        Assert.Equal(InstallAnswer.Accepted, await resuming!);
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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

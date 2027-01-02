// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.9 and S7.1.6: the sign-out that nothing can undo while it runs, that tells what it could not
// delete, and that stops what it can without waiting for a commit; and the logon of another
// account, which forgets what the last one had before the new one is used.
public sealed class SteamLibrarySignOutTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string CachePath(LibraryWorkspace workspace) => Path.Combine(workspace.CacheFolder, SteamLibraryCache.FileName);

    private static void OfferTwo(LibraryWorkspace workspace)
    {
        workspace.Offer(Game());
        workspace.Offer(new SyntheticDepot(OtherAppId + 1, 1).AddFile("main.bin", 2500, 7), OtherAppId, "Second Test App", "Second Test App");
    }

    // A library that has synced, with the second title downloading and held open.
    private static async Task<(SteamLibrary Library, StateWatcher Watcher, ServerHold Hold)> DownloadingAsync(LibraryWorkspace workspace)
    {
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        var hold = workspace.Server.HoldFrom(1);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await hold.WhenEnteredAsync(1, Token);
        return (library, watcher, hold);
    }

    [Fact]
    public async Task AFailedDeleteOfTheSavedSignInIsToldAfterEverythingElseWasDone()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher, hold) = await DownloadingAsync(workspace);
        using var _ = watcher;
        workspace.Steam.SignOutFailure = new InvalidOperationException("A keychain that refuses.");

        var failure = await Assert.ThrowsAsync<IOException>(() => library.SignOutAsync(Token));
        hold.Release();

        Assert.Equal(LibraryTexts.SignInNotDeleted, failure.Message);
        Assert.False(File.Exists(CachePath(workspace)));
        Assert.Equal(InstallStatus.Paused, library.State.DownloadOf(OtherAppId)!.Status);
        Assert.Null(library.State.TitleOf(OtherAppId));

        // Signing out again deletes what is left.
        workspace.Steam.SignOutFailure = null;
        await library.SignOutAsync(Token);
        Assert.Equal(2, workspace.Steam.SignOutCalls);
    }

    [Fact]
    public async Task AFailedDeleteOfTheCacheIsToldAndTheNextSignOutDeletesIt()
    {
        await using var workspace = new LibraryWorkspace();
        var files = new FailingFileSystem();
        workspace.Files = files;
        var (library, watcher, hold) = await DownloadingAsync(workspace);
        using var _ = watcher;
        files.BeforeDelete = path =>
        {
            if (path == CachePath(workspace))
            {
                throw new IOException("A file that is locked.");
            }
        };

        var failure = await Assert.ThrowsAsync<IOException>(() => library.SignOutAsync(Token));
        hold.Release();

        Assert.Equal(LibraryTexts.ListNotDeleted, failure.Message);
        Assert.Equal(1, workspace.Steam.SignOutCalls);
        Assert.True(File.Exists(CachePath(workspace)));
        files.BeforeDelete = null;
        await library.SignOutAsync(Token);
        Assert.False(File.Exists(CachePath(workspace)));
    }

    [Fact]
    public async Task WhenBothDeletesFailTheSavedSignInIsTheOneThatIsTold()
    {
        await using var workspace = new LibraryWorkspace();
        var files = new FailingFileSystem();
        workspace.Files = files;
        var (library, watcher, hold) = await DownloadingAsync(workspace);
        using var _ = watcher;
        files.BeforeDelete = _ => throw new IOException("A file that is locked.");
        workspace.Steam.SignOutFailure = new InvalidOperationException("A keychain that refuses.");

        var failure = await Assert.ThrowsAsync<IOException>(() => library.SignOutAsync(Token));
        hold.Release();

        Assert.Equal(LibraryTexts.SignInNotDeleted, failure.Message);
    }

    // The app can end right after the saved sign-in is gone, and the next start must not show the list.
    [Fact]
    public async Task ASignOutThatIsCutShortAfterTheSavedSignInWentLeavesNoList()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var first = await workspace.StartAsync();
        using (var watcher = new StateWatcher(first))
        {
            await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        }

        await first.SyncAsync(Token);
        Assert.True(File.Exists(CachePath(workspace)));

        // What the storage holds at the moment in which the saved sign-in is gone. The real service
        // says so before it waits for the logoff.
        byte[]? left = null;
        workspace.Steam.StatusChanged += (_, _) =>
        {
            if (workspace.Steam.Status.SignInSaved == false)
            {
                left = File.Exists(CachePath(workspace)) ? File.ReadAllBytes(CachePath(workspace)) : null;
            }
        };
        await first.SignOutAsync(Token);
        await first.DisposeAsync();

        // The next start finds that state.
        if (left is not null)
        {
            await File.WriteAllBytesAsync(CachePath(workspace), left, Token);
        }

        var second = await workspace.StartAsync();

        Assert.True(workspace.Steam.Status is { State: SteamSessionState.SignedOut, SignInSaved: false });
        Assert.Empty(second.State.Titles);
    }

    // The steps delete what belongs to the titles, such as their covers, and a page must not ask for it again.
    [Fact]
    public async Task TheListIsGoneBeforeTheStepsOfASignOutRun()
    {
        await using var workspace = new LibraryWorkspace();
        workspace.Offer(Game());
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        SteamLibraryState? seen = null;
        library.AddSignOutStep(_ =>
        {
            seen = library.State;
            return Task.CompletedTask;
        });
        Assert.NotNull(library.State.TitleOf(AppId));

        await library.SignOutAsync(Token);

        Assert.Empty(seen!.Titles);
    }

    [Fact]
    public async Task WhileASignOutRunsNoSyncStartsNoInstallIsQueuedAndNoDownloadIsResumed()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher, hold) = await DownloadingAsync(workspace);
        using var _ = watcher;
        var syncs = workspace.Source.SyncCount;
        var inside = new List<string>();
        library.AddSignOutStep(async _ =>
        {
            workspace.Source.RaiseLicensesChanged();
            await library.SyncAsync(Token);
            inside.Add(await AnswerOf(library.InstallAsync(AppId, Token)));
            inside.Add(await AnswerOf(library.ResumeAsync(OtherAppId, Token)));
            inside.Add($"{workspace.Source.SyncCount - syncs} syncs, {library.State.DownloadOf(OtherAppId)?.Status}");
        });

        await library.SignOutAsync(Token);
        hold.Release();

        Assert.Equal([LibraryTexts.NotSignedIn, LibraryTexts.NotSignedIn, "0 syncs, Paused"], inside);
        Assert.False(File.Exists(CachePath(workspace)));
        Assert.Null(library.State.TitleOf(OtherAppId));
        Assert.Equal(syncs, workspace.Source.SyncCount);

        // The next logon opens the gate again.
        workspace.LogOn();
        await watcher.WhenAsync(state => state.TitleOf(OtherAppId) is { IsOwned: true });
        Assert.True((await library.InstallAsync(AppId, Token)).IsAccepted);
    }

    private static async Task<string> AnswerOf(Task<InstallAnswer> request)
    {
        var answer = await request;
        return answer.IsAccepted ? "accepted" : answer.Message!;
    }

    [Fact]
    public async Task AnInstallThatWaitsForSteamWhileTheSignOutBeginsIsRefusedAndNotQueued()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        workspace.Source.AppGate = gate;
        var installing = library.InstallAsync(OtherAppId, Token);
        await Task.Yield();
        Assert.False(installing.IsCompleted);

        await library.SignOutAsync(Token);
        gate.SetResult();
        var answer = await installing;

        Assert.False(answer.IsAccepted);
        Assert.Equal(LibraryTexts.NotSignedIn, answer.Message);
        Assert.Empty(library.Queue.Snapshot());
    }

    [Fact]
    public async Task AnInstallThatWaitsAcrossASignOutAndTheNextLogonIsRefused()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);

        // The install has asked Steam and waits for the settings, its last step before the queue.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        workspace.UserDefaults.LoadGate = gate;
        var installing = library.InstallAsync(OtherAppId, Token);
        Assert.False(installing.IsCompleted);

        await library.SignOutAsync(Token);
        workspace.LogOn();
        gate.SetResult();
        var answer = await installing;

        Assert.False(answer.IsAccepted);
        Assert.Equal(LibraryTexts.NotSignedIn, answer.Message);
        Assert.Empty(library.Queue.Snapshot());
    }

    [Fact]
    public async Task ASignOutWithACancelledTokenStillStopsTheActiveDownloadAndSignsOff()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher, hold) = await DownloadingAsync(workspace);
        using var _ = watcher;
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await library.SignOutAsync(cancelled.Token);
        hold.Release();

        var download = library.State.DownloadOf(OtherAppId)!;
        Assert.Equal(InstallStatus.Paused, download.Status);
        Assert.Equal(DownloadTexts.SignedOut, download.Note);
        Assert.Equal(1, workspace.Steam.SignOutCalls);
        Assert.False(File.Exists(CachePath(workspace)));
    }

    [Fact]
    public async Task ASignOutDoesNotWaitForACommitThatHasBegun()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var library = await workspace.StartAsync(async (step, token) =>
        {
            if (step == CommitStep.MoveFiles)
            {
                reached.TrySetResult();
                await go.Task.WaitAsync(token);
            }
        });
        using var watcher = new StateWatcher(library);
        await library.InstallAsync(OtherAppId, CancellationToken.None);
        await reached.Task.WaitAsync(Token);

        // The commit is held, and the sign-out ends all the same: the session is signed off.
        await library.SignOutAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.Equal(1, workspace.Steam.SignOutCalls);
        go.SetResult();

        await watcher.WhenAsync(state => state.IsFinished(OtherAppId));
    }

    [Fact]
    public async Task AnotherAccountPausesTheDownloadsForgetsTheListAndTheCacheAndStartsNoSyncBeforeItsLogon()
    {
        await using var workspace = new LibraryWorkspace();
        var (library, watcher, hold) = await DownloadingAsync(workspace);
        using var _ = watcher;
        var syncs = workspace.Source.SyncCount;

        workspace.Steam.RaiseAccountChanged();
        await library.Forgetting;
        hold.Release();

        Assert.Equal(DownloadTexts.SignedOut, library.State.DownloadOf(OtherAppId)!.Note);
        Assert.Null(library.State.SyncedAt);
        Assert.Equal(syncs, workspace.Source.SyncCount);
        await library.SyncAsync(Token);
        Assert.Equal(syncs, workspace.Source.SyncCount);
        Assert.False((await library.ResumeAsync(OtherAppId, Token)).IsAccepted);
        Assert.False(File.Exists(CachePath(workspace)));
        Assert.Null(library.State.TitleOf(AppId));

        // The new account logs on: the gate opens, and its own list arrives.
        workspace.SetSession(SteamSessionState.Connecting);
        workspace.LogOn();
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        Assert.Equal(syncs + 1, workspace.Source.SyncCount);
        Assert.True((await library.ResumeAsync(OtherAppId, Token)).IsAccepted);
    }

    [Fact]
    public async Task ASubscriberOfChangedThatThrowsDoesNotStopTheSync()
    {
        await using var workspace = new LibraryWorkspace();
        OfferTwo(workspace);
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);
        await watcher.WhenAsync(state => state.SyncedAt is not null && !state.IsSyncing);
        library.Changed += (_, _) => throw new InvalidOperationException("A page that fails.");

        await library.SyncAsync(Token);
        await library.SyncAsync(Token);

        Assert.Equal(3, workspace.Source.SyncCount);
        Assert.False(library.State.IsSyncing);
        Assert.Contains(workspace.Log.Lines, line => line.Message.Contains("InvalidOperationException", StringComparison.Ordinal));
    }
}

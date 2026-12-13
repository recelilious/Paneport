// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Library;

// S7.1.1: the sync chain on its own, over fakes: what ends it, and what turns its requests away.
public sealed class LibrarySyncTests : IAsyncDisposable
{
    private readonly LibraryWorkspace _workspace = new();
    private readonly FakeLibrarySource _source = new();
    private readonly List<string> _published = [];
    private LibrarySync? _sync;
    private bool _publishFails;

    public async ValueTask DisposeAsync()
    {
        _sync?.Dispose();
        await _workspace.DisposeAsync();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LibrarySync Create()
    {
        var files = new PhysicalFileSystem();
        _source.Apps = [AppOf(AppId, "Lantern Test App", "Lantern Test App", 100, Game())];

        // The queue is only asked about installed titles, and none is installed here.
        _sync = new LibrarySync(
            _source,
            new OwnedApps(),
            new InstalledLibrary(new InstalledTitles(_workspace.Folders, files, _workspace.Log), _workspace.Log),
            queue: null!,
            new SteamLibraryCache(_workspace.CacheFolder, files, _workspace.Log),
            _workspace.Settings,
            _workspace.Clock,
            _workspace.Log,
            Publish,
            _ => Task.CompletedTask);
        return _sync;
    }

    private void Publish()
    {
        _published.Add("published");
        if (_publishFails)
        {
            throw new InvalidOperationException("A subscriber that fails.");
        }
    }

    [Fact]
    public async Task AChainThatEndsWithAnExceptionDoesNotStopTheNextRequest()
    {
        var sync = Create();
        _publishFails = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => sync.Request());
        _publishFails = false;
        await sync.Request().WaitAsync(TimeSpan.FromSeconds(30), Token);

        // The first request faulted before it asked Steam; the second one ran.
        Assert.Equal(1, _source.SyncCount);
    }

    [Fact]
    public async Task AClosedGateTurnsRequestsAwayUntilItIsOpened()
    {
        var sync = Create();
        sync.Close();

        await sync.Request();
        Assert.Equal(0, _source.SyncCount);
        Assert.True(sync.IsClosed);

        sync.Open();
        await sync.Request();
        Assert.Equal(1, _source.SyncCount);
    }

    [Fact]
    public async Task ACancelRightAfterARequestAlwaysReachesTheSync()
    {
        // The source never answers, so a sync that the cancel misses would never end. The worker of
        // the sync may begin before or after the cancel; many rounds meet both.
        var sync = Create();
        _source.SyncGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        for (var round = 0; round < 300; round++)
        {
            var chain = sync.Request();
            await sync.CancelAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);
            Assert.True(chain.IsCompletedSuccessfully);
        }
    }

    [Fact]
    public async Task ClosingTheGateDropsTheRequestForAnotherRunAndTheSyncThatIsRunningEndsWithTheCancel()
    {
        var sync = Create();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.SyncGate = gate;
        var first = sync.Request();
        _ = sync.Request();

        sync.Close();
        await sync.CancelAsync(Token);
        await first.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.InRange(_source.SyncCount, 0, 1);
        Assert.False(File.Exists(Path.Combine(_workspace.CacheFolder, SteamLibraryCache.FileName)));
    }
}

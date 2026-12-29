// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Covers;
using Paneport.Core.Steam;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Covers;

/// <summary>Loading covers, keeping them on the disk and deleting them, in a folder of the test's own.</summary>
public sealed class CoverStoreTests : IDisposable
{
    private const uint App = 4_100_000_100;
    private const string File = "library_600x900_2x.jpg";

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    private readonly TemporaryFolder _caches = new();
    private readonly FakeCoverSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly RecordingLog _log = new();
    private readonly List<CoverStore> _stores = [];
    private bool _mayLoad = true;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder => _caches.FileOf(CoverStore.FolderName);

    private string[] Kept => Directory.Exists(Folder)
        ? [.. Directory.GetFiles(Folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)]
        : [];

    public void Dispose()
    {
        foreach (var store in _stores)
        {
            store.Dispose();
        }

        _caches.Dispose();
    }

    [Fact]
    public void ATitleWithoutANameHasNoCover()
    {
        var store = Store();

        Assert.Null(store.Of(App, null));
        Assert.Null(store.Of(App, "../cover.jpg"));
        Assert.Equal(store.Of(App, File), store.Of(App, File));
        Assert.NotEqual(store.Of(App, File), store.Of(App + 1, File));
        Assert.Equal(nameof(TitleCover), store.Of(App, File)!.ToString());
    }

    [Fact]
    public async Task ACoverIsLoadedOnceAndThenKept()
    {
        var store = Store();

        var path = await OpenAsync(store);

        Assert.Equal(Path.Combine(Folder, "4100000100-library_600x900_2x.jpg"), path);
        Assert.Equal(FakeCoverSource.Picture(), await System.IO.File.ReadAllBytesAsync(path!, Token));
        Assert.Equal(path, await OpenAsync(store));
        Assert.Equal(path, await OpenAsync(Store()));
        Assert.Equal((App, File, CoverStore.FileLimit), Assert.Single(_source.Requests));
    }

    [Fact]
    public async Task ACoverInAFolderOfTheServerIsOneFileHere()
    {
        var path = await OpenAsync(Store(), file: "0123456789abcdef0123456789abcdef01234567/library_600x900.jpg");

        Assert.Equal(["4100000100-0123456789abcdef0123456789abcdef01234567-library_600x900.jpg"], Kept);
        Assert.Equal(Folder, Path.GetDirectoryName(path));
    }

    [Fact]
    public async Task TwoWhoAskAtOnceCauseOneLoad()
    {
        var gate = Gate();
        _source.Answer = (_, _) => gate.Task;
        var store = Store();

        var first = OpenAsync(store);
        var second = OpenAsync(store);
        await Until(() => _source.Requests.Count == 1);
        gate.SetResult(FakeCoverSource.Picture());

        Assert.Equal(await first, await second);
        Assert.NotNull(await first);
        Assert.Single(_source.Requests);
    }

    [Fact]
    public async Task NoMoreThanFourLoadsRunAtOnce()
    {
        var running = 0;
        var most = 0;
        var gate = Gate();
        _source.Answer = async (_, _) =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref most, now);
            var bytes = await gate.Task;
            Interlocked.Decrement(ref running);
            return bytes;
        };
        var store = Store();

        var loads = Enumerable.Range(0, 9).Select(at => OpenAsync(store, App + (uint)at)).ToList();
        await Until(() => Volatile.Read(ref running) == CoverStore.LoadsAtOnce);
        Assert.Equal(CoverStore.LoadsAtOnce, _source.Requests.Count);
        gate.SetResult(FakeCoverSource.Picture());

        Assert.All(await Task.WhenAll(loads), Assert.NotNull);
        Assert.Equal(CoverStore.LoadsAtOnce, most);
        Assert.Equal(9, _source.Requests.Count);
    }

    [Fact]
    public async Task ARequestThatIsGivenUpBeforeItsTurnIsNeverLoaded()
    {
        var gate = Gate();
        _source.Answer = (_, _) => gate.Task;
        var store = Store();
        var running = Enumerable.Range(0, 4).Select(at => OpenAsync(store, App + (uint)at)).ToList();
        await Until(() => _source.Requests.Count == 4);

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = store.Of(App + 4, File)!.OpenAsync(cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        gate.SetResult(FakeCoverSource.Picture());
        await Task.WhenAll(running);
        await OpenAsync(store, App + 5);

        Assert.DoesNotContain(_source.Requests, request => request.AppId == App + 4);
        Assert.Equal(5, _source.Requests.Count);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task ALoadThatHasBegunIsKeptAlsoWhenNobodyWaitsForIt()
    {
        var gate = Gate();
        _source.Answer = (_, _) => gate.Task;
        var store = Store();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = store.Of(App, File)!.OpenAsync(cancel.Token);
        await Until(() => _source.Requests.Count == 1);

        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        gate.SetResult(FakeCoverSource.Picture());

        await Until(() => Kept is ["4100000100-library_600x900_2x.jpg"]);
    }

    [Fact]
    public async Task AFailureIsLeftAloneForTenMinutes()
    {
        _source.Answer = Fails;
        var store = Store();
        Assert.Null(await OpenAsync(store));

        _time.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.Null(await OpenAsync(store));
        Assert.Single(_source.Requests);

        _time.Advance(TimeSpan.FromSeconds(1));
        _source.Answer = Gives(FakeCoverSource.Picture());
        Assert.NotNull(await OpenAsync(store));
        Assert.Equal(2, _source.Requests.Count);
    }

    [Fact]
    public async Task TryAgainAsksAtOnceForWhatFailed()
    {
        _source.Answer = Fails;
        var store = Store();
        var before = store.Of(App, File);
        Assert.Null(await OpenAsync(store));

        store.TryAgain();

        Assert.NotEqual(before, store.Of(App, File));
        _source.Answer = Gives(FakeCoverSource.Picture());
        Assert.NotNull(await OpenAsync(store));
        Assert.Equal(2, _source.Requests.Count);
    }

    [Fact]
    public async Task TryAgainChangesNothingWhenNothingFailed()
    {
        var store = Store();
        await OpenAsync(store);
        var before = store.Of(App, File);

        store.TryAgain();

        Assert.Equal(before, store.Of(App, File));
        Assert.Equal(0, store.Round);
    }

    [Fact]
    public async Task WhatTheServerDoesNotHaveStaysAway()
    {
        _source.Answer = Gives(null);
        var store = Store();
        Assert.Null(await OpenAsync(store));
        Assert.Null(await OpenAsync(store, App + 1));

        store.TryAgain();
        _time.Advance(TimeSpan.FromHours(1));

        Assert.Null(await OpenAsync(store));
        Assert.Equal(2, _source.Requests.Count);
        Assert.Equal("The server has no file for a cover.", Assert.Single(_log.Lines).Message);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("empty")]
    [InlineData("too large")]
    public async Task ABodyThatIsNoCoverIsAFailureAndLeavesNoFile(string body)
    {
        _source.Answer = Gives(body switch
        {
            "text" => "<html></html>"u8.ToArray(),
            "empty" => [],
            _ => FakeCoverSource.Picture(CoverStore.FileLimit + 1),
        });
        var store = Store();

        Assert.Null(await OpenAsync(store));
        Assert.Null(await OpenAsync(store));

        Assert.Single(_source.Requests);
        Assert.Empty(Kept);
        Assert.Single(_log.Lines);
    }

    [Fact]
    public async Task APngIsACover()
    {
        _source.Answer = Gives([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1]);

        Assert.NotNull(await OpenAsync(Store()));
    }

    [Fact]
    public async Task ALoadThatTakesTwentySecondsFails()
    {
        _source.Answer = async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return null;
        };
        var store = Store();
        var load = OpenAsync(store);
        await Until(() => _source.Requests.Count == 1);

        _time.Advance(TimeSpan.FromSeconds(19));
        Assert.False(load.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Null(await load);
        Assert.Null(await OpenAsync(store));
        Assert.Single(_source.Requests);
        Assert.StartsWith("A cover could not be loaded: ", Assert.Single(_log.Lines).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingIsLoadedWhileNoLoadMayBeginAndNothingCountsAsFailed()
    {
        var store = Store();
        var kept = await OpenAsync(store);
        _mayLoad = false;

        Assert.Null(await OpenAsync(store, App + 1));
        Assert.Equal(kept, await OpenAsync(store));
        Assert.Single(_source.Requests);

        _mayLoad = true;
        Assert.NotNull(await OpenAsync(store, App + 1));
        Assert.Empty(_log.Lines);
    }

    // A row asks once, so it has to hear when the game that held its cover back did not start.
    [Fact]
    public async Task TryAgainAsksForWhatNoLoadMightBeginFor()
    {
        var store = Store();
        _mayLoad = false;
        Assert.Null(await OpenAsync(store));
        Assert.Equal(0, store.Round);
        _mayLoad = true;

        store.TryAgain();
        Assert.Equal(1, store.Round);

        store.TryAgain();
        Assert.Equal(1, store.Round);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task TheCoversThatWereNotShownForTheLongestTimeGoFirst()
    {
        var store = SmallStore();
        await OpenEachAsync(store, 0, 1, 2);
        await OpenEachAsync(store, 0);

        await OpenEachAsync(store, 3);

        Assert.Equal(Names(0, 2, 3), Kept);
    }

    [Fact]
    public async Task TheFolderNeverHoldsMoreThanItsLimit()
    {
        var store = SmallStore();

        for (var at = 0; at < 12; at++)
        {
            await OpenEachAsync(store, at);
            Assert.True(new DirectoryInfo(Folder).GetFiles().Sum(file => file.Length) <= 1000);
        }

        Assert.Contains(Names(11)[0], Kept);
    }

    [Fact]
    public async Task WhatAnEndedRunLeftGoesWithTheFirstWrite()
    {
        Directory.CreateDirectory(Folder);
        await System.IO.File.WriteAllBytesAsync(Path.Combine(Folder, "old.jpg.part"), new byte[10], Token);

        await OpenAsync(Store());

        Assert.Equal(Names(0), Kept);
    }

    [Fact]
    public async Task AKeptFileThatIsNoPictureIsLoadedAgain()
    {
        Directory.CreateDirectory(Folder);
        await System.IO.File.WriteAllBytesAsync(Path.Combine(Folder, Names(0)[0]), new byte[100], Token);

        var path = await OpenAsync(Store());

        Assert.Equal(FakeCoverSource.Picture(), await System.IO.File.ReadAllBytesAsync(path!, Token));
        Assert.Single(_source.Requests);
    }

    [Fact]
    public async Task AFileThatTheDeviceCannotReadGoesAndCountsAsAFailure()
    {
        var store = Store();
        var cover = store.Of(App, File)!;
        await OpenAsync(store);

        await cover.DiscardAsync();

        Assert.Empty(Kept);
        Assert.Null(await OpenAsync(store));
        Assert.Single(_source.Requests);
        Assert.Equal("A cover could not be loaded: InvalidDataException.", Assert.Single(_log.Lines).Message);

        store.TryAgain();
        Assert.NotNull(await OpenAsync(store));
    }

    [Fact]
    public async Task AFileThatIsGoneAlreadyCanBeDiscarded()
    {
        var store = Store();
        var cover = store.Of(App, File)!;
        await OpenAsync(store);
        await store.EmptyAsync();

        await cover.DiscardAsync(new NotSupportedException("4100000100"));

        Assert.Equal("A cover could not be loaded: NotSupportedException.", Assert.Single(_log.Lines).Message);
    }

    [Fact]
    public async Task AFolderThatIosEmptiedIsFilledAgain()
    {
        var store = SmallStore();
        await OpenEachAsync(store, 0, 1, 2);
        Directory.Delete(Folder, recursive: true);

        await OpenEachAsync(store, 0, 3, 4, 5);

        Assert.Equal(Names(3, 4, 5), Kept.Intersect(Names(3, 4, 5)));
        Assert.True(Kept.Length <= 3);
    }

    [Fact]
    public async Task EmptyingDeletesEveryCoverAndEndsWhatRuns()
    {
        var store = Store();
        var emptied = 0;
        store.Emptied += (_, _) => emptied++;
        await OpenAsync(store);
        var gate = Gate();
        _source.Answer = (_, _) => gate.Task;
        var running = OpenAsync(store, App + 1);
        await Until(() => _source.Requests.Count == 2);

        await store.EmptyAsync().WaitAsync(s_limit, Token);

        Assert.Equal(1, emptied);
        Assert.False(Directory.Exists(Folder));

        // The source did not heed the cancellation; what it gives now is not written.
        gate.SetResult(FakeCoverSource.Picture());
        Assert.Null(await running);
        Assert.False(Directory.Exists(Folder));
        Assert.Empty(_log.Lines);

        _source.Answer = Gives(FakeCoverSource.Picture());
        Assert.NotNull(await OpenAsync(store));
        Assert.Equal(Names(0), Kept);
    }

    [Fact]
    public async Task ACoverFromBeforeTheDeletionIsNotLoadedAgain()
    {
        var store = Store();
        var before = store.Of(App, File)!;
        await OpenAsync(store);

        await store.EmptyAsync();

        Assert.NotEqual(before, store.Of(App, File));
        Assert.Null(await before.OpenAsync(Token));
        Assert.Empty(Kept);
        Assert.NotNull(await OpenAsync(store));
    }

    [Fact]
    public async Task AWriteThatFailsLeavesTheCoverForLater()
    {
        var store = Store();
        var inTheWay = Path.Combine(Folder, Names(0)[0] + ".part");
        Directory.CreateDirectory(inTheWay);
        Assert.Null(await OpenAsync(store));
        Assert.Single(_log.Lines);

        Directory.Delete(inTheWay);
        store.TryAgain();

        Assert.NotNull(await OpenAsync(store));
        Assert.Equal(Names(0), Kept);
    }

    [Fact]
    public async Task ASignOutDeletesTheCovers()
    {
        var store = Store();
        var library = new FakeSteamLibrary();
        store.Follow(library, new FakeSteamService());
        await OpenAsync(store);

        await library.SignOutAsync(Token).WaitAsync(s_limit, Token);

        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public async Task AnotherAccountDeletesTheCovers()
    {
        var store = Store();
        var steam = new FakeSteamService();
        store.Follow(new FakeSteamLibrary(), steam);
        var emptied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Emptied += (_, _) => emptied.TrySetResult();
        await OpenAsync(store);

        steam.RaiseAccountChanged();
        await emptied.Task.WaitAsync(s_limit, Token);

        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public async Task ALogonLetsWhatFailedBeAskedForAgain()
    {
        var store = Store();
        var steam = new FakeSteamService();
        store.Follow(new FakeSteamLibrary(), steam);
        _source.Answer = Fails;
        await OpenAsync(store);

        steam.Status = Session(SteamSessionState.Offline);
        Assert.Equal(0, store.Round);
        steam.Status = Session(SteamSessionState.LoggedOn);

        Assert.Equal(1, store.Round);
        await OpenAsync(store);
        Assert.Equal(2, _source.Requests.Count);
    }

    [Fact]
    public async Task OneLineStandsForAllFailuresAndNamesNoTitle()
    {
        _source.Answer = static (_, _) => Task.FromException<byte[]?>(
            new IOException("https://example.invalid/4100000100/library_600x900_2x.jpg", new TimeoutException()));
        var store = Store();

        for (uint at = 0; at < 5; at++)
        {
            await OpenAsync(store, App + at);
        }

        Assert.Equal("A cover could not be loaded: IOException (TimeoutException).", Assert.Single(_log.Lines).Message);
    }

    private static SteamSessionStatus Session(SteamSessionState state) =>
        new(state, SignInSaved: true, SteamTransport.None, Problem: null);

    private static Task<byte[]?> Fails(uint appId, CancellationToken cancellationToken) =>
        Task.FromException<byte[]?>(new IOException("No server could be reached."));

    private static Func<uint, CancellationToken, Task<byte[]?>> Gives(byte[]? bytes) => (_, _) => Task.FromResult(bytes);

    private static TaskCompletionSource<byte[]?> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void InterlockedMax(ref int most, int now)
    {
        int seen;
        while (now > (seen = Volatile.Read(ref most)) && Interlocked.CompareExchange(ref most, now, seen) != seen)
        {
        }
    }

    // Waits for a condition, for at most ten seconds.
    private static async Task Until(Func<bool> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(s_limit);
        while (!condition())
        {
            await Task.Delay(1, limit.Token);
        }
    }

    private static string[] Names(params int[] titles) =>
        [.. titles.Select(at => $"{App + (uint)at}-{File}").Order(StringComparer.Ordinal)];

    private CoverStore Store(long limit = 200_000_000)
    {
        var store = new CoverStore(_caches.Path, _source, () => _mayLoad, _time, _log) { FolderLimit = limit };
        _stores.Add(store);
        return store;
    }

    // Room for three covers of 300 bytes.
    private CoverStore SmallStore()
    {
        _source.Answer = Gives(FakeCoverSource.Picture(300));
        return Store(limit: 1000);
    }

    // One after another, a minute apart, so that each was shown later than the one before.
    private async Task OpenEachAsync(CoverStore store, params int[] titles)
    {
        foreach (var at in titles)
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            Assert.NotNull(await OpenAsync(store, App + (uint)at));
        }
    }

    private static Task<string?> OpenAsync(CoverStore store, uint appId = App, string file = File) =>
        store.Of(appId, file)!.OpenAsync(Token).WaitAsync(s_limit, Token);
}

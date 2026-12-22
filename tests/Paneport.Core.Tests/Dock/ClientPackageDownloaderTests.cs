// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.2: the downloader over fake packages of random bytes, with their pins computed here. No
// network and no real package.
public sealed class ClientPackageDownloaderTests
{
    private const string Root = "/container";
    private const string Build = "build-1";
    private const string Package = "pkg.zip.vz.abc_100";
    private const string Server = "https://updates.example.com/";
    private const string Library =
        """
        "library":{"file":"steamclient64.dll","size":1,"sha256":"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"},
        "unpackedListSha256":"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
        """;

    private static readonly string s_folder =
        Path.Combine(StorageLayout.PathOf(Root, StorageLayout.Runtime), "steam-client", Build);

    private static readonly string s_finalPath = Path.Combine(s_folder, Package);
    private static readonly string s_partialPath = s_finalPath + ".partial";
    private static readonly Uri s_address = new(Server + Package);

    private readonly FakeClientPackageSource _source = new();
    private readonly FakeClientPackageFiles _files = new();
    private readonly RecordingLog _log = new();

    private static byte[] RandomBytes(int length) => RandomNumberGenerator.GetBytes(length);

    private static string HashOf(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static ClientPinTable TableFor(byte[] bytes)
    {
        var json = $$"""
            {"schema":1,"updateServer":"{{Server}}","builds":[{"id":"{{Build}}","packages":[
              {"file":"{{Package}}","size":{{bytes.Length}},"sha256":"{{HashOf(bytes)}}"}],{{Library}}}]}
            """;
        return ClientPinReader.Read(Encoding.UTF8.GetBytes(json)).Table!;
    }

    private ClientPackageDownloader Downloader(ClientPinTable table) =>
        new(table, _source, _files, Root, _log);

    [Fact]
    public async Task MatchingPackageIsAcceptedAndStoredUnderItsFinalName()
    {
        var bytes = RandomBytes(5000);
        _source.Serve(s_address, bytes);

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.True(result.IsAccepted);
        Assert.True(result.Fetched);
        Assert.Equal(bytes, _files.Files[s_finalPath]);
        Assert.DoesNotContain(s_partialPath, _files.Files.Keys);
        Assert.Contains(s_folder, _files.Folders);
        Assert.Equal([s_address], _source.Requests);
    }

    [Fact]
    public async Task UrlIsTheUpdateServerPlusTheFileNameAndIsHttps()
    {
        var bytes = RandomBytes(10);
        _source.Serve(s_address, bytes);

        await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        var request = Assert.Single(_source.Requests);
        Assert.Equal(Uri.UriSchemeHttps, request.Scheme);
        Assert.Equal(Server + Package, request.AbsoluteUri);
    }

    [Fact]
    public async Task ShorterStreamIsRefusedAsSizeMismatchAndLeavesNoPartial()
    {
        var pinned = RandomBytes(4000);
        _source.Serve(s_address, pinned[..3999]);

        var result = await Downloader(TableFor(pinned)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.SizeMismatch, result.Refusal);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task LongerStreamIsCutOffEarlyAndRefusedAsSizeMismatch()
    {
        var pinned = RandomBytes(2048);
        _source.Serve(s_address, RandomBytes(10 * 1024 * 1024));

        var result = await Downloader(TableFor(pinned)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.SizeMismatch, result.Refusal);
        Assert.InRange(_source.BytesRead, 2049, 2048 + 2048);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task OneChangedByteIsRefusedAsHashMismatch()
    {
        var pinned = RandomBytes(3000);
        var served = (byte[])pinned.Clone();
        served[1500] ^= 0x01;
        _source.Serve(s_address, served);

        var result = await Downloader(TableFor(pinned)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.HashMismatch, result.Refusal);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task UnknownBuildIsRefusedBeforeAnyRequest()
    {
        var bytes = RandomBytes(10);
        _source.Serve(s_address, bytes);

        var result = await Downloader(TableFor(bytes)).DownloadAsync("other", Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.UnknownBuild, result.Refusal);
        Assert.Empty(_source.Requests);
        Assert.Empty(_files.Created);
    }

    [Fact]
    public async Task UnknownFileIsRefusedBeforeAnyRequest()
    {
        var bytes = RandomBytes(10);

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, "other.vz", TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.UnknownFile, result.Refusal);
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task PathLikeNamesAreNeverPinnedAndNeverRequested()
    {
        var bytes = RandomBytes(10);
        var downloader = Downloader(TableFor(bytes));

        var file = await downloader.DownloadAsync(Build, "../pkg", TestContext.Current.CancellationToken);
        var build = await downloader.DownloadAsync("../x", Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.UnknownFile, file.Refusal);
        Assert.Equal(ClientPackageRefusal.UnknownBuild, build.Refusal);
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task FailedTransferDeletesThePartialFile()
    {
        var bytes = RandomBytes(5000);
        _source.Serve(s_address, bytes);
        _source.FailAfterFirstRead = true;

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.TransferFailed, result.Refusal);
        Assert.Contains(s_partialPath, _files.Created);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task FailedRequestIsRefusedAsTransferFailedWithNoFile()
    {
        var bytes = RandomBytes(10);
        _source.FailRequests = true;

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.TransferFailed, result.Refusal);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task FailedMoveDeletesThePartialFile()
    {
        var bytes = RandomBytes(100);
        _source.Serve(s_address, bytes);
        _files.FailMoves = true;

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.TransferFailed, result.Refusal);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task ExistingVerifiedFileIsSkippedWithNoRequest()
    {
        var bytes = RandomBytes(500);
        _files.Files[s_finalPath] = bytes;

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.True(result.IsAccepted);
        Assert.False(result.Fetched);
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task ExistingCorruptFileIsDeletedAndFetchedAgain()
    {
        var bytes = RandomBytes(500);
        var corrupt = (byte[])bytes.Clone();
        corrupt[0] ^= 0xFF;
        _files.Files[s_finalPath] = corrupt;
        _source.Serve(s_address, bytes);

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.True(result.Fetched);
        Assert.Equal(bytes, _files.Files[s_finalPath]);
        Assert.Single(_source.Requests);
    }

    [Fact]
    public async Task ExistingFileOfTheWrongSizeIsFetchedAgain()
    {
        var bytes = RandomBytes(500);
        _files.Files[s_finalPath] = bytes[..10];
        _source.Serve(s_address, bytes);

        var result = await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.True(result.Fetched);
        Assert.Equal(bytes, _files.Files[s_finalPath]);
    }

    [Fact]
    public async Task CancellationLeavesNoPartialFile()
    {
        var bytes = RandomBytes(10_000);
        _source.Serve(s_address, bytes);
        using var cts = new CancellationTokenSource();
        _source.AfterRead = cts.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Downloader(TableFor(bytes)).DownloadAsync(Build, Package, cts.Token));

        Assert.Contains(s_partialPath, _files.Created);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task DownloadBuildFetchesEveryPackageAndStopsAtTheFirstRefusal()
    {
        var one = RandomBytes(100);
        var two = RandomBytes(200);
        var json = $$"""
            {"schema":1,"updateServer":"{{Server}}","builds":[{"id":"{{Build}}","packages":[
              {"file":"a.vz","size":100,"sha256":"{{HashOf(one)}}"},
              {"file":"b.vz","size":200,"sha256":"{{HashOf(two)}}"}],{{Library}}}]}
            """;
        var table = ClientPinReader.Read(Encoding.UTF8.GetBytes(json)).Table!;
        _source.Serve(new Uri(Server + "a.vz"), one);
        _source.Serve(new Uri(Server + "b.vz"), two);

        var results = await Downloader(table).DownloadBuildAsync(Build, TestContext.Current.CancellationToken);

        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.True(r.IsAccepted));

        var broken = new FakeClientPackageSource();
        broken.Serve(new Uri(Server + "a.vz"), RandomBytes(100));
        broken.Serve(new Uri(Server + "b.vz"), two);
        var stopped = await new ClientPackageDownloader(table, broken, new FakeClientPackageFiles(), Root, _log)
            .DownloadBuildAsync(Build, TestContext.Current.CancellationToken);

        var only = Assert.Single(stopped);
        Assert.Equal(ClientPackageRefusal.HashMismatch, only.Refusal);
        Assert.Single(broken.Requests);
    }

    // S8.0.1: what the title page offers, shows and repairs.
    [Fact]
    public async Task APackageThatTheServerNoLongerHasIsNamedAsSuch()
    {
        _source.Failure = new ClientPackageNotServedException();

        var result = await Downloader(TableFor(RandomBytes(10))).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.NotServed, result.Refusal);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public void MissingPackagesAreTheOnesWithoutAFinalFile()
    {
        var downloader = Downloader(TableFor(RandomBytes(10)));
        _files.Files[s_partialPath] = [1];

        Assert.Equal(Package, Assert.Single(downloader.FindMissing(Build)).File);
        Assert.Empty(downloader.FindMissing("nope"));

        _files.Files[s_finalPath] = [1];
        Assert.Empty(downloader.FindMissing(Build));
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task ProgressCountsTheBytesThatArrive()
    {
        var bytes = RandomBytes(5000);
        _source.Serve(s_address, bytes);
        var progress = new Counts();

        var results = await Downloader(TableFor(bytes)).DownloadBuildAsync(Build, progress, TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(results).IsAccepted);
        Assert.Equal([1024L, 2048, 3072, 4096, 5000], progress.Values);
    }

    [Fact]
    public async Task OnlyAPackageThatDoesNotMatchIsDiscarded()
    {
        var bytes = RandomBytes(100);
        var downloader = Downloader(TableFor(bytes));
        _files.Files[s_finalPath] = bytes;
        await downloader.DiscardMismatchesAsync(Build, TestContext.Current.CancellationToken);
        Assert.Single(_files.Files);

        _files.Files[s_finalPath] = RandomBytes(100);
        await downloader.DiscardMismatchesAsync(Build, TestContext.Current.CancellationToken);

        Assert.Empty(_files.Files);
        Assert.Empty(_source.Requests);
        await downloader.DiscardMismatchesAsync("nope", TestContext.Current.CancellationToken);
    }

    // Progress<T> would post each value to another thread.
    private sealed class Counts : IProgress<long>
    {
        public List<long> Values { get; } = [];

        public void Report(long value) => Values.Add(value);
    }

    [Fact]
    public async Task ShippedTableLoadsEmptyAndRefusesBeforeAnyRequest()
    {
        var loaded = ClientPins.LoadShipped();

        Assert.True(loaded.IsLoaded, loaded.Problem);
        Assert.Empty(loaded.Table!.Builds);
        Assert.Equal("https://client-update.steamstatic.com/", loaded.Table.UpdateServer.AbsoluteUri);

        var result = await Downloader(loaded.Table).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);
        var whole = await Downloader(loaded.Table).DownloadBuildAsync(Build, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.NoSupportedBuild, result.Refusal);
        Assert.Equal(ClientPackageRefusal.NoSupportedBuild, Assert.Single(whole).Refusal);
        Assert.Empty(_source.Requests);
        Assert.Empty(_files.Created);
    }

    [Fact]
    public async Task EmptyTableRefusesBeforeAnyRequest()
    {
        var result = await Downloader(ClientPinTable.Empty).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);

        Assert.Equal(ClientPackageRefusal.NoSupportedBuild, result.Refusal);
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task LogsCarryNamesAndSizesButNoLocalPath()
    {
        var bytes = RandomBytes(100);
        _source.Serve(s_address, bytes);

        await Downloader(TableFor(bytes)).DownloadAsync(Build, Package, TestContext.Current.CancellationToken);
        await Downloader(TableFor(bytes)).DownloadAsync("nope", Package, TestContext.Current.CancellationToken);

        Assert.Contains(_log.Lines, l => l.Message.Contains(Build, StringComparison.Ordinal) && l.Message.Contains(Package, StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Lines, l => l.Message.Contains(Root, StringComparison.Ordinal) || l.Message.Contains("steam-client", StringComparison.Ordinal));
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S7.1.1: the cache of the library list: a round trip, the UTC time, an interrupted save, a
// damaged or other-version file as missing, delete, and nothing about the account in the file.
public sealed class SteamLibraryCacheTests
{
    private static readonly DateTimeOffset s_synced = new(2026, 12, 13, 3, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task ASnapshotAndItsTimeAreSavedAndLoadedBack()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);

        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);
        var entry = await cache.LoadAsync(CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(s_synced, entry.SyncedAt);
        Assert.Equal(3, entry.Snapshot.Unreadable);
        Assert.Equal(2, entry.Snapshot.Apps.Count);
        var app = entry.Snapshot.Apps[0];
        Assert.Equal(4_100_000_100u, app.AppId);
        Assert.Equal("Lantern \"Test\" App \u706F", app.Name);
        Assert.Equal("game", app.Type);
        Assert.Equal("Lantern Test App", app.InstallFolder);
        Assert.Equal(12345u, app.BuildId);
        Assert.Equal(SamplesDepots(), app.Depots);
        var second = entry.Snapshot.Apps[1];
        Assert.Null(second.InstallFolder);
        Assert.Null(second.BuildId);
        Assert.Empty(second.Depots);
    }

    [Fact]
    public async Task EveryFieldOfADepotSurvives()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);
        var depot = new SteamAppDepot(4_100_000_101, 4_100_000_500, 777, 4242)
        {
            IsOwned = true,
            IsWindows = true,
            Architecture = 64,
            Language = "schinese",
            DlcAppId = 4_100_000_900,
            IsLowViolence = true,
            IsSharedInstall = true,
        };

        await cache.SaveAsync(new SteamLibrarySnapshot([new SteamOwnedApp(1, "A", "game", "A", 1, [depot])], 0), s_synced, CancellationToken.None);
        var read = (await cache.LoadAsync(CancellationToken.None))!.Snapshot.Apps[0].Depots[0];

        Assert.Equal(depot, read);
        Assert.Equal(depot.Architecture, read.Architecture);
        Assert.Equal(depot.Language, read.Language);
        Assert.Equal(depot.DlcAppId, read.DlcAppId);
        Assert.True(read.IsOwned && read.IsWindows && read.IsLowViolence && read.IsSharedInstall);
    }

    [Fact]
    public async Task TheCoversNameSurvivesAndAnAppWithoutOneHasNoMember()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);
        var snapshot = new SteamLibrarySnapshot(
            [
                new SteamOwnedApp(4_100_000_100, "A", "game", null, null, []) { Cover = "cover_2x.jpg" },
                new SteamOwnedApp(4_100_000_200, "B", "game", null, null, []),
            ],
            0);

        await cache.SaveAsync(snapshot, s_synced, CancellationToken.None);
        var entry = await cache.LoadAsync(CancellationToken.None);

        Assert.Equal(["cover_2x.jpg", null], entry!.Snapshot.Apps.Select(app => app.Cover));
        var json = await File.ReadAllTextAsync(folder.FileOf(SteamLibraryCache.FileName), TestContext.Current.CancellationToken);
        Assert.Equal(2, json.Split("\"cover\"").Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"cover\":null")]
    [InlineData(",\"cover\":\"../cover.jpg\"")]
    [InlineData(",\"cover\":\"\"")]
    public async Task AFileWithoutAUsableCoverIsReadWithoutOne(string member)
    {
        using var folder = new TemporaryFolder();
        var (cache, _, log) = Open(folder);
        await File.WriteAllTextAsync(
            folder.FileOf(SteamLibraryCache.FileName),
            "{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[{\"appId\":4100000100,"
                + "\"name\":\"A\",\"type\":\"game\",\"depots\":[]" + member + "}]}",
            TestContext.Current.CancellationToken);

        var entry = await cache.LoadAsync(CancellationToken.None);

        Assert.Null(Assert.Single(entry!.Snapshot.Apps).Cover);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task TheTimeIsKeptAsUtc()

    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);
        var local = new DateTimeOffset(2026, 12, 13, 14, 30, 0, TimeSpan.FromHours(11));

        await cache.SaveAsync(Snapshot(), local, CancellationToken.None);
        var entry = await cache.LoadAsync(CancellationToken.None);

        Assert.Equal(local, entry!.SyncedAt);
        Assert.Equal(TimeSpan.Zero, entry.SyncedAt.Offset);
    }

    [Fact]
    public async Task TheFileHoldsNothingAboutTheAccount()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);

        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);

        var json = await File.ReadAllTextAsync(Path.Combine(folder.Path, SteamLibraryCache.FileName), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("steamid", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("account", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(folder.Path.Replace("\\", "\\\\", StringComparison.Ordinal), json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMissingFileGivesNothing()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, log) = Open(folder);

        Assert.Null(await cache.LoadAsync(CancellationToken.None));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task TheFolderIsCreatedByTheFirstSave()
    {
        using var folder = new TemporaryFolder();
        var cache = new SteamLibraryCache(folder.FileOf("deeper"), new PhysicalFileSystem(), new RecordingLog());

        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);

        Assert.NotNull(await cache.LoadAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"format\":2,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[]}")]
    [InlineData("{\"format\":0,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[]}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"yesterday\",\"unreadable\":0,\"apps\":[]}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":-1,\"apps\":[]}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[null]}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[{\"appId\":1,\"type\":\"game\",\"depots\":[]}]}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[{\"appId\":1,\"name\":\"A\",\"type\":\"game\"}]}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[{\"appId\":-1,\"name\":\"A\",\"type\":\"game\",\"depots\":[]}]}")]
    [InlineData("{\"format\":1,\"syncedAt\":\"2026-12-13T03:30:00+00:00\",\"unreadable\":0,\"apps\":[{\"appId\":1,\"name\":\"A\",\"type\":\"game\",\"depots\":[null]}]}")]
    public async Task ADamagedOrOtherVersionFileCountsAsMissing(string json)
    {
        using var folder = new TemporaryFolder();
        var (cache, _, log) = Open(folder);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, SteamLibraryCache.FileName), json, TestContext.Current.CancellationToken);

        Assert.Null(await cache.LoadAsync(CancellationToken.None));
        var line = Assert.Single(log.Lines);
        Assert.DoesNotContain(folder.Path, line.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AFileCutOffAtAnyLengthNeverThrowsAndGivesNothing()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);
        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);
        var path = Path.Combine(folder.Path, SteamLibraryCache.FileName);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        for (var length = 0; length < bytes.Length; length++)
        {
            await File.WriteAllBytesAsync(path, bytes[..length], TestContext.Current.CancellationToken);

            Assert.Null(await cache.LoadAsync(CancellationToken.None));
        }
    }

    [Fact]
    public async Task AFileThatCannotBeReadCountsAsMissing()
    {
        var files = new FakeFileSystem();
        var log = new RecordingLog();
        var cache = new SteamLibraryCache("cache", files, log);
        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);
        files.FailReads = true;

        Assert.Null(await cache.LoadAsync(CancellationToken.None));
        Assert.Contains(nameof(IOException), Assert.Single(log.Lines).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASaveThatStopsHalfwayLeavesTheOldFileAndALeftoverIsNeverRead()
    {
        var files = new FakeFileSystem();
        var cache = new SteamLibraryCache("cache", files, new RecordingLog());
        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);
        files.FailNextWrite = true;

        await Assert.ThrowsAsync<IOException>(() => cache.SaveAsync(new SteamLibrarySnapshot([], 9), s_synced.AddHours(1), CancellationToken.None));

        var entry = await cache.LoadAsync(CancellationToken.None);
        Assert.Equal(3, entry!.Snapshot.Unreadable);
        Assert.Equal(s_synced, entry.SyncedAt);
        Assert.Null(files.Content("cache/steam-library.json.tmp"));
    }

    [Fact]
    public async Task ASaveIsOneReplacementOfTheFile()
    {
        var files = new FakeFileSystem();
        var cache = new SteamLibraryCache("cache", files, new RecordingLog());

        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);

        Assert.Equal(["cache/steam-library.json"], files.Replacements);
    }

    [Fact]
    public async Task ASaveThatIsCancelledLeavesTheOldFile()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);
        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cache.SaveAsync(new SteamLibrarySnapshot([], 9), s_synced, new CancellationToken(canceled: true)));

        Assert.Equal(3, (await cache.LoadAsync(CancellationToken.None))!.Snapshot.Unreadable);
    }

    [Fact]
    public async Task DeleteRemovesTheFileAndALeftover()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);
        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, SteamLibraryCache.FileName + ".tmp"), "left over", TestContext.Current.CancellationToken);

        cache.Delete();

        Assert.Empty(Directory.EnumerateFiles(folder.Path));
        Assert.Null(await cache.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public void DeletingAMissingFileIsNotAnError()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);

        cache.Delete();
    }

    [Fact]
    public void DeletingWhenTheFolderIsMissingIsNotAnError()
    {
        using var folder = new TemporaryFolder();

        new SteamLibraryCache(folder.FileOf("none"), new PhysicalFileSystem(), new RecordingLog()).Delete();
    }

    [Fact]
    public async Task TheFileIsUtf8WithoutABom()
    {
        using var folder = new TemporaryFolder();
        var (cache, _, _) = Open(folder);

        await cache.SaveAsync(Snapshot(), s_synced, CancellationToken.None);

        var bytes = await File.ReadAllBytesAsync(Path.Combine(folder.Path, SteamLibraryCache.FileName), TestContext.Current.CancellationToken);
        Assert.Equal((byte)'{', bytes[0]);
        Assert.Contains("format", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    private static (SteamLibraryCache Cache, string Folder, RecordingLog Log) Open(TemporaryFolder folder)
    {
        var log = new RecordingLog();
        return (new SteamLibraryCache(folder.Path, new PhysicalFileSystem(), log), folder.Path, log);
    }

    private static SteamAppDepot[] SamplesDepots() =>
    [
        new SteamAppDepot(4_100_000_101, 4_100_000_100, 111, 600) { IsOwned = true, IsWindows = true, Architecture = 64 },
        new SteamAppDepot(4_100_000_102, 4_100_000_100, null, null) { IsOwned = true, Language = "english" },
    ];

    private static SteamLibrarySnapshot Snapshot() => new(
        [
            new SteamOwnedApp(4_100_000_100, "Lantern \"Test\" App \u706F", "game", "Lantern Test App", 12345, SamplesDepots()),
            new SteamOwnedApp(4_100_000_200, "Second Test App", string.Empty, null, null, []),
        ],
        3);
}

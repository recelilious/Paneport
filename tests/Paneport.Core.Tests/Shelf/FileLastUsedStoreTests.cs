// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The file of the times of use (<c>docs/design/native-pages.md</c> section 7).</summary>
public sealed class FileLastUsedStoreTests
{
    private static readonly string s_folder = Path.Combine("synthetic", "settings");
    private static readonly string s_path = Path.Combine(s_folder, FileLastUsedStore.FileName);
    private static readonly TitleId s_orchard = TitleId.Local("orchard");
    private static readonly TitleId s_meadow = TitleId.Local("meadow");

    private readonly FakeFileSystem _files = new();
    private readonly FakeTimeProvider _time = new();
    private readonly RecordingLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FileLastUsedStore Open() => new(s_folder, _files, _time, _log);

    [Fact]
    public async Task TheTimesAreKeptPerTitleWithNothingElse()
    {
        using var store = Open();
        await store.ArrivedAsync(s_orchard);
        _time.Advance(TimeSpan.FromHours(1));
        await store.PlayedAsync(s_orchard);
        await store.PlayedAsync(s_meadow);

        Assert.Equal(
            "{\n  \"version\": 1,\n  \"titles\": {\n    \"local-meadow\": {\n      \"played\": \"2026-11-15T13:00:00+00:00\"\n    },\n"
            + "    \"local-orchard\": {\n      \"played\": \"2026-11-15T13:00:00+00:00\",\n      \"arrived\": \"2026-11-15T12:00:00+00:00\"\n    }\n  }\n}",
            Encoding.UTF8.GetString(_files.Content(s_path)!));
        using var next = Open();
        await next.LoadAsync(Token);
        Assert.Equal(store.Snapshot, next.Snapshot);
    }

    [Fact]
    public async Task AListenerThatFailsDoesNotHoldTheLoadUp()
    {
        using (var first = Open())
        {
            await first.PlayedAsync(s_orchard);
        }

        using var store = Open();
        store.Changed += (_, _) => throw new InvalidOperationException("made up");

        await store.LoadAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Single(store.Snapshot);
    }

    [Fact]
    public async Task ForgottenTitlesAreGoneFromTheFile()
    {
        using var store = Open();
        await store.PlayedAsync(s_orchard);
        await store.PlayedAsync(s_meadow);

        await store.ForgetAsync([s_orchard, TitleId.Local("absent")]);

        using var next = Open();
        await next.LoadAsync(Token);
        Assert.Equal([s_meadow], next.Snapshot.Keys);
    }

    [Fact]
    public async Task AChangeBeforeTheFileWasReadKeepsWhatTheFileHolds()
    {
        using (var first = Open())
        {
            await first.PlayedAsync(s_meadow);
        }

        using var store = Open();
        Assert.Empty(store.Snapshot);

        await store.PlayedAsync(s_orchard);

        Assert.Equal(2, store.Snapshot.Count);
        using var next = Open();
        await next.LoadAsync(Token);
        Assert.Equal(2, next.Snapshot.Count);
    }

    [Fact]
    public async Task AChangeShowsAtOnceWhileItIsStillBeingWritten()
    {
        using var store = Open();
        await store.LoadAsync(Token);
        var changes = 0;
        store.Changed += (_, _) => changes++;
        _files.HoldWrites = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var write = store.PlayedAsync(s_orchard);

        Assert.False(write.IsCompleted);
        Assert.Equal(1, changes);
        Assert.NotNull(store.Snapshot[s_orchard].Played);
        _files.HoldWrites.SetResult();
        await write;
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"version\": 2, \"titles\": {\"local-meadow\": {}}}")]
    [InlineData("{\"version\": 1, \"titles\": {\"local-meadow\": {\"played\": 7}}}")]
    [InlineData("{\"version\": 1}")]
    public async Task ABrokenOrUnknownFileCountsAsEmpty(string content)
    {
        _files.SetContent(s_path, Encoding.UTF8.GetBytes(content));
        using var store = Open();

        await store.LoadAsync(Token);

        Assert.Empty(store.Snapshot);
        Assert.True(store.ReadFailed);
        Assert.Single(_log.Lines);
        await store.PlayedAsync(s_orchard);
        using var next = Open();
        await next.LoadAsync(Token);
        Assert.Equal([s_orchard], next.Snapshot.Keys);
        Assert.False(next.ReadFailed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileThatIsThereAndCannotBeReadIsSaidAndAMissingOneIsNot(bool isThere)
    {
        if (isThere)
        {
            using var first = Open();
            await first.PlayedAsync(s_orchard);
            _files.FailReads = true;
        }

        using var store = Open();
        await store.LoadAsync(Token);

        Assert.Empty(store.Snapshot);
        Assert.Equal(isThere, store.ReadFailed);
    }

    // The saves in its Windows files stay, so what it ran in stays too, until it comes back.
    [Fact]
    public async Task ARemovedProgramLeavesTheWindowsFilesInWhichItRan()
    {
        using var store = Open();
        await store.PlayedAsync(s_orchard);
        await store.PlayedAsync(s_meadow);

        await store.RemovedAsync(s_orchard, PrefixMode.Isolated);
        await store.RemovedAsync(s_meadow, null);

        Assert.Equal(
            "{\n  \"version\": 1,\n  \"titles\": {\n    \"local-orchard\": {\n      \"prefix\": \"isolated\"\n    }\n  }\n}",
            Encoding.UTF8.GetString(_files.Content(s_path)!));
        using var next = Open();
        await next.LoadAsync(Token);
        Assert.Equal(new LastUse(null, null) { Prefix = PrefixMode.Isolated }, Assert.Single(next.Snapshot).Value);

        await next.ArrivedAsync(s_orchard);
        Assert.Equal(new LastUse(null, _time.GetUtcNow()), Assert.Single(next.Snapshot).Value);
    }

    [Fact]
    public async Task ANameOfWindowsFilesThatThisBuildDoesNotKnowIsLeftOut()
    {
        _files.SetContent(s_path, Encoding.UTF8.GetBytes(
            "{\"version\": 1, \"titles\": {\"local-meadow\": {\"prefix\": \"a newer one\"}, \"local-orchard\": {\"prefix\": 7}}}"));
        using var store = Open();

        await store.LoadAsync(Token);

        Assert.All(store.Snapshot.Values, use => Assert.Null(use.Prefix));
        Assert.Equal((2, false), (store.Snapshot.Count, store.ReadFailed));
    }

    [Fact]
    public async Task AFailedWriteIsLoggedByItsTypeAndKeepsTheFile()
    {
        using var store = Open();
        await store.PlayedAsync(s_orchard);
        var before = _files.Content(s_path);
        _files.FailNextWrite = true;

        await store.PlayedAsync(s_meadow);

        Assert.Equal(before, _files.Content(s_path));
        Assert.Null(_files.Content(s_path + ".tmp"));
        Assert.Equal("Writing the last-used file failed with IOException.", Assert.Single(_log.Lines).Message);
        Assert.Equal(2, store.Snapshot.Count);
    }

    // The clock was ahead at the arrival, or is behind now. A Steam title's time only orders the shelf, so it stays.
    [Fact]
    public async Task APlayBeforeTheArrivalOfAnAddedProgramMarksThatTime()
    {
        var steam = TitleId.Steam(4100000100);
        var clock = new FakeTimeProvider();
        clock.Advance(TimeSpan.FromDays(5));
        var ahead = clock.GetUtcNow();
        var right = _time.GetUtcNow();
        using var store = new FileLastUsedStore(s_folder, _files, clock, _log);
        await store.ArrivedAsync(s_orchard);
        await store.ArrivedAsync(steam);
        using var later = Open();

        await later.PlayedAsync(s_orchard);
        await later.PlayedAsync(steam);

        using var next = Open();
        await next.LoadAsync(Token);
        Assert.Equal(new LastUse(right, ahead) { ArrivedIsUncertain = true }, next.Snapshot[s_orchard]);
        Assert.Equal(new LastUse(right, ahead), next.Snapshot[steam]);

        await next.ArrivedAsync(s_orchard);
        Assert.Equal(new LastUse(right, right), next.Snapshot[s_orchard]);
    }

    [Fact]
    public async Task AnImportArrivesAndARemovedProgramIsForgotten()
    {
        using var workspace = new ImportWorkspace();
        using var store = Open();
        var importer = new GameImporter(
            workspace.Root, workspace.Storage, workspace.Compat, _ => workspace.FreeBytes, workspace.Log, lastUsed: store);
        var candidate = await importer.InspectAsync(workspace.InImport("Orchard", "clean"), Token);

        var id = await importer.ImportAsync(candidate, candidate.Programs[0], "Orchard", null, Token);

        Assert.Equal(_time.GetUtcNow(), store.Snapshot[id].Arrived);
        Assert.Null(store.Snapshot[id].Played);

        await importer.RemoveAsync(id, Token);
        Assert.Empty(store.Snapshot);
    }
}

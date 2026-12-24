// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Heat;
using Paneport.Core.Library;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Heat;

public sealed class FileOwnRateStoreTests
{
    private static readonly string s_folder = Path.Combine("synthetic", "settings");
    private static readonly string s_path = Path.Combine(s_folder, FileOwnRateStore.FileName);
    private static readonly TitleId s_orchard = TitleId.Local("orchard");
    private static readonly TitleId s_meadow = TitleId.Local("meadow");

    private readonly FakeFileSystem _files = new();
    private readonly RecordingLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ARateIsKeptPerTitleAndOnlyAHigherOneReplacesIt()
    {
        using var store = Open();
        Assert.Equal(0, await store.LoadAsync(s_orchard, Token));

        await store.SaveAsync(s_orchard, 30, Token);
        await store.SaveAsync(s_meadow, 25, Token);
        await store.SaveAsync(s_orchard, 60, Token);
        await store.SaveAsync(s_orchard, 50, Token);

        using var next = Open();
        Assert.Equal(60, await next.LoadAsync(s_orchard, Token));
        Assert.Equal(25, await next.LoadAsync(s_meadow, Token));
        Assert.Equal(
            "{\n  \"version\": 1,\n  \"rates\": {\n    \"local-meadow\": 25,\n    \"local-orchard\": 60\n  }\n}",
            Encoding.UTF8.GetString(_files.Content(s_path)!));
    }

    [Fact]
    public async Task ARemovedTitlesRateIsForgotten()
    {
        using var store = Open();
        await store.SaveAsync(s_orchard, 60, Token);

        await store.RemoveAsync(s_orchard, Token);

        Assert.Equal(0, await store.LoadAsync(s_orchard, Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"version\": 2, \"rates\": {\"local-orchard\": 60}}")]
    [InlineData("{\"version\": 1, \"rates\": {\"local-orchard\": \"60\"}}")]
    [InlineData("{\"version\": 1, \"rates\": {\"local-orchard\": 90}}")]
    [InlineData("{\"version\": 1}")]
    public async Task ABrokenOrUnknownFileCountsAsEmpty(string content)
    {
        _files.SetContent(s_path, Encoding.UTF8.GetBytes(content));
        using var store = Open();

        Assert.Equal(0, await store.LoadAsync(s_orchard, Token));

        await store.SaveAsync(s_orchard, 30, Token);
        Assert.Equal(30, await store.LoadAsync(s_orchard, Token));
    }

    [Fact]
    public async Task AFailedWriteIsLoggedAndKeepsTheFile()
    {
        using var store = Open();
        await store.SaveAsync(s_orchard, 30, Token);
        _files.FailNextWrite = true;

        await store.SaveAsync(s_orchard, 60, Token);

        Assert.Equal(30, await store.LoadAsync(s_orchard, Token));
        Assert.Single(_log.Lines);
    }

    // A title that is removed takes its rate with it.
    [Fact]
    public async Task RemovingAnImportedTitleForgetsItsRate()
    {
        using var workspace = new ImportWorkspace();
        using var store = Open();
        var importer = new GameImporter(
            workspace.Root, workspace.Storage, workspace.Compat, _ => workspace.FreeBytes, workspace.Log, ownRates: store);
        var id = await workspace.ImportAsync("Orchard", "clean");
        await store.SaveAsync(id, 60, Token);

        await importer.RemoveAsync(id, Token);

        Assert.Equal(0, await store.LoadAsync(id, Token));
    }

    private FileOwnRateStore Open() => new(s_folder, _files, _log);
}

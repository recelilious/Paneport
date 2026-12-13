// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S5.0.2: the export's files, as SessionRecordStore keeps its records.
public sealed class EvidenceStoreTests : IDisposable
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 13, 10, 20, 30, TimeSpan.Zero);

    private readonly string _caches = Path.Combine(Path.GetTempPath(), "paneport-evidence-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_caches))
        {
            Directory.Delete(_caches, recursive: true);
        }
    }

    [Fact]
    public async Task WritesTheTextToAFileNamedAfterTheUtcTime()
    {
        var store = new EvidenceStore(_caches, new RecordingLog());

        var path = await store.WriteAsync("hello\nworld\n", s_start.ToOffset(TimeSpan.FromHours(11)), TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(_caches, "evidence", "paneport-evidence-20261213-102030.txt"), path);
        Assert.Equal("hello\nworld\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal([path], store.List());
    }

    [Fact]
    public async Task KeepsTheNewestFiveAndNeverOverwritesOneOfTheSameSecond()
    {
        var store = new EvidenceStore(_caches, new RecordingLog());
        var paths = new List<string>();
        for (var index = 0; index < 7; index++)
        {
            paths.Add(await store.WriteAsync("text " + index, s_start.AddSeconds(index), TestContext.Current.CancellationToken));
        }

        var again = await store.WriteAsync("again", s_start.AddSeconds(6), TestContext.Current.CancellationToken);

        Assert.NotEqual(paths[6], again);
        Assert.Equal("text 6", await File.ReadAllTextAsync(paths[6], TestContext.Current.CancellationToken));
        Assert.Equal(EvidenceStore.Kept, store.List().Count);
        Assert.Equal(again, store.List()[0]);
        Assert.Equal(paths[6], store.List()[1]);
        Assert.False(File.Exists(paths[0]));
        Assert.False(File.Exists(paths[2]));
    }

    [Fact]
    public void ListIsEmptyWithoutTheFolder()
    {
        Assert.Empty(new EvidenceStore(_caches, new RecordingLog()).List());
    }
}

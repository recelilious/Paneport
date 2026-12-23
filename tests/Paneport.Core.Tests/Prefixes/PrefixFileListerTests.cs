// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// The walk of a prefix's files for step 8 of the L8 gate (docs/design/dock-host.md section 1.8), on
// made-up prefixes. No case is skipped anywhere: what a system cannot make comes from a fake reader.
public sealed class PrefixFileListerTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task AFileHasItsPlaceItsSizeAndItsTime()
    {
        var written = new DateTime(2026, 12, 20, 1, 2, 4, DateTimeKind.Utc);
        var file = Plant("drive_c/windows/a.dll", "12345");
        File.SetLastWriteTimeUtc(file, written);
        Directory.CreateDirectory(Path.Combine(_folder.Path, "drive_c", "empty"));
        var clock = new ManualClock();

        var list = await new PrefixFileLister(clock).ListAsync(_folder.Path, Token);

        Assert.Equal(PrefixFolderState.Listed, list.State);
        Assert.True(list.IsWhole);
        Assert.Equal(clock.GetUtcNow(), list.TakenAt);
        Assert.Equal(new PrefixFile("drive_c/windows/a.dll", false, 5, new DateTimeOffset(written)), Assert.Single(list.Files));
        Assert.Contains("drive_c/empty", list.Folders);
    }

    [Fact]
    public async Task AFileThatAProgramHoldsForItselfIsListedBecauseNoFileIsOpened()
    {
        var path = Plant("held", "1234");
        await using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var list = await new PrefixFileLister(TimeProvider.System).ListAsync(_folder.Path, Token);

        Assert.Equal(("held", 4L), (Assert.Single(list.Files).Path, list.Files[0].Size));
        Assert.Equal(0, list.Unreadable);
    }

    // On Windows the link is a junction, which needs no right.
    [Fact]
    public async Task ALinkIsListedAsOneAndNeverFollowed()
    {
        Plant("outside/secret", "x");
        Directory.CreateDirectory(Path.Combine(_folder.Path, "prefix", "dosdevices"));
        Assert.True(LinkSupport.TryCreateFolderLink(
            Path.Combine(_folder.Path, "prefix", "dosdevices", "drive"), Path.Combine(_folder.Path, "outside")));
        Assert.True(LinkSupport.TryCreateFolderLink(Path.Combine(_folder.Path, "linked"), Path.Combine(_folder.Path, "prefix")));
        var lister = new PrefixFileLister(TimeProvider.System);

        var list = await lister.ListAsync(Path.Combine(_folder.Path, "prefix"), Token);

        var link = Assert.Single(list.Files);
        Assert.Equal(("dosdevices/drive", true, 0L), (link.Path, link.IsLink, link.Size));
        Assert.Equal(PrefixFolderState.NotAFolder, (await lister.ListAsync(Path.Combine(_folder.Path, "linked"), Token)).State);
    }

    [Fact]
    public void WinesOwnFormOfALinkIsALinkWhetherItIsAFileOrAFolder()
    {
        var list = new FakePrefixFolderReader().File("drive_c/a?", 40).File("drive_c/b?/inside").Link("drive_c/c").List();

        Assert.Equal(["drive_c/a?", "drive_c/b?", "drive_c/c"], list.Files.Select(file => file.Path));
        Assert.All(list.Files, file => Assert.True(file.IsLink));
    }

    [Fact]
    public void WhatIsLockedOrGoneIsCountedAndTheRestIsListed()
    {
        var reader = new FakePrefixFolderReader()
            .File("drive_c/locked/file").File("drive_c/held").Gone("drive_c/gone").File("drive_c/z/kept");
        reader.LockedFolders.Add("drive_c/locked");
        reader.LockedEntries.Add("drive_c/held");

        var list = reader.List();

        Assert.Equal(["drive_c/z/kept"], list.Files.Select(file => file.Path));
        Assert.Equal(3, list.Unreadable);
        Assert.False(list.IsWhole);
    }

    [Fact]
    public async Task AnEntryThatIsNotThereIsNoLink()
    {
        Assert.Null(new PhysicalPrefixFolderReader().Read(Path.Combine(_folder.Path, "missing")));
        Assert.Equal(
            PrefixFolderState.Missing,
            (await new PrefixFileLister(TimeProvider.System).ListAsync(Path.Combine(_folder.Path, "missing"), Token)).State);
    }

    // The one file that a walk opens.
    [Fact]
    public async Task OnlyTheListOfTheTemplatesFilesIsOpened()
    {
        var reader = new FakePrefixFolderReader().File("drive_c/a").File("other.json").Template("drive_c/", "drive_c/a");

        Assert.Equal(["drive_c/", "drive_c/a"], reader.List().Template!.Order(StringComparer.Ordinal));
        Assert.Equal([TemplateFileList.FileName], reader.Opened);

        await File.WriteAllBytesAsync(Path.Combine(_folder.Path, TemplateFileList.FileName), TemplateFileList.Write(["drive_c/b"]), Token);
        Assert.Equal(["drive_c/b"], (await new PrefixFileLister(TimeProvider.System).ListAsync(_folder.Path, Token)).Template!);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("damaged")]
    [InlineData("other type")]
    [InlineData("half a character")]
    [InlineData("locked")]
    [InlineData("too large")]
    [InlineData("link")]
    public void AListOfTheTemplatesFilesWithAProblemCountsAsNone(string problem)
    {
        var reader = new FakePrefixFolderReader().File("drive_c/a");
        _ = problem switch
        {
            "missing" => reader,
            "damaged" => reader.TemplateBytes("{"u8.ToArray()),
            "other type" => reader.TemplateBytes("{\"schema\":\"1\",\"paths\":[]}"u8.ToArray()),
            "half a character" => reader.TemplateBytes("{\"schema\":1,\"paths\":[\"\\ud800\"]}"u8.ToArray()),
            "too large" => reader.TemplateBytes(TemplateFileList.Write(["drive_c/a"]), PrefixFileLister.MaxTemplateListSize + 1),
            "link" => reader.Template("drive_c/a").Link(TemplateFileList.FileName),
            _ => reader.Template("drive_c/a"),
        };
        reader.TemplateListIsLocked = problem == "locked";

        var list = reader.List();

        Assert.Null(list.Template);
        Assert.True(list.IsWhole);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APrefixThatCannotBeReadIsNotOneThatIsMissing(bool itsNamesOnly)
    {
        var reader = new FakePrefixFolderReader().File("a");
        _ = (itsNamesOnly ? reader.LockedFolders : reader.LockedEntries).Add(string.Empty);

        var list = reader.List();

        Assert.Equal(PrefixFolderState.Unreadable, list.State);
        Assert.False(list.IsWhole);
    }

    [Fact]
    public void ANameThatAFolderGivesTwiceIsListedOnce()
    {
        var reader = new FakePrefixFolderReader().File("drive_c/a").File("drive_c/b");
        reader.Repeated.UnionWith(["drive_c", "drive_c/a"]);

        Assert.Equal(["drive_c/a", "drive_c/b"], reader.List(3).Files.Select(file => file.Path));
        Assert.Null(reader.List(3).Limit);
    }

    [Fact]
    public void TheWalkStopsAtItsLimitAndSaysSo()
    {
        var reader = new FakePrefixFolderReader().File("a").File("b").File("deep/er/c");

        Assert.Null(reader.List(5).Limit);
        var cut = reader.List(4);

        Assert.Equal(4, cut.Limit);
        Assert.Equal(["a", "b"], cut.Files.Select(file => file.Path));
        Assert.False(cut.IsWhole);
    }

    [Fact]
    public async Task CancellingStopsTheWalkBetweenTwoEntries()
    {
        using var cancellation = new CancellationTokenSource();
        var reads = 0;
        var reader = new FakePrefixFolderReader().File("a").File("b").File("c");
        reader.OnRead = path =>
        {
            if (path.Length > 0)
            {
                reads++;
                cancellation.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new PrefixFileLister(reader, TimeProvider.System, 10).ListAsync(FakePrefixFolderReader.Root, cancellation.Token));

        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task TheWalkRunsOffTheCallersThread()
    {
        using var release = new ManualResetEventSlim();
        var reader = new FakePrefixFolderReader().File("a");
        reader.OnRead = _ => release.Wait(TimeSpan.FromSeconds(30));

        // On the caller's thread this call would wait for the release that comes after it.
        var listing = new PrefixFileLister(reader, TimeProvider.System, 10).ListAsync(FakePrefixFolderReader.Root, Token);
        Assert.False(listing.IsCompleted);
        release.Set();

        Assert.Equal(1, (await listing).Count);
    }

    // Files and folders come and go while the walks run, as while a session writes.
    [Fact]
    public async Task ListsWhileFilesAreWrittenAndDeleted()
    {
        for (var i = 0; i < 20; i++)
        {
            Plant($"stays/{i}", "x");
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var rounds = 0;
        var writing = Task.Run(
            () =>
            {
                for (var round = 0; !stop.IsCancellationRequested; round++)
                {
                    var folder = Path.Combine(_folder.Path, "moves", $"{round % 7}");
                    try
                    {
                        Directory.CreateDirectory(folder);
                        for (var i = 0; i < 10; i++)
                        {
                            File.WriteAllText(Path.Combine(folder, $"{i}"), "text");
                        }

                        Directory.Delete(folder, recursive: true);
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        // On Windows the walk holds a folder open while it reads its names.
                    }

                    Interlocked.Increment(ref rounds);
                }
            },
            Token);
        var lister = new PrefixFileLister(TimeProvider.System);

        for (var walk = 0; walk < 50 || Volatile.Read(ref rounds) < 50; walk++)
        {
            var list = await lister.ListAsync(_folder.Path, Token);

            Assert.Equal(PrefixFolderState.Listed, list.State);
            Assert.Equal(20, list.Files.Count(file => file.Path.StartsWith("stays/", StringComparison.Ordinal)));
            Assert.All(list.Files, file => Assert.False(file.IsLink));
            Assert.All(list.Files, file => Assert.InRange(file.LastWrite.Year, 2000, 9999));
        }

        await stop.CancelAsync();
        await writing;
    }

    private string Plant(string path, string content)
    {
        var full = Path.Combine([_folder.Path, .. path.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }
}

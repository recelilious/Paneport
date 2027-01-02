// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// The listings of the physical prefix files that the save export (S7.0.2) relies on: a file's size in
// the tree, and the folders that lie directly in a folder.
public sealed class PhysicalPrefixFilesTests
{
    [Fact]
    public void AFileEntryHoldsItsSizeAndTheOtherEntriesHoldNone()
    {
        using var folder = new TemporaryFolder();
        PrefixWorkspace.Write(folder.Path, "a/b.txt", "12345");
        File.WriteAllBytes(Path.Combine(folder.Path, "empty.bin"), []);

        var entries = new PhysicalPrefixFiles().List(folder.Path);

        (string Path, PrefixEntryKind Kind, long Length)[] expected =
        [
            ("a", PrefixEntryKind.Directory, 0),
            ("a/b.txt", PrefixEntryKind.File, 5),
            ("empty.bin", PrefixEntryKind.File, 0),
        ];
        Assert.Equal(expected, entries.Select(entry => (entry.Path, entry.Kind, entry.Length)));
    }

    [Fact]
    public void AListThatIsNotDeepHoldsOnlyWhatLiesDirectlyInTheFolder()
    {
        using var folder = new TemporaryFolder();
        PrefixWorkspace.Write(folder.Path, "a/b.txt", "12345");
        PrefixWorkspace.Write(folder.Path, "c.ini", "1");

        var entries = new PhysicalPrefixFiles().List(folder.Path, isDeep: false);

        Assert.Equal(
            [("a", PrefixEntryKind.Directory, 0L), ("c.ini", PrefixEntryKind.File, 1L)],
            entries.Select(entry => (entry.Path, entry.Kind, entry.Length)));
    }

    [Fact]
    public void CopyFileCopiesInChunksAndReturnsTheBytesCopied()
    {
        using var folder = new TemporaryFolder();
        var content = new byte[(3 * 1024 * 1024) + 17];
        new Random(3).NextBytes(content);
        var source = Path.Combine(folder.Path, "source.bin");
        var destination = Path.Combine(folder.Path, "copy.bin");
        File.WriteAllBytes(source, content);

        var copied = new PhysicalPrefixFiles().CopyFile(source, destination, CancellationToken.None);

        Assert.Equal(content.Length, copied);
        Assert.Equal(content, File.ReadAllBytes(destination));
    }

    [Fact]
    public void ACopyThatIsCancelledStopsInTheFileAndLeavesNothingUnderTheDestinationName()
    {
        using var folder = new TemporaryFolder();
        var source = Path.Combine(folder.Path, "source.bin");
        var destination = Path.Combine(folder.Path, "copy.bin");
        File.WriteAllBytes(source, new byte[4 * 1024 * 1024]);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => new PhysicalPrefixFiles().CopyFile(source, destination, cancel.Token));

        Assert.False(File.Exists(destination));
        Assert.Equal(4 * 1024 * 1024, new FileInfo(source).Length);
    }

    [Fact]
    public void ListFoldersNamesTheFoldersThatLieDirectlyInAFolderInOrdinalOrder()
    {
        using var folder = new TemporaryFolder();
        PrefixWorkspace.Write(folder.Path, "b/deeper/file.txt", "x");
        PrefixWorkspace.Write(folder.Path, "A/file.txt", "x");
        PrefixWorkspace.Write(folder.Path, ".hidden/file.txt", "x");
        PrefixWorkspace.Write(folder.Path, "loose.txt", "x");

        var names = new PhysicalPrefixFiles().ListFolders(folder.Path);

        Assert.Equal([".hidden", "A", "b"], names);
    }

    [Fact]
    public void ListFoldersLeavesOutLinksAndAFolderThatIsMissingHasNone()
    {
        using var folder = new TemporaryFolder();
        var target = Path.Combine(folder.Path, "target");
        Directory.CreateDirectory(Path.Combine(folder.Path, "real"));
        Directory.CreateDirectory(target);
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(folder.Path, "link"), target))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var files = new PhysicalPrefixFiles();

        Assert.Equal(["real", "target"], files.ListFolders(folder.Path));
        Assert.Empty(files.ListFolders(Path.Combine(folder.Path, "missing")));
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Tests.Prefixes;
using Xunit;

namespace Paneport.Core.Tests.Saves;

// S7.0.2: the export of the prefixes' user folders against real temporary folders. The container's
// Documents/Saves folder stands in for the one that the Files app shows. The tests that copy compare
// the copy with the user folder file by file; the ones that fail or cancel check that the Saves
// folder holds nothing of the export afterwards.
public sealed class SaveExporterTests
{
    private const string FirstName = "shared-20261115T120000Z";

    [Fact]
    public async Task TheExportCopiesTheUserFolderFileByFile()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddSystemFiles("shared");
        var user = workspace.UserFolderOf("shared");

        var result = await workspace.Exporter().ExportAsync(null, CancellationToken.None);

        var export = Assert.Single(result.Exports);
        Assert.Equal(("shared", FirstName), (export.PrefixName, export.FolderName));
        Assert.Equal(SaveWorkspace.UserFileCount, export.Files);
        Assert.Equal(SaveWorkspace.SizeOf(user), export.Bytes);
        Assert.Equal(export.Files, result.Files);
        Assert.Equal(export.Bytes, result.Bytes);
        Assert.Equal(0, result.SkippedLinks);

        // The copy holds the same paths, sizes and bytes, with the empty folder and the dot file, and
        // nothing from outside the user folder.
        var copy = Path.Combine(workspace.SavesFolder, FirstName);
        var described = SaveWorkspace.Describe(user);
        Assert.Contains("Saved Games/Empty Folder/", described);
        Assert.Equal(described, SaveWorkspace.Describe(copy));
        Assert.Equal([FirstName], workspace.SavesEntries());
        Assert.False(Directory.Exists(Path.Combine(copy, "drive_c")));
        Assert.False(File.Exists(Path.Combine(copy, "user.reg")));
    }

    [Fact]
    public async Task NothingInsideAPrefixChangesAndNothingOutsideTheSavesFolderIsWritten()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddSystemFiles("shared");
        workspace.AddUserFiles("steam-480");
        var before = SaveWorkspace.Describe(workspace.PrefixesFolder);
        var files = new WatchedPrefixFiles();

        await workspace.Exporter(files).ExportAsync(null, CancellationToken.None);

        Assert.Equal(before, SaveWorkspace.Describe(workspace.PrefixesFolder));
        Assert.NotEmpty(files.Changes);
        Assert.All(files.Changes, path => Assert.StartsWith(workspace.SavesFolder, path, StringComparison.Ordinal));
    }

    [Fact]
    public async Task EachPrefixWithAUserFolderGetsAFolderOfItsOwn()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("steam-480");
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("local-mygame");

        // Not exported: a staging folder that an install left behind, a folder that has no prefix's
        // name, a prefix without a user folder, a prefix whose only user is another one, and a file.
        workspace.AddUserFiles(".staging-shared");
        workspace.AddUserFiles("Not A Prefix");
        workspace.Write("empty", "drive_c/windows/win.ini", "ini");
        workspace.Write("others", "drive_c/users/Public/Desktop/shared.txt", "public");
        File.WriteAllText(Path.Combine(workspace.PrefixesFolder, "loose.txt"), "a file");

        var result = await workspace.Exporter().ExportAsync(null, CancellationToken.None);

        Assert.Equal(["local-mygame", "shared", "steam-480"], result.Exports.Select(export => export.PrefixName));
        string[] names = ["local-mygame-20261115T120000Z", FirstName, "steam-480-20261115T120000Z"];
        Assert.Equal(names, result.Exports.Select(export => export.FolderName));
        Assert.Equal(names, workspace.SavesEntries());
        foreach (var export in result.Exports)
        {
            Assert.Equal(
                SaveWorkspace.Describe(workspace.UserFolderOf(export.PrefixName)),
                SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, export.FolderName)));
        }

        Assert.Equal(SaveWorkspace.UserFileCount * 3, result.Files);
    }

    [Fact]
    public async Task AnExportThatFindsTheNameTakenGetsANumberAndReplacesNothing()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var exporter = workspace.Exporter();

        var first = await exporter.ExportAsync(null, CancellationToken.None);
        var firstTree = SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName));

        // The user plays on, and exports in the same second, and then an hour and a half later.
        File.WriteAllText(Path.Combine(workspace.UserFolderOf("shared"), SaveWorkspace.SlotPath), "a later save");
        var second = await exporter.ExportAsync(null, CancellationToken.None);
        workspace.Clock.Advance(TimeSpan.FromMinutes(90));
        var third = await exporter.ExportAsync(null, CancellationToken.None);

        Assert.Equal(FirstName, Assert.Single(first.Exports).FolderName);
        Assert.Equal(FirstName + "-2", Assert.Single(second.Exports).FolderName);
        Assert.Equal("shared-20261115T133000Z", Assert.Single(third.Exports).FolderName);
        Assert.Equal(
            [FirstName, FirstName + "-2", "shared-20261115T133000Z"],
            workspace.SavesEntries());
        Assert.Equal(firstTree, SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName)));
        Assert.Equal("a later save", File.ReadAllText(Path.Combine(workspace.SavesFolder, FirstName + "-2", SaveWorkspace.SlotPath.Replace('/', Path.DirectorySeparatorChar))));
        Assert.Equal(
            SaveWorkspace.Describe(workspace.UserFolderOf("shared")),
            SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, "shared-20261115T133000Z")));
    }

    [Fact]
    public async Task TwoExportsStartedTogetherRunOneAfterTheOther()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var exporter = workspace.Exporter();

        var results = await Task.WhenAll(
            exporter.ExportAsync(null, CancellationToken.None),
            exporter.ExportAsync(null, CancellationToken.None));

        Assert.Equal([FirstName, FirstName + "-2"], workspace.SavesEntries());
        Assert.Equal(
            [FirstName, FirstName + "-2"],
            results.Select(result => Assert.Single(result.Exports).FolderName).Order(StringComparer.Ordinal));
        var user = SaveWorkspace.Describe(workspace.UserFolderOf("shared"));
        Assert.All(workspace.SavesEntries(), name => Assert.Equal(user, SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, name))));
    }

    [Fact]
    public async Task LinksAreLeftOutCountedAndNeverFollowed()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var outside = Path.Combine(workspace.Container, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "not a save");
        var user = workspace.UserFolderOf("shared");
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(user, "Documents", "linked-folder"), outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var linked = new List<string> { "Documents/linked-folder" };
        if (LinkSupport.TryCreateFileLink(Path.Combine(user, "linked-file"), Path.Combine(outside, "secret.txt")))
        {
            linked.Add("linked-file");
        }

        var result = await workspace.Exporter().ExportAsync(null, CancellationToken.None);

        var copy = Path.Combine(workspace.SavesFolder, FirstName);
        Assert.Equal(linked.Count, result.SkippedLinks);
        Assert.False(Directory.Exists(Path.Combine(copy, "Documents", "linked-folder")));
        Assert.False(File.Exists(Path.Combine(copy, "linked-file")));
        var copied = SaveWorkspace.Describe(copy);
        Assert.DoesNotContain(copied, line => line.Contains("secret", StringComparison.Ordinal));

        // The copy is the user folder without its links, and the exporter changed nothing outside.
        var expected = SaveWorkspace.Describe(user)
            .Where(line => !linked.Any(path => line.StartsWith(path, StringComparison.Ordinal)))
            .ToList();
        Assert.Equal(expected, copied);
        Assert.Equal("not a save", File.ReadAllText(Path.Combine(outside, "secret.txt")));
    }

    [Fact]
    public async Task AUserFolderThatIsALinkIsNotExported()
    {
        using var workspace = new SaveWorkspace();
        var elsewhere = Path.Combine(workspace.Container, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(elsewhere, "secret.txt"), "not a save");
        var users = Path.Combine(workspace.PrefixOf("shared"), "drive_c", "users");
        Directory.CreateDirectory(users);
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(users, "paneport"), elsewhere))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var result = await workspace.Exporter().ExportAsync(null, CancellationToken.None);

        Assert.Empty(result.Exports);
        Assert.Empty(workspace.SavesEntries());
    }

    [Fact]
    public async Task WithoutAUserFolderThereIsNothingToExportAndNothingIsCreated()
    {
        using var workspace = new SaveWorkspace();
        var exporter = workspace.Exporter();

        // No prefixes folder at all, as on a device that has not installed a prefix.
        var none = await exporter.ExportAsync(null, CancellationToken.None);
        workspace.Write("shared", "drive_c/windows/win.ini", "ini");
        var withoutUser = await exporter.ExportAsync(null, CancellationToken.None);

        Assert.Empty(none.Exports);
        Assert.Empty(withoutUser.Exports);
        Assert.Equal(0, none.Files);
        Assert.Equal(0, withoutUser.Bytes);
        Assert.False(Directory.Exists(workspace.SavesFolder));
    }

    [Fact]
    public async Task ACancelledExportLeavesNothingBehindAndTouchesNoEarlierExport()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("steam-480");
        await workspace.Exporter().ExportAsync(null, CancellationToken.None);
        var before = SaveWorkspace.Describe(workspace.SavesFolder);
        workspace.Clock.Advance(TimeSpan.FromMinutes(5));
        using var cancel = new CancellationTokenSource();
        var files = new WatchedPrefixFiles(copies =>
        {
            if (copies == 4)
            {
                cancel.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => workspace.Exporter(files).ExportAsync(null, cancel.Token));

        Assert.Equal(before, SaveWorkspace.Describe(workspace.SavesFolder));
        Assert.Equal(["shared-20261115T120000Z", "steam-480-20261115T120000Z"], workspace.SavesEntries());
        Assert.NotEqual(0, files.Copies);
    }

    [Fact]
    public async Task AFailedCopyLeavesNothingBehindAndTheMessageNamesNoPath()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("steam-480");
        var files = new FlakyPrefixFiles(failAfterCopies: 9);

        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, CancellationToken.None));

        Assert.Equal("The saves could not be exported (IOException).", failure.Message);
        Assert.IsType<IOException>(failure.InnerException);
        Assert.Equal(9, files.Copies);
        Assert.Empty(workspace.SavesEntries());
        AssertLogHoldsNoPathOrName(workspace);
        Assert.Contains(workspace.Log.Lines, line => line.Message.Contains("IOException", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARenameThatFailsKeepsTheFolderThatIsWholeAndRemovesTheRest()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("steam-480");
        var files = new WatchedPrefixFiles(failMove: 2);

        await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, CancellationToken.None));

        Assert.Equal([FirstName], workspace.SavesEntries());
        Assert.Equal(
            SaveWorkspace.Describe(workspace.UserFolderOf("shared")),
            SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName)));
    }

    [Fact]
    public async Task AnExportThatDoesNotFitIsRefusedBeforeAnythingIsCopied()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var size = SaveWorkspace.SizeOf(workspace.UserFolderOf("shared"));
        var files = new FlakyPrefixFiles();
        workspace.FreeBytes = size + SaveExporter.SpaceMargin - 1;

        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, CancellationToken.None));

        Assert.Equal("There is not enough free space to export the saves.", failure.Message);
        Assert.Equal(0, files.Copies);
        Assert.False(Directory.Exists(workspace.SavesFolder));

        // The margin is the least that must stay free; an unknown amount does not refuse.
        workspace.FreeBytes = size + SaveExporter.SpaceMargin;
        Assert.Single((await workspace.Exporter().ExportAsync(null, CancellationToken.None)).Exports);
        workspace.FreeBytes = null;
        Assert.Single((await workspace.Exporter().ExportAsync(null, CancellationToken.None)).Exports);
    }

    [Fact]
    public async Task ALeftoverStagingFolderGoesAndNothingElseInTheSavesFolderDoes()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        Directory.CreateDirectory(Path.Combine(workspace.SavesFolder, ".staging-shared-20250101T000000Z", "Desktop"));
        File.WriteAllText(Path.Combine(workspace.SavesFolder, ".staging-shared-20250101T000000Z", "Desktop", "half.txt"), "half a copy");
        Directory.CreateDirectory(Path.Combine(workspace.SavesFolder, "Old Export"));
        File.WriteAllText(Path.Combine(workspace.SavesFolder, "Old Export", "keep.txt"), "kept");
        File.WriteAllText(Path.Combine(workspace.SavesFolder, ".hidden-note"), "also kept");
        File.WriteAllText(Path.Combine(workspace.SavesFolder, "note.txt"), "kept too");

        await workspace.Exporter().ExportAsync(null, CancellationToken.None);

        Assert.Equal([".hidden-note", "Old Export", "note.txt", FirstName], workspace.SavesEntries());
        Assert.Equal("kept", File.ReadAllText(Path.Combine(workspace.SavesFolder, "Old Export", "keep.txt")));
        Assert.Equal("also kept", File.ReadAllText(Path.Combine(workspace.SavesFolder, ".hidden-note")));
        Assert.Equal("kept too", File.ReadAllText(Path.Combine(workspace.SavesFolder, "note.txt")));
    }

    [Fact]
    public async Task TheProgressNeverRunsBackwardAndEndsAtTheWholeSize()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var size = SaveWorkspace.SizeOf(workspace.UserFolderOf("shared"));
        var reports = new List<SaveExportProgress>();

        await workspace.Exporter().ExportAsync(new ImmediateProgress<SaveExportProgress>(reports.Add), CancellationToken.None);

        Assert.NotEmpty(reports);
        Assert.Equal(new SaveExportProgress(size, size), reports[^1]);
        Assert.Equal(reports.Order(Comparer<SaveExportProgress>.Create((left, right) => left.CopiedBytes.CompareTo(right.CopiedBytes))), reports);
        Assert.All(reports, report => Assert.Equal(size, report.TotalBytes));
    }

    [Fact]
    public async Task ThousandsOfSmallFilesAreReportedInStepsAndNotOneByOne()
    {
        using var workspace = new SaveWorkspace();
        for (var number = 0; number < 200; number++)
        {
            workspace.Write("shared", $"{SaveWorkspace.User}Saves/file{number}.dat", "0123456789");
        }

        var reports = new List<SaveExportProgress>();
        await workspace.Exporter().ExportAsync(new ImmediateProgress<SaveExportProgress>(reports.Add), CancellationToken.None);

        Assert.InRange(reports.Count, 2, 10);
        Assert.Equal(new SaveExportProgress(2000, 2000), reports[^1]);
    }

    [Fact]
    public async Task AnInstalledPrefixIsExportedWithItsUserFolderOnly()
    {
        using var workspace = new SaveWorkspace();
        workspace.Prefixes.MakeTemplate(
            1,
            new Dictionary<string, string>
            {
                ["drive_c/windows/system32/a.dll"] = "a1",
                ["drive_c/users/paneport/Desktop/readme.txt"] = "template",
                ["drive_c/users/Public/Desktop/shared.txt"] = "public",
                ["system.reg"] = "system1",
                ["user.reg"] = "user1",
            },
            "drive_c/windows/");
        await workspace.Prefixes.Install();
        workspace.Write(PrefixNames.Shared, SaveWorkspace.User + "Documents/save.dat", "progress");

        var result = await workspace.Exporter().ExportAsync(null, CancellationToken.None);

        var copy = Path.Combine(workspace.SavesFolder, Assert.Single(result.Exports).FolderName);
        Assert.Equal(SaveWorkspace.Describe(workspace.UserFolderOf(PrefixNames.Shared)), SaveWorkspace.Describe(copy));
        Assert.Equal(
            ["Desktop/", "Desktop/readme.txt=template", "Documents/", "Documents/save.dat=progress"],
            PrefixWorkspace.Tree(copy));
    }

    [Fact]
    public async Task TheLogHoldsCountsAndNoPathOrName()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");

        await workspace.Exporter().ExportAsync(null, CancellationToken.None);

        AssertLogHoldsNoPathOrName(workspace);
        Assert.Contains(
            workspace.Log.Lines,
            line => line.Message == "Exported saves (folders 1, files 7, links left out 0).");
    }

    private static void AssertLogHoldsNoPathOrName(SaveWorkspace workspace)
    {
        Assert.NotEmpty(workspace.Log.Lines);
        foreach (var line in workspace.Log.Lines)
        {
            Assert.DoesNotContain(workspace.Container, line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(workspace.Container.Replace('\\', '/'), line.Message, StringComparison.OrdinalIgnoreCase);
            foreach (var name in new[] { "slot", "readme", "Some Game", "shared", "steam", "Documents" })
            {
                Assert.DoesNotContain(name, line.Message, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}

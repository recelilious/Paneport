// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Tests.Prefixes;
using Xunit;

namespace Paneport.Core.Tests.Saves;

// S7.0.2: the export of the prefixes' user folders against real temporary folders. The container's
// Documents/Saves folder stands in for the one that the Files app shows, and its
// Library/Caches/Paneport/save-export folder for the staging folders. The tests that copy compare the
// copy with the user folder file by file; the ones that fail or cancel check that the Saves folder
// holds nothing of the export afterwards, and that nothing in it, whatever its name, was deleted.
public sealed class SaveExporterTests
{
    private const string FirstName = "shared-20261115T120000Z";
    private const string User = "drive_c/users/paneport/";

    [Fact]
    public async Task TheExportCopiesTheUserFolderFileByFile()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var user = workspace.UserFolderOf("shared");

        var result = await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

        var export = Assert.Single(result.Exports);
        Assert.Equal(("shared", FirstName), (export.SourceName, export.FolderName));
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
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task TheExportOfOneTitleHoldsOnlyTheWindowsFilesOfItsOwn()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("local-lantern");
        using var exporter = workspace.Exporter();

        var own = await exporter.ExportAsync(TitleId.Local("lantern"), null, CancellationToken.None);
        var none = await exporter.ExportAsync(TitleId.Local("harbor"), null, CancellationToken.None);

        Assert.Equal("local-lantern", Assert.Single(own.Exports).SourceName);
        Assert.Empty(none.Exports);
        Assert.Equal(["local-lantern-20261115T120000Z"], workspace.SavesEntries());
    }

    // The deletion of a title's Windows files: none while an export reads, and an export waits for one.
    [Fact]
    public async Task NoWindowsFilesAreDeletedUnderAnExport()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        using var gate = new FileWorkGate();
        var refused = new List<bool>();
        var files = new WatchedPrefixFiles(beforeCopy: _ => refused.Add(gate.TryKeepOut() is null));
        using var exporter = workspace.Exporter(files, work: gate);
        var deletion = gate.TryKeepOut();

        var export = exporter.ExportAsync(null, null, CancellationToken.None);

        Assert.False(export.IsCompleted);
        Assert.Empty(refused);

        deletion!.Dispose();
        Assert.Equal(SaveWorkspace.UserFileCount, (await export).Files);
        Assert.Equal(SaveWorkspace.UserFileCount, refused.Count);
        Assert.DoesNotContain(false, refused);
        Assert.False(gate.IsRead);
    }

    [Theory]
    [InlineData("AppData/Local/Steam")]
    [InlineData("AppData/LocalLow/Steam")]
    [InlineData("AppData/Roaming/Steam")]
    [InlineData("appdata/local/STEAM")]
    public async Task TheDataOfValvesClientStaysInThePrefix(string folder)
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var saves = SaveWorkspace.Describe(workspace.UserFolderOf("shared"));

        // The free space is enough for the saves alone: the files of the client do not count.
        workspace.FreeBytes = SaveWorkspace.SizeOf(workspace.UserFolderOf("shared")) + SaveExporter.SpaceMargin;
        workspace.Write("shared", User + folder + "/local.vdf", "a sign-in");
        workspace.Write("shared", User + folder + "/htmlcache/Cookies", "another sign-in");

        var result = await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

        var copy = SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName));
        Assert.Equal(SaveWorkspace.UserFileCount, result.Files);
        Assert.DoesNotContain(copy, line => line.Contains("steam", StringComparison.OrdinalIgnoreCase));
        Assert.All(saves, line => Assert.Contains(line, copy));
        Assert.True(File.Exists(Path.Combine(workspace.UserFolderOf("shared"), folder, "local.vdf")));
    }

    [Fact]
    public async Task AFolderWhoseNameOnlyBeginsLikeTheClientsIsExported()
    {
        using var workspace = new SaveWorkspace();
        workspace.Write("shared", User + "AppData/Local/Steamboat/save.dat", "a save");
        workspace.Write("shared", User + "AppData/Local/Some Game/Steam/save.dat", "a save");
        workspace.Write("shared", User + "Saved Games/Steam/save.dat", "a save");

        var result = await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

        Assert.Equal(3, result.Files);
        Assert.Equal(
            SaveWorkspace.Describe(workspace.UserFolderOf("shared")),
            SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName)));
    }

    [Fact]
    public async Task NothingInsideAPrefixChangesAndTheSavesFolderOnlyGainsTheFinishedFolders()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddSystemFiles("shared");
        workspace.AddUserFiles("steam-480");
        var before = SaveWorkspace.Describe(workspace.PrefixesFolder);
        var files = new WatchedPrefixFiles();

        var result = await workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None);

        Assert.Equal(before, SaveWorkspace.Describe(workspace.PrefixesFolder));
        Assert.NotEmpty(files.Changes);

        // Every call that writes lies in the staging folder or in the Saves folder, and none in a prefix.
        // In the Saves folder the calls make the folder itself and rename the finished folders into it,
        // and nothing there is deleted: what the run deletes is its own staging folder.
        Assert.All(
            files.Changes,
            path => Assert.True(
                IsInside(workspace.StagingFolder, path) || IsInside(workspace.SavesFolder, path),
                "A call changes something outside the staging folder and the Saves folder."));
        Assert.Equal(
            [workspace.SavesFolder, .. result.Exports.Select(export => Path.Combine(workspace.SavesFolder, export.FolderName))],
            files.Changes.Where(path => IsInside(workspace.SavesFolder, path)).Distinct().Order(StringComparer.Ordinal));
        Assert.NotEmpty(files.Deletes);
        Assert.All(
            files.Deletes,
            path => Assert.True(IsInside(workspace.StagingFolder, path), "A call deletes outside the staging folder."));
    }

    [Fact]
    public async Task EachRunStagesInAFolderOfItsOwn()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var files = new WatchedPrefixFiles();
        var exporter = workspace.Exporter(files);

        await exporter.ExportAsync(null, null, CancellationToken.None);
        await exporter.ExportAsync(null, null, CancellationToken.None);

        var runs = files.Changes
            .Where(path => string.Equals(Path.GetDirectoryName(path), workspace.StagingFolder, StringComparison.Ordinal))
            .Distinct()
            .ToList();
        Assert.Equal(2, runs.Count);
        Assert.All(runs, run => Assert.Matches("^[0-9a-f]{32}$", Path.GetFileName(run)));
        Assert.Empty(workspace.StagingEntries());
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
        workspace.Write("empty", "drive_c/windows/system32/a.dll", "dll");
        workspace.Write("others", "drive_c/users/other/Desktop/shared.txt", "another");
        File.WriteAllText(Path.Combine(workspace.PrefixesFolder, "loose.txt"), "a file");

        var result = await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

        Assert.Equal(["local-mygame", "shared", "steam-480"], result.Exports.Select(export => export.SourceName));
        string[] names = ["local-mygame-20261115T120000Z", FirstName, "steam-480-20261115T120000Z"];
        Assert.Equal(names, result.Exports.Select(export => export.FolderName));
        Assert.Equal(names, workspace.SavesEntries());
        foreach (var export in result.Exports)
        {
            Assert.Equal(
                SaveWorkspace.Describe(workspace.UserFolderOf(export.SourceName)),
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

        var first = await exporter.ExportAsync(null, null, CancellationToken.None);
        var firstTree = SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName));

        // The user plays on, and exports in the same second, and then an hour and a half later.
        File.WriteAllText(Path.Combine(workspace.UserFolderOf("shared"), SaveWorkspace.SlotPath), "a later save");
        var second = await exporter.ExportAsync(null, null, CancellationToken.None);
        workspace.Clock.Advance(TimeSpan.FromMinutes(90));
        var third = await exporter.ExportAsync(null, null, CancellationToken.None);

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
            exporter.ExportAsync(null, null, CancellationToken.None),
            exporter.ExportAsync(null, null, CancellationToken.None));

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

        var result = await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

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

        var result = await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

        Assert.Empty(result.Exports);
        Assert.Empty(workspace.SavesEntries());
    }

    [Fact]
    public async Task WithoutAUserFolderThereIsNothingToExportAndNothingIsCreated()
    {
        using var workspace = new SaveWorkspace();
        var exporter = workspace.Exporter();

        // No prefixes folder at all, as on a device that has not installed a prefix.
        var none = await exporter.ExportAsync(null, null, CancellationToken.None);
        workspace.Write("shared", "drive_c/windows/system32/a.dll", "dll");
        var withoutUser = await exporter.ExportAsync(null, null, CancellationToken.None);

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
        await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);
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
            () => workspace.Exporter(files).ExportAsync(null, null, cancel.Token));

        Assert.Equal(before, SaveWorkspace.Describe(workspace.SavesFolder));
        Assert.Equal(["shared-20261115T120000Z", "steam-480-20261115T120000Z"], workspace.SavesEntries());
        Assert.Empty(workspace.StagingEntries());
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
            () => workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None));

        Assert.Equal("The saves could not be exported (IOException).", failure.Message);
        Assert.IsType<IOException>(failure.InnerException);
        Assert.Equal(9, files.Copies);
        Assert.Empty(workspace.SavesEntries());
        Assert.Empty(workspace.StagingEntries());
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

        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None));

        // The report says how many folders were added, with counts only and no path.
        Assert.Equal(
            "The saves could not be exported (IOException). 1 of 2 folders were already added to the Saves folder and are whole; "
            + "the export of the others failed.",
            failure.Message);
        Assert.IsType<IOException>(failure.InnerException);
        Assert.Contains(
            workspace.Log.Lines,
            line => line.Message.Contains("1 of 2 folders", StringComparison.Ordinal));
        AssertLogHoldsNoPathOrName(workspace);

        Assert.Equal([FirstName], workspace.SavesEntries());
        Assert.Equal(
            SaveWorkspace.Describe(workspace.UserFolderOf("shared")),
            SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName)));

        // What was not renamed went with the run's staging folder; nothing in the Saves folder did.
        Assert.Empty(workspace.StagingEntries());
        Assert.DoesNotContain(files.Deletes, path => IsInside(workspace.SavesFolder, path));
    }

    [Fact]
    public async Task ARenameThatFindsItsNameTakenReplacesNothingAndFails()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("steam-480");
        var taken = Path.Combine(workspace.SavesFolder, FirstName);
        var keepsake = Path.Combine(taken, "keepsake.txt");

        // The name is free when the exporter chooses it, and taken when the rename comes.
        var files = new WatchedPrefixFiles(beforeMove: (number, final) =>
        {
            if (number == 1)
            {
                Directory.CreateDirectory(final);
                File.WriteAllText(Path.Combine(final, "keepsake.txt"), "the user's own");
            }
        });

        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None));

        // No rename had worked, so the message is the one of any other failure.
        Assert.Equal("The saves could not be exported (IOException).", failure.Message);
        Assert.Equal("the user's own", File.ReadAllText(keepsake));
        Assert.Equal([FirstName], workspace.SavesEntries());
        Assert.Equal(["keepsake.txt"], Directory.GetFileSystemEntries(taken).Select(Path.GetFileName));
        Assert.Empty(workspace.StagingEntries());
        AssertLogHoldsNoPathOrName(workspace);
    }

    [Fact]
    public async Task ARenameThatFindsItsNameTakenAfterAnotherWorkedKeepsTheFirstAndReplacesNothing()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("steam-480");
        var second = "steam-480-20261115T120000Z";
        var taken = Path.Combine(workspace.SavesFolder, second);

        // The first rename works; a name that was free when chosen is taken when the second comes.
        var files = new WatchedPrefixFiles(beforeMove: (number, final) =>
        {
            if (number == 2)
            {
                Directory.CreateDirectory(final);
                File.WriteAllText(Path.Combine(final, "keepsake.txt"), "the user's own");
            }
        });

        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None));

        Assert.Contains("1 of 2 folders were already added", failure.Message, StringComparison.Ordinal);
        Assert.Equal("the user's own", File.ReadAllText(Path.Combine(taken, "keepsake.txt")));
        Assert.Equal(["keepsake.txt"], Directory.GetFileSystemEntries(taken).Select(Path.GetFileName));
        Assert.Equal([FirstName, second], workspace.SavesEntries());
        Assert.Empty(workspace.StagingEntries());
        AssertLogHoldsNoPathOrName(workspace);
    }

    [Fact]
    public async Task ACancelInTheMiddleOfALargeFileStopsInsideItAndLeavesNoExport()
    {
        using var workspace = new SaveWorkspace();
        workspace.WriteBytes("shared", SaveWorkspace.User + "Saves/big.sav", new byte[8 * 1024 * 1024]);
        using var cancel = new CancellationTokenSource();

        // The only entry check has passed when the copy starts, so only the chunks can stop it.
        var files = new WatchedPrefixFiles(beforeCopyOf: _ => cancel.Cancel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => workspace.Exporter(files).ExportAsync(null, null, cancel.Token));

        Assert.Equal(1, files.Copies);
        // The copy itself stopped on the token and left no part of the file; a whole-file copy would not.
        Assert.True(files.CopyWasCancelled);
        Assert.False(files.CancelledCopyLeftFile);
        Assert.Empty(workspace.SavesEntries());
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task ProgressAndTheResultCountTheBytesCopiedWhenAFileChangesAfterTheListing()
    {
        using var workspace = new SaveWorkspace();
        workspace.WriteBytes("shared", SaveWorkspace.User + "Saves/grows.sav", new byte[1000]);
        workspace.WriteBytes("shared", SaveWorkspace.User + "Saves/shrinks.sav", new byte[3000]);
        var grows = Path.Combine(workspace.UserFolderOf("shared"), "Saves", "grows.sav");
        var shrinks = Path.Combine(workspace.UserFolderOf("shared"), "Saves", "shrinks.sav");

        // The listing has been taken when the first copy starts: one file gains bytes, the other loses them.
        var files = new WatchedPrefixFiles(beforeCopyOf: source =>
        {
            if (source == grows)
            {
                File.WriteAllBytes(grows, new byte[1700]);
            }
            else if (source == shrinks)
            {
                File.WriteAllBytes(shrinks, new byte[500]);
            }
        });
        var reports = new List<SaveExportProgress>();

        var result = await workspace.Exporter(files).ExportAsync(null, new ImmediateProgress<SaveExportProgress>(reports.Add), CancellationToken.None);

        var export = Assert.Single(result.Exports);
        Assert.Equal(2200, export.Bytes);
        Assert.Equal(2200, result.Bytes);
        var saves = Path.Combine(workspace.SavesFolder, export.FolderName, "Saves");
        Assert.Equal(1700, new FileInfo(Path.Combine(saves, "grows.sav")).Length);
        Assert.Equal(500, new FileInfo(Path.Combine(saves, "shrinks.sav")).Length);
        Assert.Equal(new SaveExportProgress(2200, 2200), reports[^1]);
        Assert.Equal(reports.Select(report => report.CopiedBytes).Order(), reports.Select(report => report.CopiedBytes));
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
            () => workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None));

        Assert.Equal("There is not enough free space to export the saves.", failure.Message);
        Assert.Equal(0, files.Copies);
        Assert.False(Directory.Exists(workspace.SavesFolder));
        Assert.False(Directory.Exists(workspace.StagingFolder));

        // The margin is the least that must stay free; an unknown amount does not refuse.
        workspace.FreeBytes = size + SaveExporter.SpaceMargin;
        Assert.Single((await workspace.Exporter().ExportAsync(null, null, CancellationToken.None)).Exports);
        workspace.FreeBytes = null;
        Assert.Single((await workspace.Exporter().ExportAsync(null, null, CancellationToken.None)).Exports);
    }

    [Fact]
    public async Task WhatTheUserKeepsInTheSavesFolderSurvivesEveryKindOfExport()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        workspace.AddUserFiles("steam-480");

        // Among the user's folders are two whose names start with a dot and the word that the staging
        // folders of an earlier version started with. The export may not tell its own work from the
        // user's by a name, and it deletes nothing in this folder.
        var saves = workspace.SavesFolder;
        Directory.CreateDirectory(Path.Combine(saves, ".staging-notes"));
        File.WriteAllText(Path.Combine(saves, ".staging-notes", "plan.txt"), "kept");
        Directory.CreateDirectory(Path.Combine(saves, ".staging-" + FirstName));
        File.WriteAllText(Path.Combine(saves, ".staging-" + FirstName, "plan.txt"), "kept too");
        Directory.CreateDirectory(Path.Combine(saves, "Old Export"));
        File.WriteAllText(Path.Combine(saves, "Old Export", "keep.txt"), "kept as well");
        File.WriteAllText(Path.Combine(saves, ".hidden-note"), "also kept");
        File.WriteAllText(Path.Combine(saves, "note.txt"), "kept again");
        var planted = SaveWorkspace.Describe(saves);

        void assertTheUsersFoldersAreUntouchedBy(WatchedPrefixFiles files)
        {
            Assert.Equal(planted, SaveWorkspace.Describe(saves));
            Assert.DoesNotContain(files.Deletes, path => IsInside(saves, path));
        }

        // An export that is refused for want of space.
        var enough = workspace.FreeBytes;
        workspace.FreeBytes = 0;
        var refused = new WatchedPrefixFiles();
        await Assert.ThrowsAsync<SaveExportException>(() => workspace.Exporter(refused).ExportAsync(null, null, CancellationToken.None));
        workspace.FreeBytes = enough;
        assertTheUsersFoldersAreUntouchedBy(refused);

        // One whose copy fails.
        var failed = new WatchedPrefixFiles(copies =>
        {
            if (copies == 3)
            {
                throw new IOException("The copy was interrupted.");
            }
        });
        await Assert.ThrowsAsync<SaveExportException>(() => workspace.Exporter(failed).ExportAsync(null, null, CancellationToken.None));
        assertTheUsersFoldersAreUntouchedBy(failed);

        // One whose first rename fails.
        var unrenamed = new WatchedPrefixFiles(failMove: 1);
        await Assert.ThrowsAsync<SaveExportException>(() => workspace.Exporter(unrenamed).ExportAsync(null, null, CancellationToken.None));
        assertTheUsersFoldersAreUntouchedBy(unrenamed);

        // One that is cancelled.
        using var cancel = new CancellationTokenSource();
        var cancelled = new WatchedPrefixFiles(copies =>
        {
            if (copies == 3)
            {
                cancel.Cancel();
            }
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => workspace.Exporter(cancelled).ExportAsync(null, null, cancel.Token));
        assertTheUsersFoldersAreUntouchedBy(cancelled);

        // And one that works, which only adds its folders.
        var good = new WatchedPrefixFiles();
        var result = await workspace.Exporter(good).ExportAsync(null, null, CancellationToken.None);
        Assert.Equal(2, result.Exports.Count);
        Assert.DoesNotContain(good.Deletes, path => IsInside(saves, path));
        Assert.Equal(
            planted,
            SaveWorkspace.Describe(saves).Where(line => result.Exports.All(export => !line.StartsWith(export.FolderName, StringComparison.Ordinal))));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task LeftoversInTheStagingFolderAreSweptBeforeTheSpaceIsChecked()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var leftover = workspace.AddStagingLeftover("earlier-run", "shared-20250101T000000Z");
        Directory.CreateDirectory(Path.Combine(workspace.StagingFolder, "another-run"));
        var seenAtTheCheck = new List<bool>();
        using var exporter = new SaveExporter(
            workspace.Container,
            new PhysicalPrefixFiles(),
            _ =>
            {
                seenAtTheCheck.Add(Directory.Exists(leftover));
                return 0;
            },
            workspace.Clock,
            workspace.Log);

        var failure = await Assert.ThrowsAsync<SaveExportException>(() => exporter.ExportAsync(null, null, CancellationToken.None));

        // The check found no free space and refused, and by then the leftovers were gone.
        Assert.Equal("There is not enough free space to export the saves.", failure.Message);
        Assert.Equal([false], seenAtTheCheck);
        Assert.Empty(workspace.StagingEntries());
        Assert.False(Directory.Exists(workspace.SavesFolder));
        Assert.Contains(workspace.Log.Lines, line => line.Message == "Removed staging folders that earlier exports left (2).");
    }

    [Fact]
    public async Task ALeftoverThatCannotBeDeletedStaysApartFromTheNextExport()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");

        // A run that the system ended left a copy with the very name that the next export takes, and a
        // file that is in no prefix. Its delete fails, as that of a folder with a file in use would.
        var leftover = workspace.AddStagingLeftover("earlier-run", FirstName);
        var files = new WatchedPrefixFiles(failDelete: path => path == leftover ? new IOException("The folder is in use.") : null);

        var result = await workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None);

        var copy = Path.Combine(workspace.SavesFolder, FirstName);
        Assert.Equal(FirstName, Assert.Single(result.Exports).FolderName);
        Assert.Equal(SaveWorkspace.Describe(workspace.UserFolderOf("shared")), SaveWorkspace.Describe(copy));
        Assert.False(File.Exists(Path.Combine(copy, "Desktop", "half.txt")));
        Assert.True(File.Exists(Path.Combine(leftover, FirstName, "Desktop", "half.txt")));
        Assert.All(workspace.StagingEntries(), entry => Assert.StartsWith("earlier-run", entry, StringComparison.Ordinal));
        Assert.Contains(workspace.Log.Lines, line => line.Message == "A staging folder stays: IOException.");
    }

    [Fact]
    public async Task AStagingFolderThatExistsAlreadyFailsTheExportInsteadOfTakingItsFiles()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var leftover = workspace.AddStagingLeftover("fixed-run", FirstName);
        var files = new WatchedPrefixFiles(failDelete: path => path == leftover ? new IOException("The folder is in use.") : null);

        // The run's staging folder has the name of the leftover, which the sweep could not delete.
        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files, () => "fixed-run").ExportAsync(null, null, CancellationToken.None));

        Assert.Equal("The saves could not be exported (IOException).", failure.Message);
        Assert.Equal(0, files.Copies);
        Assert.Empty(workspace.SavesEntries());

        // The folder is not this run's, so the run did not touch it.
        Assert.Equal(
            ["fixed-run", "fixed-run/" + FirstName, "fixed-run/" + FirstName + "/Desktop", "fixed-run/" + FirstName + "/Desktop/half.txt"],
            workspace.StagingEntries());
    }

    [Fact]
    public async Task AFailureWhileCleaningUpDoesNotReplaceTheFailureThatCameFirst()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var files = new WatchedPrefixFiles(
            copies =>
            {
                if (copies == 3)
                {
                    throw new IOException("The copy was interrupted.");
                }
            },
            failDelete: _ => new InvalidOperationException("The folder cannot be deleted."));

        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None));

        // The copy's failure is the one that is reported, and the half copy stays in the staging folder.
        Assert.Equal("The saves could not be exported (IOException).", failure.Message);
        Assert.Empty(workspace.SavesEntries());
        Assert.NotEmpty(workspace.StagingEntries());

        // The next export sweeps it away and copies the whole user folder.
        var result = await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

        Assert.Equal(FirstName, Assert.Single(result.Exports).FolderName);
        Assert.Equal(
            SaveWorkspace.Describe(workspace.UserFolderOf("shared")),
            SaveWorkspace.Describe(Path.Combine(workspace.SavesFolder, FirstName)));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task AnExceptionOfAnyOtherTypeBecomesASaveExportExceptionThatNamesOnlyItsType()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var files = new WatchedPrefixFiles(copies =>
        {
            if (copies == 2)
            {
                throw new NotSupportedException(workspace.Container + " is not supported.");
            }
        });

        var failure = await Assert.ThrowsAsync<SaveExportException>(
            () => workspace.Exporter(files).ExportAsync(null, null, CancellationToken.None));

        Assert.Equal("The saves could not be exported (NotSupportedException).", failure.Message);
        Assert.IsType<NotSupportedException>(failure.InnerException);
        Assert.Empty(workspace.SavesEntries());
        Assert.Empty(workspace.StagingEntries());
        AssertLogHoldsNoPathOrName(workspace);
        Assert.Contains(workspace.Log.Lines, line => line.Message.Contains("NotSupportedException", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheProgressNeverRunsBackwardAndEndsAtTheWholeSize()
    {
        using var workspace = new SaveWorkspace();
        workspace.AddUserFiles("shared");
        var size = SaveWorkspace.SizeOf(workspace.UserFolderOf("shared"));
        var reports = new List<SaveExportProgress>();

        await workspace.Exporter().ExportAsync(null, new ImmediateProgress<SaveExportProgress>(reports.Add), CancellationToken.None);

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
        await workspace.Exporter().ExportAsync(null, new ImmediateProgress<SaveExportProgress>(reports.Add), CancellationToken.None);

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
                ["system.reg"] = "WINE REGISTRY Version 2\n\n[Software\\\\Mill] 1\n\"a\"=\"system\"\n",
                ["user.reg"] = "WINE REGISTRY Version 2\n\n[Software\\\\Mill] 1\n\"a\"=\"user\"\n",
            },
            "drive_c/windows/");
        await workspace.Prefixes.Install();
        workspace.Write(PrefixNames.Shared, SaveWorkspace.User + "Documents/save.dat", "progress");

        var result = await workspace.Exporter(withTemplate: true).ExportAsync(null, null, CancellationToken.None);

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
        workspace.Write("shared", "user.reg", "WINE REGISTRY Version 2\n\n[Software\\\\Lantern] 1\n\"a\"=\"b\"\n");

        await workspace.Exporter().ExportAsync(null, null, CancellationToken.None);

        AssertLogHoldsNoPathOrName(workspace);
        Assert.Contains(
            workspace.Log.Lines,
            line => line.Message == "Exported saves (folders 1, files 8, links left out 0, titles not told apart 0, "
                + "large files left out 0, registry entries not read 0).");
    }

    // Whether a path is a folder or lies below it, in the form in which the exporter writes paths.
    private static bool IsInside(string folder, string path) =>
        path == folder || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static void AssertLogHoldsNoPathOrName(SaveWorkspace workspace)
    {
        Assert.NotEmpty(workspace.Log.Lines);
        foreach (var line in workspace.Log.Lines)
        {
            Assert.DoesNotContain(workspace.Container, line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(workspace.Container.Replace('\\', '/'), line.Message, StringComparison.OrdinalIgnoreCase);
            foreach (var name in new[] { "slot", "readme", "Some Game", "shared", "steam", "Documents", "Lantern" })
            {
                Assert.DoesNotContain(name, line.Message, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}

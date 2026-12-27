// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Tests.Saves;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// S8.5.9: the work of the file manager: new folder, rename, copy, move and delete
// (docs/design/file-manager.md).
public sealed class FileWorkTests
{
    private const FilePlaceKind Steam = FilePlaceKind.SteamTitle;
    private const FilePlaceKind Drive = FilePlaceKind.DriveC;
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<FilePlan> PlanAsync(
        FileManager manager, FileWork work, FilePlaceKind kind, string item, FilePlaceKind to = Imported, string folder = "")
    {
        var source = await LocationAsync(manager, kind, item);
        return work switch
        {
            FileWork.Copy => await manager.PlanCopyAsync([source], await LocationAsync(manager, to, folder), Token),
            FileWork.Move => await manager.PlanMoveAsync([source], await LocationAsync(manager, to, folder), Token),
            FileWork.Delete => await manager.PlanDeleteAsync([source], Token),
            FileWork.Rename => await manager.PlanRenameAsync(source, "renamed.bin", Token),
            _ => await manager.PlanNewFolderAsync(source, null, Token),
        };
    }

    private static Task<FileResult> RunAsync(FileManager manager, FilePlan plan, FileAnswer answer = FileAnswer.None) =>
        manager.RunAsync(plan, answer, null, Token);

    private static async Task<FileResult> DoneAsync(FileManager manager, FilePlan plan, FileAnswer answer = FileAnswer.None)
    {
        Assert.Null(plan.Refusal);
        var result = await RunAsync(manager, plan, answer);
        Assert.Null(result.Refusal);
        return result;
    }

    [Fact]
    public async Task ANewFolderTakesTheFirstFreeName()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "NEW FOLDER 2");
        var manager = workspace.Manager();

        for (var i = 0; i < 3; i++)
        {
            await DoneAsync(manager, await PlanAsync(manager, FileWork.NewFolder, Imported, string.Empty));
        }

        Assert.Equal(
            ["NEW FOLDER 2", "New folder", "New folder 3", "New folder 4"],
            Directory.EnumerateFileSystemEntries(workspace.Imported).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("a:b", FileProblem.BadName)]
    [InlineData("a/b", FileProblem.BadName)]
    [InlineData("..", FileProblem.BadName)]
    [InlineData("name.", FileProblem.BadName)]
    [InlineData("CON.txt", FileProblem.BadName)]
    [InlineData("OTHER.txt", FileProblem.NameTaken)]
    [InlineData("a.txt", FileProblem.AlreadyHere)]
    public async Task ARenameTakesANameOfWindowsThatNothingElseHas(string name, FileProblem problem)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a.txt");
        Write(workspace.Imported, "other.txt");
        var manager = workspace.Manager();

        var plan = await manager.PlanRenameAsync(await LocationAsync(manager, Imported, "a.txt"), name, Token);

        Assert.Equal(problem, plan.Refusal?.Problem);
        Assert.Equal(problem, (await RunAsync(manager, plan)).Refusal?.Problem);
    }

    [Theory]
    [InlineData("a.txt", "A.TXT")]
    [InlineData("folder", "Folder")]
    public async Task ARenameCanChangeTheCaseOfItsOwnName(string name, string renamed)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, name == "folder" ? "folder/x" : name);
        var manager = workspace.Manager();

        await DoneAsync(manager, await manager.PlanRenameAsync(await LocationAsync(manager, Imported, name), renamed, Token));

        Assert.Equal([renamed], Directory.EnumerateFileSystemEntries(workspace.Imported).Select(Path.GetFileName));
    }

    // Each row of the table with each work that moves or removes it.
    [Theory]
    [InlineData(Steam, "orchard.exe", FileProblem.SteamProgram)]
    [InlineData(Steam, "engine.dll", FileProblem.SteamProgram)]
    [InlineData(Steam, "filter.sys", FileProblem.SteamProgram)]
    [InlineData(Steam, "bin", FileProblem.HoldsSteamProgram)]
    [InlineData(Steam, "bin/x64", FileProblem.HoldsSteamProgram)]
    [InlineData(Steam, "", FileProblem.PlaceItself)]
    [InlineData(Drive, "", FileProblem.PlaceItself)]
    [InlineData(Drive, "windows", FileProblem.SystemFolder)]
    [InlineData(Drive, "users", FileProblem.SystemFolder)]
    [InlineData(Drive, "users/paneport", FileProblem.SystemFolder)]
    [InlineData(Drive, "users/paneport/AppData", FileProblem.SystemFolder)]
    [InlineData(Drive, "users/paneport/AppData/Local", FileProblem.SystemFolder)]
    [InlineData(Drive, "Program Files", FileProblem.SystemFolder)]
    [InlineData(Drive, "Program Files (x86)", FileProblem.SystemFolder)]
    [InlineData(Drive, "ProgramData", FileProblem.SystemFolder)]
    [InlineData(Drive, "ProgramData/Steam", FileProblem.NotThere)]
    [InlineData(Drive, "Program Files (x86)/Steam/config/kept-state.vdf", FileProblem.NotThere)]
    public async Task WhatStaysIsNotRenamedMovedOrDeleted(FilePlaceKind kind, string item, FileProblem problem)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddDrive();
        var manager = workspace.Manager();
        var before = Describe(workspace.Container);

        foreach (var work in new[] { FileWork.Rename, FileWork.Move, FileWork.Delete })
        {
            var plan = await PlanAsync(manager, work, kind, item);
            Assert.Equal(problem, plan.Refusal?.Problem);
            Assert.NotNull((await RunAsync(manager, plan, FileAnswer.Replace)).Refusal);
        }

        Assert.Equal(before, Describe(workspace.Container));
    }

    [Theory]
    [InlineData(Steam, "data/pack.dat", true, false)]
    [InlineData(Steam, "data", true, false)]
    [InlineData(Steam, "data/save.sav", false, false)]
    [InlineData(Steam, "mods", false, false)]
    [InlineData(Drive, "windows/system32", false, true)]
    [InlineData(Drive, "windows/system32/kernel.dll", false, true)]
    [InlineData(Drive, "users/paneport/Documents/slot.sav", false, false)]
    public async Task EverythingElseIsRenamedMovedAndDeletedAndAskingSaysWhoseItIs(
        FilePlaceKind kind, string item, bool steam, bool windows)
    {
        foreach (var work in new[] { FileWork.Rename, FileWork.Move, FileWork.Delete })
        {
            using var workspace = new FileWorkspace();
            workspace.AddSteamTitle();
            workspace.AddDrive();
            workspace.AddAddedTitle();
            var manager = workspace.Manager();

            var plan = await PlanAsync(manager, work, kind, item, FilePlaceKind.AddedTitle);
            Assert.Equal((steam, windows), (plan.BelongsToSteam, plan.BelongsToWindows));
            await DoneAsync(manager, plan);

            var root = kind == Steam ? workspace.Game : workspace.Drive;
            Assert.False(File.Exists(At(root, item)) || Directory.Exists(At(root, item)));
        }
    }

    [Theory]
    [InlineData("orchard.exe")]
    [InlineData("data/pack.dat")]
    [InlineData("data")]
    [InlineData("bin")]
    [InlineData("")]
    public async Task WhatSteamInstalledDoesNotGoWhereOtherAppsSee(string item)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        var manager = workspace.Manager();

        foreach (var (work, to) in new[]
        {
            (FileWork.Copy, Imported), (FileWork.Copy, FilePlaceKind.Exported), (FileWork.Move, Imported),
        })
        {
            var plan = await PlanAsync(manager, work, Steam, item, to);
            var expected = work == FileWork.Move && item is "orchard.exe" ? FileProblem.SteamProgram
                : work == FileWork.Move && item is "bin" ? FileProblem.HoldsSteamProgram
                : work == FileWork.Move && item.Length == 0 ? FileProblem.PlaceItself
                : FileProblem.SteamStays;
            Assert.Equal(expected, plan.Refusal?.Problem);
            Assert.NotNull((await RunAsync(manager, plan)).Refusal);
        }

        Assert.Empty(Describe(workspace.Imported));
        Assert.Empty(Describe(workspace.Exported));
    }

    [Theory]
    [InlineData("orchard.exe")]
    [InlineData("data")]
    [InlineData("bin")]
    public async Task WhatSteamInstalledCanBeCopiedWithinTheApp(string item)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddDrive();
        var manager = workspace.Manager();
        var before = Describe(workspace.Game);

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Steam, item, Drive));

        var copy = At(workspace.Drive, item);
        Assert.True(File.Exists(copy) || Directory.Exists(copy));
        Assert.Equal(before, Describe(workspace.Game));
    }

    [Fact]
    public async Task TheUsersSaveOfASteamTitleCanGoToImported()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        var manager = workspace.Manager();

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Steam, "data/save.sav"));

        Assert.True(File.Exists(At(workspace.Imported, "save.sav")));
    }

    [Fact]
    public async Task ACopyOfADriveTakesEverythingButValves()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        var manager = workspace.Manager();

        var plan = await PlanAsync(manager, FileWork.Copy, Drive, string.Empty);
        var result = await DoneAsync(manager, plan);

        Assert.Equal((6, 6), (plan.Files, result.Files));
        Assert.Equal(
            Describe(workspace.Drive).Where(line => line.Contains('.', StringComparison.Ordinal) && !line.EndsWith('/')
                && !Secrets.Any(secret => line.StartsWith(secret + " ", StringComparison.Ordinal))),
            Describe(workspace.Imported).Where(line => !line.EndsWith('/')));
        Assert.DoesNotContain(Describe(workspace.Imported), line => line.Contains("Steam", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Program Files (x86)", FileWork.Copy)]
    [InlineData("ProgramData", FileWork.Move)]
    public async Task NothingComesToLieWhereValveKeepsItsFiles(string folder, FileWork work)
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        Write(workspace.Imported, "Steam/mine.txt");
        var manager = workspace.Manager();
        var before = Describe(workspace.Container);

        var plan = await PlanAsync(manager, work, Imported, "Steam", Drive, folder);
        var renamed = await manager.PlanRenameAsync(
            await LocationAsync(manager, Drive, folder == "ProgramData" ? "ProgramData/shared.txt" : "Program Files (x86)/Other"),
            "steam",
            Token);

        Assert.Equal(FileProblem.Reserved, plan.Refusal?.Problem);
        Assert.Equal(FileProblem.Reserved, renamed.Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Container));
    }

    [Fact]
    public async Task AJoinDoesNotBringAFileIntoValvesFolder()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        Write(workspace.Imported, "AppData/Local/Steam/mine.vdf");
        var manager = workspace.Manager();

        var before = Describe(workspace.Drive);

        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "AppData", Drive, "users/paneport");

        // Joining is refused. Keeping both makes a folder of another name, which is nothing of Valve's.
        Assert.Equal(FileProblem.Reserved, plan.ReplaceRefusal?.Problem);
        Assert.Equal(FileProblem.Reserved, (await RunAsync(manager, plan, FileAnswer.Replace)).Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Drive));
    }

    [Theory]
    [InlineData("engine.dll")]
    [InlineData("ENGINE.DLL")]
    public async Task AProgramFileOfSteamIsNotReplacedAndThePlanSaysHowMany(string name)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Imported, name, "mine");
        Write(workspace.Imported, "extra.txt");
        var manager = workspace.Manager();
        var before = Describe(workspace.Game);
        var target = await LocationAsync(manager, Steam);

        var plan = await manager.PlanCopyAsync(
            [await LocationAsync(manager, Imported, name), await LocationAsync(manager, Imported, "extra.txt")], target, Token);
        var result = await RunAsync(manager, plan, FileAnswer.Replace);

        Assert.Null(plan.Refusal);
        Assert.Equal(new FileRefusal(FileProblem.ReplacesSteamProgram, 1), plan.ReplaceRefusal);
        Assert.Equal(plan.ReplaceRefusal, result.Refusal);
        Assert.Contains("1", result.Refusal!.Text, StringComparison.Ordinal);
        Assert.Equal(before, Describe(workspace.Game));
    }

    [Fact]
    public async Task AModCopiedOverAGameIsRefusedAsAWholeWhenItHoldsAProgramFileOfSteam()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Imported, "bin/x64/core.dll", "mine");
        Write(workspace.Imported, "bin/x64/new.dll", "mine");
        var manager = workspace.Manager();
        var before = Describe(workspace.Game);

        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "bin", Steam);
        var result = await RunAsync(manager, plan, FileAnswer.Replace);

        Assert.Equal(FileProblem.ReplacesSteamProgram, result.Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Game));

        // Keeping both puts the folder beside the game's, where it replaces nothing.
        await DoneAsync(manager, plan, FileAnswer.KeepBoth);
        Assert.True(File.Exists(At(workspace.Game, "bin 2/x64/core.dll")));
    }

    [Fact]
    public async Task ANewFileGoesIntoAFolderThatHoldsAProgramFileOfSteam()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Imported, "new.dll");
        var manager = workspace.Manager();

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Imported, "new.dll", Steam, "bin/x64"));

        Assert.True(File.Exists(At(workspace.Game, "bin/x64/new.dll")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NothingTakesTheNameOfAMissingProgramFileOfSteam(bool rename)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        File.Delete(At(workspace.Game, "engine.dll"));
        Write(workspace.Game, "spare.bin");
        Write(workspace.Imported, "engine.dll");
        var manager = workspace.Manager();

        var plan = rename
            ? await manager.PlanRenameAsync(await LocationAsync(manager, Steam, "spare.bin"), "Engine.dll", Token)
            : await PlanAsync(manager, FileWork.Copy, Imported, "engine.dll", Steam);

        Assert.Equal(FileProblem.SteamProgram, plan.Refusal?.Problem);
    }

    [Fact]
    public async Task ReplaceJoinsFoldersAndReplacesTheFilesOfTheSameName()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/data/a.txt", "new a");
        Write(workspace.Imported, "mod/data/b.txt", "new b");
        var target = workspace.AddAddedTitle();
        Write(target, "MOD/Data/A.txt", "old a");
        Write(target, "MOD/Data/kept.txt", "kept");
        var manager = workspace.Manager();

        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "mod", FilePlaceKind.AddedTitle);
        Assert.Equal(["mod"], plan.NamesThere);
        Assert.Equal(1, plan.FilesReplaced);
        await DoneAsync(manager, plan, FileAnswer.Replace);

        Assert.Equal("new a", File.ReadAllText(At(target, "MOD/Data/A.txt")));
        Assert.Equal("new b", File.ReadAllText(At(target, "MOD/Data/b.txt")));
        Assert.Equal("kept", File.ReadAllText(At(target, "MOD/Data/kept.txt")));
        Assert.Equal(3, Directory.GetFiles(At(target, "MOD/Data")).Length);
        Assert.Empty(workspace.StagingEntries());
    }

    // An update looks for the file by the name that its manifest gives, on a disk that tells the case of names.
    [Theory]
    [InlineData(FileWork.Copy, "PACK.DAT", "pack.dat")]
    [InlineData(FileWork.Move, "data/PACK.DAT", "data/pack.dat")]
    public async Task AFileThatIsReplacedKeepsItsNameAsItWas(FileWork work, string comes, string there)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, comes, "new");
        Write(workspace.Drive, there, "old");
        var manager = workspace.Manager();

        await DoneAsync(manager, await PlanAsync(manager, work, Imported, comes.Split('/')[0], Drive), FileAnswer.Replace);

        var file = Assert.Single(Directory.GetFiles(workspace.Drive, "*", SearchOption.AllDirectories));
        Assert.Equal((Path.GetFileName(there), "new"), (Path.GetFileName(file), File.ReadAllText(file)));
    }

    // Both would go to the one place that Windows sees, and the second one would take the first one's.
    [Theory]
    [InlineData("mod/Slot.sav", "mod/slot.sav", "mod/SLOT.sav")]
    [InlineData("mod/Saves/a", "mod/saves/b", "mod/saves/c")]
    [InlineData("mod/caf\u00e9.sav", "mod/cafe\u0301.sav", "mod/other.sav")]
    public async Task TwoNamesThatWindowsTakesForOneDoNotJoinAFolder(string one, string other, string there)
    {
        using var workspace = new FileWorkspace();
        if (!DiskOfTheTest.TellsTheCaseOfNames(workspace))
        {
            return;
        }

        Write(workspace.Drive, "from/" + one, "one");
        Write(workspace.Drive, "from/" + other, "other");
        Write(workspace.Drive, there, "there");
        var before = Describe(workspace.Drive);
        var manager = workspace.Manager();
        var plan = await manager.PlanMoveAsync(
            [await LocationAsync(manager, Drive, "from/mod")], await LocationAsync(manager, Drive), Token);

        Assert.Equal(FileProblem.SameNames, plan.ReplaceRefusal?.Problem);
        Assert.Equal(FileProblem.SameNames, (await RunAsync(manager, plan, FileAnswer.Replace)).Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Drive));
    }

    // Windows finds one of the two under the name, and nothing says which one is meant.
    [Theory]
    [InlineData("Slot.sav", "slot.sav", "SLOT.sav")]
    [InlineData("caf\u00e9.sav", "cafe\u0301.sav", "CAF\u00c9.sav")]
    [InlineData("mod/Slot.sav", "mod/slot.sav", "mod/SLOT.sav")]
    [InlineData("mod/caf\u00e9.sav", "mod/cafe\u0301.sav", "mod/CAF\u00c9.sav")]
    public async Task OfTwoNamesThatWindowsTakesForOneNoneIsReplaced(string one, string other, string comes)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Drive, one, "one");
        if (File.Exists(At(workspace.Drive, other)))
        {
            // This disk takes both names for one, as those of Windows do, so they cannot lie side by side here.
            Assert.False(OperatingSystem.IsLinux());
            return;
        }

        Write(workspace.Drive, other, "other");
        Write(workspace.Imported, comes, "new");
        var before = Describe(workspace.Drive);
        var manager = workspace.Manager();
        var plan = await PlanAsync(manager, FileWork.Copy, Imported, comes.Split('/')[0], Drive);

        Assert.Equal(FileProblem.SameNames, plan.ReplaceRefusal?.Problem);
        Assert.Equal(FileProblem.SameNames, (await RunAsync(manager, plan, FileAnswer.Replace)).Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Drive));
    }

    // Where the Files app can put anything, the names are looked at before Windows programs see them.
    [Fact]
    public async Task AMoveOutOfImportedNeedsNamesThatWindowsTellsApart()
    {
        using var workspace = new FileWorkspace();
        if (!DiskOfTheTest.TellsTheCaseOfNames(workspace))
        {
            return;
        }

        Write(workspace.Imported, "pack/Save.dat");
        Write(workspace.Imported, "pack/save.dat");
        Write(workspace.Drive, "pack/Save.dat");
        Write(workspace.Drive, "pack/save.dat");
        var manager = workspace.Manager();

        var fromImported = await PlanAsync(manager, FileWork.Move, Imported, "pack", Drive);
        var fromDrive = await PlanAsync(manager, FileWork.Move, Drive, "pack", FilePlaceKind.Exported);

        Assert.Equal(FileProblem.SameNames, fromImported.Refusal?.Problem);
        Assert.Null(fromDrive.Refusal);
    }

    [Fact]
    public async Task AMoveTakesNoLinkToWhereOtherAppsSee()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Outside, "precious.txt");
        Write(workspace.Drive, "folder/a.txt");
        if (!LinkSupport.TryCreateFolderLink(At(workspace.Drive, "folder/way-out"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var manager = workspace.Manager();

        Assert.Equal(FileProblem.LinksStay, (await PlanAsync(manager, FileWork.Move, Drive, "folder", Imported)).Refusal?.Problem);
        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Drive, "folder", Imported));
        Assert.Equal(["a.txt"], Directory.EnumerateFileSystemEntries(At(workspace.Imported, "folder")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task ThePlanSaysWhetherFoldersAreJoined()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/a");
        Write(workspace.Imported, "b");
        Write(workspace.Drive, "mod/c");
        Write(workspace.Drive, "b");
        var manager = workspace.Manager();

        Assert.True((await PlanAsync(manager, FileWork.Copy, Imported, "mod", Drive)).JoinsFolders);
        Assert.False((await PlanAsync(manager, FileWork.Copy, Imported, "b", Drive)).JoinsFolders);
    }

    [Fact]
    public async Task KeepBothGivesWhatComesInANameOfItsOwn()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a.txt", "new");
        Write(workspace.Imported, "folder/x", "new");
        Write(workspace.Drive, "A.TXT", "old");
        Write(workspace.Drive, "a 2.txt", "old");
        Write(workspace.Drive, "folder/x", "old");
        var manager = workspace.Manager();
        var items = new[] { await LocationAsync(manager, Imported, "a.txt"), await LocationAsync(manager, Imported, "folder") };

        var plan = await manager.PlanCopyAsync(items, await LocationAsync(manager, Drive), Token);
        await DoneAsync(manager, plan, FileAnswer.KeepBoth);

        Assert.Equal("new", File.ReadAllText(At(workspace.Drive, "a 3.txt")));
        Assert.Equal("new", File.ReadAllText(At(workspace.Drive, "folder 2/x")));
        Assert.Equal("old", File.ReadAllText(At(workspace.Drive, "A.TXT")));
        Assert.Equal("old", File.ReadAllText(At(workspace.Drive, "folder/x")));
    }

    [Fact]
    public async Task NamesThatAreThereNeedAnAnswer()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a.txt", "new");
        Write(workspace.Drive, "a.txt", "old");
        var manager = workspace.Manager();

        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "a.txt", Drive);
        var result = await RunAsync(manager, plan);

        Assert.Equal(FileProblem.NeedsAnswer, result.Refusal?.Problem);
        Assert.Equal("old", File.ReadAllText(At(workspace.Drive, "a.txt")));
    }

    [Theory]
    [InlineData("thing/x", "thing")]
    [InlineData("thing", "thing/x")]
    public async Task AFileAndAFolderDoNotReplaceEachOther(string source, string there)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, source);
        Write(workspace.Drive, there);
        var manager = workspace.Manager();

        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "thing", Drive);

        Assert.Equal(FileProblem.FileAndFolder, plan.ReplaceRefusal?.Problem);
        Assert.Null(plan.Refusal);
        Assert.Equal(FileProblem.FileAndFolder, (await RunAsync(manager, plan, FileAnswer.Replace)).Refusal?.Problem);
    }

    [Fact]
    public async Task ACopyIntoItsOwnFolderTakesTheNextName()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a.tar.gz", "content");
        Write(workspace.Imported, ".profile");
        var manager = workspace.Manager();
        var items = new[] { await LocationAsync(manager, Imported, "a.tar.gz"), await LocationAsync(manager, Imported, ".profile") };

        var plan = await manager.PlanCopyAsync(items, await LocationAsync(manager, Imported), Token);
        Assert.Empty(plan.NamesThere);
        await DoneAsync(manager, plan, FileAnswer.Replace);

        Assert.Equal("content", File.ReadAllText(At(workspace.Imported, "a.tar 2.gz")));
        Assert.True(File.Exists(At(workspace.Imported, ".profile 2")));
    }

    [Theory]
    [InlineData(FileWork.Copy, "a", FileProblem.IntoItself)]
    [InlineData(FileWork.Copy, "a/b", FileProblem.IntoItself)]
    [InlineData(FileWork.Move, "a", FileProblem.IntoItself)]
    [InlineData(FileWork.Move, "a/b", FileProblem.IntoItself)]
    [InlineData(FileWork.Move, "", FileProblem.AlreadyHere)]
    public async Task AFolderDoesNotGoIntoItself(FileWork work, string target, FileProblem problem)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a/b/c");
        var manager = workspace.Manager();

        var plan = await PlanAsync(manager, work, Imported, "a", Imported, target);

        Assert.Equal(problem, plan.Refusal?.Problem);
    }

    [Fact]
    public async Task AMoveDoesNotJoinAFolderIntoTheOneThatHoldsIt()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a/x/a/x/deep");
        var manager = workspace.Manager();
        var before = Describe(workspace.Imported);

        var plan = await PlanAsync(manager, FileWork.Move, Imported, "a/x/a", Imported);

        Assert.Equal(FileProblem.IntoItself, plan.ReplaceRefusal?.Problem);
        Assert.NotNull((await RunAsync(manager, plan, FileAnswer.Replace)).Refusal);
        Assert.Equal(before, Describe(workspace.Imported));
    }

    [Fact]
    public async Task AMoveThatJoinsFoldersLeavesNoEmptyFolderBehind()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/data/a.txt", "new");
        Write(workspace.Drive, "mod/data/a.txt", "old");
        var manager = workspace.Manager();

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Move, Imported, "mod", Drive), FileAnswer.Replace);

        Assert.Empty(Describe(workspace.Imported));
        Assert.Equal("new", File.ReadAllText(At(workspace.Drive, "mod/data/a.txt")));
    }

    [Fact]
    public async Task ALinkIsNotCopiedAndDeletingItsFolderDoesNotReachWhatItPointsTo()
    {
        using var workspace = new FileWorkspace();
        Directory.CreateDirectory(workspace.Drive);
        Write(workspace.Outside, "precious.txt");
        Write(workspace.Imported, "folder/a.txt");
        if (!LinkSupport.TryCreateFolderLink(At(workspace.Imported, "folder/way-out"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var manager = workspace.Manager();

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Imported, "folder", Drive));
        Assert.Equal(["a.txt"], Directory.EnumerateFileSystemEntries(At(workspace.Drive, "folder")).Select(Path.GetFileName));

        var plan = await PlanAsync(manager, FileWork.Delete, Imported, "folder");
        Assert.Equal(1, plan.Files);
        await DoneAsync(manager, plan);

        Assert.False(Directory.Exists(At(workspace.Imported, "folder")));
        Assert.True(File.Exists(At(workspace.Outside, "precious.txt")));
    }

    [Fact]
    public async Task TheDeletePlanGivesTheFilesAndTheBytes()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "f/a", "12345");
        Write(workspace.Imported, "f/g/b", "123");
        var manager = workspace.Manager();

        var plan = await PlanAsync(manager, FileWork.Delete, Imported, "f");

        Assert.Equal((2, 8L), (plan.Files, plan.Bytes));
        Assert.Equal(["f/", "f/a", "f/g/", "f/g/b"], Describe(workspace.Imported).Select(line => line.Split(' ')[0]));
    }

    [Fact]
    public async Task AFileThatAppearsAfterThePlanIsNotDeletedUnasked()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "f/a");
        var manager = workspace.Manager();
        var plan = await PlanAsync(manager, FileWork.Delete, Imported, "f");
        Write(workspace.Imported, "f/late-save");

        var result = await RunAsync(manager, plan);

        Assert.Equal(FileProblem.Changed, result.Refusal?.Problem);
        Assert.True(File.Exists(At(workspace.Imported, "f/late-save")));
    }

    [Fact]
    public async Task AFileThatAppearsAfterThePlanIsNotReplacedUnasked()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "f/a", "new");
        Write(workspace.Imported, "f/b", "new");
        Write(workspace.Drive, "f/a", "old");
        var manager = workspace.Manager();
        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "f", Drive);
        Write(workspace.Drive, "f/b", "late");

        var result = await RunAsync(manager, plan, FileAnswer.Replace);

        Assert.Equal(FileProblem.Changed, result.Refusal?.Problem);
        Assert.Equal("late", File.ReadAllText(At(workspace.Drive, "f/b")));
        Assert.Equal("old", File.ReadAllText(At(workspace.Drive, "f/a")));
    }

    // A copy and a move over two files and with one new one, failing at each of their renames, those of the
    // journal among them.
    public static TheoryData<FileWork, int> Failures()
    {
        var data = new TheoryData<FileWork, int>();
        foreach (var rename in Enumerable.Range(1, 7))
        {
            data.Add(FileWork.Copy, rename);
            data.Add(FileWork.Move, rename);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task ARenameThatFailsLeavesTheTargetAndTheSourceAsTheyWere(FileWork work, int failing)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/a", "new a");
        Write(workspace.Imported, "mod/b", "new b");
        Write(workspace.Imported, "mod/c", "new c");
        Write(workspace.Drive, "mod/a", "old a");
        Write(workspace.Drive, "mod/c", "old c");
        var ops = new FailingOps([failing]);
        var manager = workspace.Manager(ops);
        var before = (Describe(workspace.Imported), Describe(workspace.Drive));
        var plan = await PlanAsync(manager, work, Imported, "mod", Drive);

        var result = await RunAsync(manager, plan, FileAnswer.Replace);

        Assert.Equal(FileProblem.Failed, result.Refusal?.Problem);
        Assert.Equal(before.Item1, Describe(workspace.Imported));
        Assert.Equal(before.Item2, Describe(workspace.Drive));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task TheRenamesOfThatRunAreFiveAndTwoOfItsJournal()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/a");
        Write(workspace.Imported, "mod/b");
        Write(workspace.Imported, "mod/c");
        Write(workspace.Drive, "mod/a");
        Write(workspace.Drive, "mod/c");
        var ops = new FailingOps();
        var manager = workspace.Manager(ops);

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Move, Imported, "mod", Drive), FileAnswer.Replace);

        Assert.Equal(7, ops.Moves);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task ADeleteThatFailsHalfWayDeletesNothing(int failing)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a/1");
        Write(workspace.Imported, "b/2");
        Write(workspace.Imported, "c");
        var manager = workspace.Manager(new FailingOps([failing]));
        var before = Describe(workspace.Imported);
        var plan = await manager.PlanDeleteAsync(
            [
                await LocationAsync(manager, Imported, "a"), await LocationAsync(manager, Imported, "b"),
                await LocationAsync(manager, Imported, "c"),
            ],
            Token);

        var result = await RunAsync(manager, plan);

        Assert.Equal(FileProblem.Failed, result.Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Imported));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task ACancelInTheMiddleOfACopyLeavesNothing()
    {
        using var workspace = new FileWorkspace();
        Directory.CreateDirectory(workspace.Drive);
        Write(workspace.Imported, "f/a");
        Write(workspace.Imported, "f/b");
        Write(workspace.Imported, "f/c");
        using var cancel = new CancellationTokenSource();
        var manager = workspace.Manager(new FailingOps(beforeCopy: number =>
        {
            if (number == 2)
            {
                cancel.Cancel();
            }
        }));
        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "f", Drive);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => manager.RunAsync(plan, FileAnswer.None, null, cancel.Token));

        Assert.False(Directory.Exists(At(workspace.Drive, "f")));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task ACancelAfterTheRenamesBeganIsNotTaken()
    {
        using var workspace = new FileWorkspace();
        Directory.CreateDirectory(workspace.Drive);
        Write(workspace.Imported, "a");
        Write(workspace.Imported, "b");
        using var cancel = new CancellationTokenSource();
        var manager = workspace.Manager(new FailingOps(beforeMove: _ => cancel.Cancel()));
        var plan = await manager.PlanMoveAsync(
            [await LocationAsync(manager, Imported, "a"), await LocationAsync(manager, Imported, "b")],
            await LocationAsync(manager, Drive),
            Token);
        var seen = new List<FileProgress>();

        var result = await manager.RunAsync(plan, FileAnswer.None, new ImmediateProgress<FileProgress>(seen.Add), cancel.Token);

        Assert.Null(result.Refusal);
        Assert.Empty(Describe(workspace.Imported));
        Assert.Equal(new FileProgress(2, 2) { CanCancel = false }, seen[^1]);
        Assert.DoesNotContain(seen, progress => progress.CanCancel);
    }

    [Theory]
    [InlineData(FileWork.NewFolder)]
    [InlineData(FileWork.Rename)]
    [InlineData(FileWork.Copy)]
    [InlineData(FileWork.Move)]
    [InlineData(FileWork.Delete)]
    public async Task WhileAGameRunsOrATitleIsUpdatedNoWorkRuns(FileWork work)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Imported, "a");
        var manager = workspace.Manager();
        var item = work == FileWork.NewFolder ? "mods" : "data/save.sav";
        var earlier = await PlanAsync(manager, work, Steam, item, Steam, "bin");
        var before = Describe(workspace.Game);

        workspace.GameRuns = true;
        var running = await PlanAsync(manager, work, Steam, item, Steam, "bin");
        Assert.Equal(FileProblem.GameRuns, running.Refusal?.Problem);
        Assert.Equal(FileProblem.GameRuns, (await RunAsync(manager, earlier)).Refusal?.Problem);

        workspace.GameRuns = false;
        workspace.Steam.Publish(FilePlacesTests.Downloading(InstallStatus.Queued));
        var updating = await PlanAsync(manager, work, Steam, item, Steam, "bin");
        Assert.Equal(FileProblem.TitleBusy, updating.Refusal?.Problem);
        Assert.Equal(FileProblem.TitleBusy, (await RunAsync(manager, earlier)).Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Game));
    }

    [Fact]
    public async Task CopyingOutOfATitleThatIsUpdatedStillWorks()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddDrive();
        workspace.Steam.Publish(FilePlacesTests.Downloading(InstallStatus.Downloading));
        var manager = workspace.Manager();

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Steam, "data", Drive));

        Assert.True(File.Exists(At(workspace.Drive, "data/pack.dat")));
    }

    [Fact]
    public async Task AGameThatStartsWhileFilesAreCopiedStopsTheCopy()
    {
        using var workspace = new FileWorkspace();
        Directory.CreateDirectory(workspace.Drive);
        Write(workspace.Imported, "f/a");
        Write(workspace.Imported, "f/b");
        var ops = new FailingOps(beforeCopy: _ => workspace.GameRuns = true);
        var manager = workspace.Manager(ops);
        var plan = await PlanAsync(manager, FileWork.Copy, Imported, "f", Drive);
        Assert.Null(plan.Refusal);

        var result = await RunAsync(manager, plan);

        Assert.Equal(FileProblem.GameRuns, result.Refusal?.Problem);
        Assert.Equal(1, ops.Copies);
        Assert.False(Directory.Exists(At(workspace.Drive, "f")));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(null, true)]
    public async Task ACopyNeedsItsBytesAndTheMargin(int? spare, bool fits)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a", "12345");
        Directory.CreateDirectory(workspace.Drive);
        workspace.FreeBytes = spare is { } missing ? FileManager.SpaceMargin + 5 + missing : null;
        var manager = workspace.Manager();

        var result = await RunAsync(manager, await PlanAsync(manager, FileWork.Copy, Imported, "a", Drive));

        Assert.Equal(fits ? null : FileProblem.NoSpace, result.Refusal?.Problem);
        Assert.Equal(fits, File.Exists(At(workspace.Drive, "a")));
    }

    [Fact]
    public async Task AChangedTitleIsClassifiedAgainAndItsFolderMarkedAgain()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddDrive();
        var manager = workspace.Manager();

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Steam, "data/save.sav", Drive));
        Assert.Empty(workspace.Classified);
        Assert.Equal(
            new[] { StorageLayout.Files, StorageLayout.Prefixes }.Select(folder => workspace.PathOf(folder).Replace('\\', '/')),
            workspace.Marks.Marks.Keys);

        await DoneAsync(manager, await PlanAsync(manager, FileWork.Delete, Steam, "data/save.sav"));

        Assert.Equal([App], workspace.Classified);
        Assert.Equal(1, workspace.Marks.Marks[workspace.PathOf(StorageLayout.Library).Replace('\\', '/')]);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public async Task AFailedWorkClassifiesOnlyWhenSomethingMoved(int failing, bool moved)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        var manager = workspace.Manager(new FailingOps([failing]));
        var plan = await manager.PlanDeleteAsync(
            [await LocationAsync(manager, Steam, "data"), await LocationAsync(manager, Steam, "mods")], Token);

        Assert.NotNull((await RunAsync(manager, plan)).Refusal);

        Assert.Equal(moved ? [App] : [], workspace.Classified);
    }

    [Fact]
    public async Task TheLogHoldsNoName()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddDrive();
        workspace.AddAddedTitle();
        Write(workspace.Imported, "private-diary.txt");
        var manager = workspace.Manager();
        await DoneAsync(manager, await PlanAsync(manager, FileWork.Copy, Imported, "private-diary.txt", Drive));
        await RunAsync(manager, await PlanAsync(manager, FileWork.Delete, Steam, "orchard.exe"));
        await DoneAsync(manager, await PlanAsync(manager, FileWork.Delete, Steam, "data/notes.txt"));
        var failing = workspace.Manager(new FailingOps([1]));
        await RunAsync(failing, await PlanAsync(failing, FileWork.Delete, Drive, "Program Files/Tool"));

        Assert.NotEmpty(workspace.Log.Lines);
        foreach (var name in new[] { "diary", "orchard", "notes", "Tool", "lantern", "paneport-files", App.ToString(System.Globalization.CultureInfo.InvariantCulture) })
        {
            Assert.DoesNotContain(workspace.Log.Lines, line => line.Message.Contains(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task EntriesOfTwoFoldersAreNotOneWork()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a/x");
        var manager = workspace.Manager();

        await Assert.ThrowsAsync<ArgumentException>(async () => await manager.PlanDeleteAsync(
            [await LocationAsync(manager, Imported, "a"), await LocationAsync(manager, Imported, "a/x")], Token));
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// What a run does about something that its plan could not see: a file that comes after the last look at the files,
// and a plan that is wrong (docs/design/file-manager.md section 4).
public sealed class FileRunTests
{
    private const FilePlaceKind Drive = FilePlaceKind.DriveC;
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ARenameNeverOverwrites(bool folder, bool ontoFolder)
    {
        using var workspace = new FileWorkspace();
        var from = made("from", folder);
        var to = made("to", ontoFolder);
        var before = Describe(workspace.Outside);

        Assert.ThrowsAny<IOException>(() => new PhysicalFileOps().Move(from, to));

        Assert.Equal(before, Describe(workspace.Outside));

        // An empty folder, because a system may take that for free.
        string made(string name, bool isFolder) => isFolder
            ? Directory.CreateDirectory(At(workspace.Outside, name)).FullName
            : Write(workspace.Outside, name);
    }

    [Theory]
    [InlineData(FileWork.Copy)]
    [InlineData(FileWork.Move)]
    public async Task AFileThatComesToAFreePlaceInTheLastMomentStays(FileWork work)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a", "new");
        Directory.CreateDirectory(workspace.Drive);
        using var manager = workspace.Manager(BeforeTheFirstEntry(() => Write(workspace.Drive, "a", "a game's")));

        Assert.Equal(FileProblem.Failed, (await PutAsync(manager, work, "a", FileAnswer.None)).Refusal?.Problem);

        Assert.Equal("a game's", File.ReadAllText(At(workspace.Drive, "a")));
        Assert.Equal("new", File.ReadAllText(At(workspace.Imported, "a")));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task WhatComesIntoAFolderThatAMoveEmptiesStays()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/a", "new");
        Write(workspace.Drive, "mod/a", "old");
        using var manager = workspace.Manager(BeforeTheFirstEntry(() => Write(workspace.Imported, "mod/late", "late")));

        Assert.Null((await PutAsync(manager, FileWork.Move, "mod", FileAnswer.Replace)).Refusal);

        Assert.Equal("new", File.ReadAllText(At(workspace.Drive, "mod/a")));
        Assert.Equal("late", File.ReadAllText(Assert.Single(Directory.GetFileSystemEntries(At(workspace.Imported, "mod")))));
        Assert.Empty(workspace.StagingEntries());
    }

    // The second rename would take what the first one brought, or find nothing at its origin.
    [Theory]
    [InlineData("a", "c", "b", "c")]
    [InlineData("a", "c", "b", "C")]
    [InlineData("a", "c", "a", "d")]
    public void AJournalThatNamesOnePathTwiceRenamesNothing(string from, string to, string secondFrom, string secondTo)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a");
        Write(workspace.Imported, "b");
        var before = Describe(workspace.Container);
        var run = new FileRun(workspace.Container, At(workspace.Runs, "00000001"), new PhysicalFileOps(), workspace.Log);
        var journal = new FileJournal
        {
            Format = FileJournal.CurrentFormat,
            Moves = [move(from, to), move(secondFrom, secondTo)],
        };

        var refused = Assert.Throws<FileRefusedException>(() => run.Commit(journal, _ => { }));

        Assert.Equal(FileProblem.SameNames, refused.Refusal.Problem);
        Assert.Equal(before, Describe(workspace.Container));

        JournalMove move(string one, string other) => run.MoveOf(At(workspace.Imported, one), At(workspace.Imported, other));
    }

    // The first rename of a run is that of its journal.
    private static FailingOps BeforeTheFirstEntry(Action change) => new(beforeMove: number =>
    {
        if (number == 2)
        {
            change();
        }
    });

    private static async Task<FileResult> PutAsync(FileManager manager, FileWork work, string item, FileAnswer answer)
    {
        FileLocation[] items = [await LocationAsync(manager, Imported, item)];
        var target = await LocationAsync(manager, Drive);
        var plan = work == FileWork.Move
            ? await manager.PlanMoveAsync(items, target, Token)
            : await manager.PlanCopyAsync(items, target, Token);
        Assert.Null(plan.Refusal);
        return await manager.RunAsync(plan, answer, null, Token);
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using Paneport.Core.Files;
using Paneport.Core.Tests.Library;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// What a run that did not finish leaves, when something stands in the way of taking it back, and who waits for
// whom (docs/design/file-manager.md sections 3 and 4). FileRunEndTests ends the app at each single change.
public sealed class FileRecoveryTests
{
    private const FilePlaceKind Drive = FilePlaceKind.DriveC;
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WhatCameToThePlaceMeanwhileStaysAndTheOldFileGoesBesideIt()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "slot.sav", "from outside");
        Write(workspace.Drive, "slot.sav", "the player's");
        await EndCopyAsync(workspace, "slot.sav", beforeMove: 3);
        Assert.False(File.Exists(At(workspace.Drive, "slot.sav")));
        Write(workspace.Drive, "slot.sav", "a new game's");

        await StartAsync(workspace);

        Assert.Equal("a new game's", File.ReadAllText(At(workspace.Drive, "slot.sav")));
        Assert.Equal("the player's", File.ReadAllText(At(workspace.Drive, "slot 2.sav")));
    }

    // The renames: the journal, "a" aside and in, "b" aside and in. The app ends before one of those of "b", and
    // the player deletes the source in the Files app before the next start.
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public async Task AFileThatAMoveDidNotReachStaysWhenItsSourceHasGone(int end)
    {
        using var workspace = new FileWorkspace();
        FillBoth(workspace, "mod/a", "mod/b", "mod/c");
        var before = Describe(workspace.Drive);
        using (var manager = workspace.Manager(new FailingOps(beforeMove: EndAt(end))))
        {
            Assert.NotNull((await MoveAsync(manager, "mod", FileAnswer.Replace)).Refusal);
        }

        Directory.Delete(At(workspace.Imported, "mod"), recursive: true);
        await StartAsync(workspace);

        Assert.Equal(before, Describe(workspace.Drive));
        Assert.Equal("new", File.ReadAllText(Assert.Single(Directory.GetFiles(workspace.Imported, "*", SearchOption.AllDirectories))));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task AFolderThatHasGoneIsMadeAgainForWhatGoesBack()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/one/a", "new");
        Write(workspace.Drive, "mod/one/a", "old");
        await EndCopyAsync(workspace, "mod", beforeMove: 3);
        Directory.Delete(At(workspace.Drive, "mod"), recursive: true);

        await StartAsync(workspace);

        Assert.Equal("old", File.ReadAllText(At(workspace.Drive, "mod/one/a")));
    }

    // The renames: the journal, "a" aside and in, "b" aside and in, "c" in, which fails. Then they are taken back
    // from the last one on, and one of them fails.
    [Theory]
    [InlineData(7, "b")]
    [InlineData(8, "b")]
    [InlineData(9, "a")]
    [InlineData(10, "a")]
    public async Task OneFileThatDoesNotGoBackHoldsNoOtherUpAndGoesBackAtTheNextStart(int failing, string held)
    {
        using var workspace = new FileWorkspace();
        foreach (var name in (string[])["a", "b", "c"])
        {
            Write(workspace.Imported, "mod/" + name, "new");
        }

        Write(workspace.Drive, "mod/a", "old");
        Write(workspace.Drive, "mod/b", "old");
        var before = Describe(workspace.Drive);
        using var manager = workspace.Manager(new FailingOps([6, failing]));

        Assert.NotNull((await CopyAsync(manager, "mod", FileAnswer.Replace)).Refusal);

        var other = held == "a" ? "b" : "a";
        Assert.Equal("old", File.ReadAllText(At(workspace.Drive, "mod/" + other)));
        Assert.NotEmpty(workspace.StagingEntries());

        // A work in between leaves that run alone.
        Assert.Null((await CopyAsync(manager, "mod/c", FileAnswer.None)).Refusal);
        File.Delete(At(workspace.Drive, "c"));
        await StartAsync(workspace);

        Assert.Equal(before, Describe(workspace.Drive));
        Assert.Empty(workspace.StagingEntries());
    }

    // The renames: the journal, and "a", "b" and "c" each aside and in. The last one fails, and then the old "c" does
    // not go back. The app goes on, and the player moves the folder once more. Where the journal of only that "c"
    // cannot be written either, the next start does it, over what the first try left.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatIsBackIsOutOfReachOfTheNextStart(bool journalFails)
    {
        using var workspace = new FileWorkspace();
        FillBoth(workspace, "mod/a", "mod/b", "mod/c");
        using var first = workspace.Manager(new FailingOps(journalFails ? [7, 8, 13] : [7, 8]));
        Assert.NotNull((await MoveAsync(first, "mod", FileAnswer.Replace)).Refusal);
        using var second = journalFails ? workspace.Manager(new FailingOps([1])) : first;
        Assert.Null((await MoveAsync(second, "mod", FileAnswer.Replace)).Refusal);

        await StartAsync(workspace);

        Assert.All(["mod/a", "mod/b", "mod/c"], name => Assert.Equal("new", File.ReadAllText(At(workspace.Drive, name))));
        Assert.Equal("the player's", File.ReadAllText(At(workspace.Drive, "mod/c 2")));
        Assert.Empty(Describe(workspace.Imported));
        Assert.Empty(workspace.StagingEntries());
    }

    // The renames of the first run: the journal, "a" aside and in, and the mark, which fails; then what came does not
    // go back. The second run puts another "a" over it, and the app ends before its mark.
    [Fact]
    public async Task OfTwoEndedRunsTheLaterOneIsTakenBackFirst()
    {
        using var workspace = new FileWorkspace();
        FillBoth(workspace, "a");
        Write(workspace.Imported, "box/a", "newer");
        var before = Describe(workspace.Drive);
        using (var manager = workspace.Manager(new FailingOps([4, 5], beforeMove: EndAt(9))))
        {
            Assert.NotNull((await CopyAsync(manager, "a", FileAnswer.Replace)).Refusal);
            Assert.NotNull((await CopyAsync(manager, "box/a", FileAnswer.Replace)).Refusal);
        }

        Assert.Equal("newer", File.ReadAllText(At(workspace.Drive, "a")));
        await StartAsync(workspace);

        Assert.Equal(before, Describe(workspace.Drive));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task WhatARunBroughtAndCouldNotTakeAwayGoesAtTheNextStart()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "mod/a");
        Write(workspace.Imported, "mod/b");
        Directory.CreateDirectory(At(workspace.Drive, "mod"));
        var before = Describe(workspace.Drive);

        // The journal, "a" in, "b" fails, "a" does not go back.
        Assert.NotNull((await CopyAsync(workspace.Manager(new FailingOps([3, 4])), "mod", FileAnswer.Replace)).Refusal);
        Assert.NotEqual(before, Describe(workspace.Drive));
        await StartAsync(workspace);

        Assert.Equal(before, Describe(workspace.Drive));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task AJournalThatCannotBeReadKeepsTheFilesOfItsRun()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a", "new");
        Write(workspace.Drive, "a", "old");
        await EndCopyAsync(workspace, "a", beforeMove: 3);
        File.WriteAllText(Assert.Single(Directory.GetFiles(workspace.Runs, "journal", SearchOption.AllDirectories)), "{");

        await StartAsync(workspace);
        await StartAsync(workspace);

        Assert.Contains(
            Directory.GetFiles(workspace.Runs, "*", SearchOption.AllDirectories), file => File.ReadAllText(file) == "old");
    }

    [Fact]
    public async Task ATitleIsClassifiedAgainWhenARunInItWasTakenBack()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        using var manager = workspace.Manager(new FailingOps(beforeMove: EndAt(3)));
        var plan = await manager.PlanDeleteAsync([await LocationAsync(manager, FilePlaceKind.SteamTitle, "data/save.sav")], Token);
        Assert.NotNull((await manager.RunAsync(plan, FileAnswer.None, null, Token)).Refusal);
        workspace.Classified.Clear();

        await StartAsync(workspace);

        Assert.Equal([App], workspace.Classified);
        Assert.True(File.Exists(At(workspace.Game, "data/save.sav")));
    }

    [Fact]
    public async Task AListAPlanARunAndALaunchWaitUntilTheFilesAreBack()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a", "new");
        Write(workspace.Drive, "a", "old");
        using var early = workspace.Manager();
        var known = await early.PlanCopyAsync(
            [await LocationAsync(early, Imported, "a")], await LocationAsync(early, Drive), Token);
        var place = await LocationAsync(early, Drive);
        await EndCopyAsync(workspace, "a", beforeMove: 3);

        using var goOn = new ManualResetEventSlim();
        using var manager = workspace.Manager(new FailingOps(beforeMove: _ => goOn.Wait(TimeSpan.FromSeconds(20))));
        var recovery = manager.RecoverAsync();
        Task[] waiting =
        [
            manager.PlacesAsync(Token),
            manager.ListAsync(place, Token),
            manager.PlanDeleteAsync([place.Child("a")], Token),
            manager.RunAsync(known, FileAnswer.KeepBoth, null, Token),
            workspace.Gate.PassAsync(Token),
        ];
        await Task.Delay(100, Token);
        Assert.All([recovery, .. waiting], task => Assert.False(task.IsCompleted));

        goOn.Set();
        await Task.WhenAll(waiting);
        await manager.Cleared;

        Assert.Equal("old", File.ReadAllText(At(workspace.Drive, "a")));
        Assert.Equal("new", File.ReadAllText(At(workspace.Drive, "a 2")));
    }

    [Fact]
    public async Task ALaunchWaitsUntilTheRenamesAreDone()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a");
        Write(workspace.Imported, "b");
        Directory.CreateDirectory(workspace.Drive);
        using var begun = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        using var manager = workspace.Manager(new FailingOps(beforeMove: number =>
        {
            if (number == 3)
            {
                begun.Set();
                goOn.Wait(TimeSpan.FromSeconds(20));
            }
        }));
        var plan = await manager.PlanMoveAsync(
            [await LocationAsync(manager, Imported, "a"), await LocationAsync(manager, Imported, "b")],
            await LocationAsync(manager, Drive),
            Token);
        var run = manager.RunAsync(plan, FileAnswer.None, null, Token);
        Assert.True(begun.Wait(TimeSpan.FromSeconds(20), Token));

        var launch = workspace.Gate.PassAsync(Token);
        await Task.Delay(100, Token);
        Assert.False(launch.IsCompleted);
        goOn.Set();
        await launch;

        Assert.True(File.Exists(At(workspace.Drive, "a")) && File.Exists(At(workspace.Drive, "b")));
        Assert.Null((await run).Refusal);
    }

    [Theory]
    [InlineData(FileWork.Move)]
    [InlineData(FileWork.Copy)]
    [InlineData(FileWork.Import)]
    [InlineData(FileWork.Unzip)]
    public async Task ALaunchThatPassedFirstStopsTheRenames(FileWork work)
    {
        using var workspace = new FileWorkspace();
        Directory.CreateDirectory(workspace.Imported);
        using (var archive = ZipFile.Open(At(workspace.Imported, "a.zip"), ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("one").Open());
            writer.Write("one");
        }

        Directory.CreateDirectory(workspace.Drive);
        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var manager = workspace.Manager(new FailingOps(afterCopy: written.SetResult));
        var item = await LocationAsync(manager, Imported, "a.zip");
        var drive = await LocationAsync(manager, Drive);
        var plan = await (work switch
        {
            FileWork.Move => manager.PlanMoveAsync([item], drive, Token),
            FileWork.Copy => manager.PlanCopyAsync([item], drive, Token),
            FileWork.Import => manager.PlanImportAsync([Write(workspace.Outside, "a")], drive, Token),
            _ => manager.PlanUnzipAsync(item, null, Token),
        });
        var before = (Describe(workspace.Imported), Describe(workspace.Drive));

        // The run has everything but its turn at the gate when the launch says that it uses the files.
        Task<FileResult> run;
        using (await workspace.Gate.EnterAsync(Token))
        {
            run = manager.RunAsync(plan, FileAnswer.None, null, Token);
            if (work != FileWork.Move)
            {
                await written.Task.WaitAsync(TimeSpan.FromSeconds(20), Token);
            }

            workspace.GameRuns = true;
        }

        Assert.Equal(FileProblem.GameRuns, (await run).Refusal?.Problem);
        Assert.Equal(before.Item1, Describe(workspace.Imported));
        Assert.Equal(before.Item2, Describe(workspace.Drive));
        Assert.Empty(workspace.StagingEntries());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACopyEndsInTheMiddleOfAFileWhenAGameOrADownloadBegins(bool game)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Directory.CreateDirectory(workspace.Imported);
        File.WriteAllBytes(At(workspace.Imported, "large.bin"), new byte[5 * 1024 * 1024]);
        using var manager = workspace.Manager();
        var plan = await manager.PlanCopyAsync(
            [await LocationAsync(manager, Imported, "large.bin")], await LocationAsync(manager, FilePlaceKind.SteamTitle, "mods"), Token);
        var parts = 0;
        var progress = new Immediate(_ =>
        {
            if (++parts == 2)
            {
                workspace.GameRuns = game;
                if (!game)
                {
                    workspace.AddUpdate("orchard.exe");
                }
            }
        });

        var result = await manager.RunAsync(plan, FileAnswer.None, progress, Token);

        Assert.Equal(game ? FileProblem.GameRuns : FileProblem.TitleBusy, result.Refusal?.Problem);
        Assert.Equal(2, parts);
        Assert.Empty(workspace.StagingEntries());
    }

    // A copy of a title's saves, begun before the title is removed with its Windows files.
    [Fact]
    public async Task NoWindowsFilesAreDeletedUnderACopy()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Drive, "a");
        Directory.CreateDirectory(workspace.Exported);
        using var manager = workspace.Manager();
        var plan = await manager.PlanCopyAsync(
            [await LocationAsync(manager, FilePlaceKind.DriveC, "a")], await LocationAsync(manager, FilePlaceKind.Exported), Token);
        var refused = new List<bool>();
        var progress = new Immediate(_ => refused.Add(workspace.Gate.TryKeepOut() is null));
        var deletion = workspace.Gate.TryKeepOut();

        var run = manager.RunAsync(plan, FileAnswer.None, progress, Token);

        Assert.False(run.IsCompleted);
        Assert.Empty(refused);

        deletion!.Dispose();
        Assert.Null((await run).Refusal);
        Assert.NotEmpty(refused);
        Assert.DoesNotContain(false, refused);
        Assert.False(workspace.Gate.IsRead);
    }

    [Fact]
    public async Task TheDeviceStaysAtWorkFromTheBeginningOfARunToItsEnd()
    {
        using var hold = new ImportWorkspace.RecordingHold();
        using var workspace = new FileWorkspace { CopyHold = hold };
        Write(workspace.Imported, "a");
        Directory.CreateDirectory(workspace.Drive);
        var held = new List<int>();
        using var manager = workspace.Manager(new FailingOps(beforeMove: _ => held.Add(hold.Held)));

        Assert.Null((await CopyAsync(manager, "a", FileAnswer.None)).Refusal);

        Assert.Equal([1, 1, 1], held);
        Assert.Equal((1, 0), (hold.Taken, hold.Held));
    }

    // Files that are both in Imported and in drive C.
    private static void FillBoth(FileWorkspace workspace, params string[] names)
    {
        foreach (var name in names)
        {
            Write(workspace.Imported, name, "new");
            Write(workspace.Drive, name, "the player's");
        }
    }

    private static async Task<FileResult> CopyAsync(FileManager manager, string item, FileAnswer answer) =>
        await RunAsync(
            manager,
            await manager.PlanCopyAsync([await LocationAsync(manager, Imported, item)], await LocationAsync(manager, Drive), Token),
            answer);

    private static async Task<FileResult> MoveAsync(FileManager manager, string item, FileAnswer answer) =>
        await RunAsync(
            manager,
            await manager.PlanMoveAsync([await LocationAsync(manager, Imported, item)], await LocationAsync(manager, Drive), Token),
            answer);

    private static async Task<FileResult> RunAsync(FileManager manager, FilePlan plan, FileAnswer answer)
    {
        Assert.Null(plan.Refusal);
        return await manager.RunAsync(plan, answer, null, Token);
    }

    // Copies with Replace in an app that ends before the rename with this number.
    private static async Task EndCopyAsync(FileWorkspace workspace, string item, int beforeMove)
    {
        using var manager = workspace.Manager(new FailingOps(beforeMove: EndAt(beforeMove)));
        Assert.NotNull((await CopyAsync(manager, item, FileAnswer.Replace)).Refusal);
        Assert.NotEmpty(Directory.GetFiles(workspace.Runs, "journal", SearchOption.AllDirectories));
    }

    // From the rename with this number on every one fails, so that nothing is taken back either.
    private static Action<int> EndAt(int move) => number =>
    {
        if (number >= move)
        {
            throw new IOException("The app has ended.");
        }
    };

    // Starts the app, and waits also for what it deletes afterwards, before the folders of the test go.
    private static async Task StartAsync(FileWorkspace workspace)
    {
        using var manager = workspace.Manager();
        await manager.RecoverAsync();
        await manager.Cleared;
    }

    private sealed class Immediate(Action<FileProgress> report) : IProgress<FileProgress>
    {
        public void Report(FileProgress value) => report(value);
    }
}

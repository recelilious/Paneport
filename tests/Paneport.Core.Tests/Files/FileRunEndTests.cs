// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using Paneport.Core.Files;
using Paneport.Core.Storage;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// The app ends in the middle of a work, at every one of its changes on the disk, and starts again: the files are
// exactly as before the work, or exactly as after it once the run was marked as done (docs/design/file-manager.md
// section 4). The same holds when the app ends again while it puts that right.
public sealed class FileRunEndTests
{
    private const FilePlaceKind Drive = FilePlaceKind.DriveC;
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    // The works by name: what they find, and what is asked for.
    private static readonly Dictionary<string, Work> s_works = new(StringComparer.Ordinal)
    {
        ["a copy that joins and replaces"] = new(
            workspace => Mod(workspace, workspace.Imported),
            manager => PutAsync(manager, FileWork.Copy, FileAnswer.Replace, Imported, Drive, "mod")),
        ["a copy that joins a folder that gives up nothing"] = new(
            workspace =>
            {
                Write(workspace.Imported, "mod/new");
                Write(workspace.Drive, "mod/other");
            },
            manager => PutAsync(manager, FileWork.Copy, FileAnswer.Replace, Imported, Drive, "mod")),
        ["a copy that keeps both"] = new(
            workspace => Mod(workspace, workspace.Imported),
            manager => PutAsync(manager, FileWork.Copy, FileAnswer.KeepBoth, Imported, Drive, "mod")),
        ["a copy to a free name"] = new(
            workspace =>
            {
                Write(workspace.Imported, "mod/a");
                Write(workspace.Imported, "mod/sub/b");
                Directory.CreateDirectory(workspace.Drive);
            },
            manager => PutAsync(manager, FileWork.Copy, FileAnswer.None, Imported, Drive, "mod")),
        ["a copy of two files over one"] = new(
            workspace =>
            {
                Write(workspace.Imported, "a", "new");
                Write(workspace.Imported, "b", "new");
                Write(workspace.Drive, "a", "old");
            },
            manager => PutAsync(manager, FileWork.Copy, FileAnswer.Replace, Imported, Drive, "a", "b")),
        ["a move that joins and replaces"] = new(
            workspace => Mod(workspace, workspace.Imported),
            manager => PutAsync(manager, FileWork.Move, FileAnswer.Replace, Imported, Drive, "mod")),
        ["a move that keeps both"] = new(
            workspace => Mod(workspace, workspace.Imported),
            manager => PutAsync(manager, FileWork.Move, FileAnswer.KeepBoth, Imported, Drive, "mod")),
        ["a move of a folder and a file"] = new(
            workspace =>
            {
                Write(workspace.Drive, "mod/a");
                Pair(workspace.Drive, "mod/Slot", "mod/slot");
                Write(workspace.Drive, "名字 'ä' {1}.sav");
            },
            manager => PutAsync(manager, FileWork.Move, FileAnswer.None, Drive, Imported, "mod", "名字 'ä' {1}.sav")),
        ["a new name"] = new(
            workspace => Write(workspace.Drive, "mod/a"),
            async manager => (await manager.PlanRenameAsync(await LocationAsync(manager, Drive, "mod"), "other", Token), FileAnswer.None)),
        ["the case of a name"] = new(
            workspace => Write(workspace.Drive, "Slot.sav"),
            async manager => (await manager.PlanRenameAsync(await LocationAsync(manager, Drive, "Slot.sav"), "slot.SAV", Token), FileAnswer.None)),
        ["a deletion"] = new(
            workspace =>
            {
                Write(workspace.Drive, "mod/a");
                Write(workspace.Drive, "mod/sub/b");
                Pair(workspace.Drive, "Slot", "slot");
                Pair(workspace.Drive, "caf\u00e9", "cafe\u0301");
                Directory.CreateDirectory(At(workspace.Drive, "empty"));
            },
            async manager =>
            {
                var place = await LocationAsync(manager, Drive);
                var listing = await manager.ListAsync(place, Token);
                return (await manager.PlanDeleteAsync([.. listing.Items.Select(item => item.Location)], Token), FileAnswer.None);
            }),
        ["an import"] = new(
            workspace =>
            {
                Mod(workspace, workspace.Outside);
                Write(workspace.Outside, "one.sav");
            },
            async manager => (
                await manager.PlanImportAsync(
                    [.. Directory.GetFileSystemEntries(OutsideOf(await LocationAsync(manager, Drive)))],
                    await LocationAsync(manager, Drive),
                    Token),
                FileAnswer.Replace)),
        ["an archive"] = new(
            workspace =>
            {
                Directory.CreateDirectory(workspace.Imported);
                using var archive = ZipFile.Open(At(workspace.Imported, "pack.zip"), ZipArchiveMode.Create);
                foreach (var name in (string[])["pack/a", "pack/sub/b"])
                {
                    // The archive is one of the files that are compared, so it is the same in every round.
                    var entry = archive.CreateEntry(name);
                    entry.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write(name);
                }
            },
            async manager => (
                await manager.PlanUnzipAsync(await LocationAsync(manager, Imported, "pack.zip"), null, Token), FileAnswer.None)),
        ["a new folder"] = new(
            workspace => Directory.CreateDirectory(workspace.Drive),
            async manager => (await manager.PlanNewFolderAsync(await LocationAsync(manager, Drive), "mod", Token), FileAnswer.None))
        {
            // It is one change, which needs no mark.
            IsDone = workspace => Directory.Exists(At(workspace.Drive, "mod")),
        },
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Works() => [.. s_works.Keys];

    [Theory]
    [MemberData(nameof(Works))]
    public async Task AWorkThatTheSystemEndsIsWholeOrNotAtAll(string name)
    {
        var work = s_works[name];
        var (before, after, changes) = await WholeAsync(work);
        Assert.NotEqual(before, after);
        var wrong = new ConcurrentBag<string>();

        // Half of the machine, because other tests run beside this one and some of them watch the clock.
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2),
            CancellationToken = Token,
        };
        await Parallel.ForEachAsync(Enumerable.Range(1, changes), options, async (end, cancellationToken) =>
        {
            // The app ends again at each change that the recovery makes. The last round is one that it survives.
            var endedAgain = true;
            for (var again = 1; endedAgain; again++)
            {
                using var workspace = new FileWorkspace();
                work.Fill(workspace);
                cancellationToken.ThrowIfCancellationRequested();
                var ended = await EndAsync(workspace, work, end);
                var expected = ended.Marked || work.IsDone?.Invoke(workspace) == true ? after : before;
                endedAgain = await RecoverAsync(workspace, again);
                _ = await RecoverAsync(workspace, int.MaxValue);
                if (!TreeOf(workspace).SequenceEqual(expected) || workspace.StagingEntries().Count > 0)
                {
                    wrong.Add(string.Create(CultureInfo.InvariantCulture, $"ended at change {end}, then at change {again}"));
                }
            }
        });

        Assert.Empty(wrong);
    }

    // A move into an added title gives the files the time of the move. An end of the app before the last one has
    // it takes the whole move back, so that no file stays in the title with a time by which it would count as
    // what the title came with.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AMoveThatTheSystemEndsWhileItDatesTheFilesIsTakenBack(int dating)
    {
        using var workspace = new FileWorkspace();
        var title = workspace.AddAddedTitle();
        Write(workspace.Imported, "pack/one.sav");
        Write(workspace.Imported, "pack/two.sav");
        var before = Describe(workspace.Imported);
        var ops = new EndingOps { EndAtDating = dating };
        using (var manager = workspace.Manager(ops))
        {
            var (plan, answer) = await PutAsync(
                manager, FileWork.Move, FileAnswer.None, Imported, FilePlaceKind.AddedTitle, "pack");
            _ = await manager.RunAsync(plan, answer, null, Token);
        }

        Assert.True(ops.HasEnded);
        Assert.False(await RecoverAsync(workspace, int.MaxValue));

        Assert.Equal(before, Describe(workspace.Imported));
        Assert.False(Directory.Exists(At(title, "pack")));
        Assert.Empty(workspace.StagingEntries());
    }

    // What the work changes when nothing ends it, and in how many changes.
    private static async Task<(IReadOnlyList<string> Before, IReadOnlyList<string> After, int Changes)> WholeAsync(Work work)
    {
        using var workspace = new FileWorkspace();
        work.Fill(workspace);
        var before = TreeOf(workspace);
        var ended = await EndAsync(workspace, work, int.MaxValue);
        Assert.Empty(workspace.StagingEntries());
        return (before, TreeOf(workspace), ended.Changes);
    }

    private static async Task<EndingOps> EndAsync(FileWorkspace workspace, Work work, int end)
    {
        var ops = new EndingOps();
        using var manager = workspace.Manager(ops);
        await manager.RecoverAsync();
        await manager.Cleared;
        var (plan, answer) = await work.Plan(manager);
        Assert.Null(plan.Refusal);
        ops.EndAt(end);
        _ = await manager.RunAsync(plan, answer, null, Token);
        return ops;
    }

    // Starts the app again. It returns whether the app ended before it had put everything right.
    private static async Task<bool> RecoverAsync(FileWorkspace workspace, int end)
    {
        var ops = new EndingOps();
        ops.EndAt(end);
        using var manager = workspace.Manager(ops);
        await manager.RecoverAsync();
        await manager.Cleared;
        return ops.HasEnded;
    }

    private static IReadOnlyList<string> TreeOf(FileWorkspace workspace) =>
    [
        .. Describe(workspace.Drive).Select(entry => "drive " + entry),
        .. Describe(workspace.Imported).Select(entry => "imported " + entry),
        .. Describe(workspace.Outside).Select(entry => "outside " + entry),
    ];

    // A folder that meets one of its name in drive C: two files are there already, one of them deeper, and some
    // are only on one side.
    private static void Mod(FileWorkspace workspace, string from)
    {
        Write(from, "mod/a", "new a");
        Write(from, "mod/b", "new b");
        Write(from, "mod/sub/c", "new c");
        Write(workspace.Drive, "mod/a", "old a");
        Write(workspace.Drive, "mod/sub/c", "old c");
        Pair(workspace.Drive, "mod/Slot", "mod/slot");
        Pair(workspace.Drive, "mod/caf\u00e9", "mod/cafe\u0301");
    }

    // Two names that Windows takes for one, where the disk can hold both.
    private static void Pair(string root, string one, string other)
    {
        Write(root, one, "one");
        if (!File.Exists(At(root, other)))
        {
            Write(root, other, "other");
        }
    }

    private static async Task<(FilePlan Plan, FileAnswer Answer)> PutAsync(
        FileManager manager, FileWork work, FileAnswer answer, FilePlaceKind from, FilePlaceKind to, params string[] names)
    {
        var items = new List<FileLocation>();
        foreach (var name in names)
        {
            items.Add(await LocationAsync(manager, from, name));
        }

        var target = await LocationAsync(manager, to);
        return (
            work == FileWork.Move
                ? await manager.PlanMoveAsync(items, target, Token)
                : await manager.PlanCopyAsync(items, target, Token),
            answer);
    }

    // The folder outside lies beside the container.
    private static string OutsideOf(FileLocation drive)
    {
        var container = drive.Place.Root;
        foreach (var _ in StorageLayout.Prefixes.RelativePath.Split('/').Append("shared").Append("drive_c"))
        {
            container = Path.GetDirectoryName(container)!;
        }

        return container + "-outside";
    }

    private sealed record Work(Action<FileWorkspace> Fill, Func<FileManager, Task<(FilePlan Plan, FileAnswer Answer)>> Plan)
    {
        public Func<FileWorkspace, bool>? IsDone { get; init; }
    }

    // The changes of an app that the system ends at one of them: that change is not made, or a file is only begun,
    // and no change follows, also none of what the app does about the failure.
    private sealed class EndingOps : IFileOps
    {
        private readonly PhysicalFileOps _inner = new();
        private int _end = int.MaxValue;
        private int _dated;

        // The app ends at this setting of a time, counted from 1.
        public int? EndAtDating { get; init; }

        public int Changes { get; private set; }

        public bool HasEnded { get; private set; }

        // Whether the run was marked as done.
        public bool Marked { get; private set; }

        public void EndAt(int change)
        {
            Changes = 0;
            _end = change;
        }

        public void Move(string source, string destination)
        {
            Change();
            _inner.Move(source, destination);
            Marked |= Path.GetFileName(destination) == "done";
        }

        public void Replace(string source, string destination)
        {
            Change();
            _inner.Replace(source, destination);
        }

        public long CreateFile(string path, Func<Stream, long> write)
        {
            Change(() => File.WriteAllText(path, "{"));

            // Nothing here cuts the power, so nothing has to be on storage.
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            return write(output);
        }

        public void CreateDirectory(string path)
        {
            Change();
            _inner.CreateDirectory(path);
        }

        public void DeleteFile(string path)
        {
            Change();
            _inner.DeleteFile(path);
        }

        public void DeleteFolder(string path)
        {
            Change();
            _inner.DeleteFolder(path);
        }

        public void SetModified(string path, DateTime modified)
        {
            if (++_dated == EndAtDating)
            {
                _end = 0;
            }

            Change();
            _inner.SetModified(path, modified);
        }

        private void Change(Action? begun = null)
        {
            if (HasEnded || ++Changes >= _end)
            {
                if (!HasEnded)
                {
                    HasEnded = true;
                    begun?.Invoke();
                }

                throw new AppEndedException();
            }
        }
    }

    private sealed class AppEndedException : Exception
    {
        public AppEndedException()
            : base("The app has ended.")
        {
        }
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;

namespace Paneport.Core.Files;

// The folder of one run (docs/design/file-manager.md section 4): what the run writes, what it moves aside, and
// the journal of its renames. The name of the journal says how far the run is. Without one, nothing was renamed
// or everything is back. As "journal", the renames are under way, and whatever was done is taken back. As
// "done", they are all done, and only what was moved aside is left to delete. So one rename of that file is what
// makes a work count, and nothing that was moved aside is ever deleted before it.
internal sealed class FileRun
{
    private const string NewName = "new";
    private const string OldName = "old";
    private const string DraftName = "draft";
    private const string JournalName = "journal";
    private const string DoneName = "done";

    private readonly string _container;
    private readonly IFileOps _files;
    private readonly ILog _log;

    internal FileRun(string container, string folder, IFileOps files, ILog log)
    {
        _container = container;
        Folder = folder;
        _files = files;
        _log = log;
    }

    internal string Folder { get; }

    private string Old => Path.Combine(Folder, OldName);

    private string Journal => Path.Combine(Folder, JournalName);

    private string Done => Path.Combine(Folder, DoneName);

    // Where a run writes an entry before it goes into place, by the entry's number and the path below it.
    internal string NewAt(int top, string below) =>
        Path.Combine(Folder, NewName, top.ToString(CultureInfo.InvariantCulture), below);

    // The rename that moves an entry aside.
    internal JournalMove Aside(string path, int number) =>
        MoveOf(path, Path.Combine(Old, number.ToString(CultureInfo.InvariantCulture)));

    internal JournalMove MoveOf(string from, string to) => new(Relative(from), Relative(to));

    internal string Relative(string path) =>
        Path.GetRelativePath(_container, path).Replace(Path.DirectorySeparatorChar, '/');

    // Does all the renames of the journal, or none. renamed hears after each how many are done. last runs after
    // them and before the run is marked as done, so that an end of the app while it runs takes them back.
    internal void Commit(FileJournal journal, Action<int> renamed, Action? last = null)
    {
        CheckPaths(journal);
        _files.CreateDirectory(Old);
        Write(journal);
        try
        {
            for (var i = 0; i < journal.Moves.Count; i++)
            {
                _files.Move(Full(journal.Moves[i].From), Full(journal.Moves[i].To));
                renamed(i + 1);
            }

            last?.Invoke();
            _files.Move(Journal, Done);
        }
        catch (Exception exception)
        {
            if (!File.Exists(Done))
            {
                _ = Undo(journal);
                throw;
            }

            // The mark is there, so everything is in place, whatever the system said of the last step.
            Say(LogLevel.Warning, $"Marking a run as done said {exception.GetType().Name}.");
        }

        Finish(journal);
    }

    // Brings a run that the system ended to an end, by renames alone. It returns whether the folder can go.
    internal bool Recover(ICollection<uint> apps)
    {
        var done = File.Exists(Done);
        if (!done && !File.Exists(Journal))
        {
            return true;
        }

        if (FileJournal.Parse(File.ReadAllBytes(done ? Done : Journal)) is not { } journal)
        {
            Say(LogLevel.Error, "The journal of an ended run cannot be read, so its folder stays.");
            return done;
        }

        foreach (var app in journal.Apps)
        {
            apps.Add(app);
        }

        if (done)
        {
            Finish(journal);
            return true;
        }

        Say(LogLevel.Information, $"Taking an ended run back ({journal.Moves.Count} renames).");
        return Undo(journal);
    }

    // Deletes the folder. deleted hears of each file. A folder in which something may still have to go back stays.
    internal void Clear(Action? deleted = null)
    {
        try
        {
            if (!Directory.Exists(Folder) || SafeTree.IsLink(Folder))
            {
                return;
            }

            var done = File.Exists(Done);
            if (!done && (File.Exists(Journal) || (Directory.Exists(Old) && Directory.EnumerateFileSystemEntries(Old).Any())))
            {
                Say(LogLevel.Warning, "The folder of a run stays, because something in it is not back.");
                return;
            }

            // The mark goes last: without it, what is left of a run that was done would be taken for unfinished.
            foreach (var entry in Directory.GetFileSystemEntries(Folder).Where(entry => entry != Done))
            {
                DeleteTree(_files, entry, deleted);
            }

            if (done)
            {
                _files.DeleteFile(Done);
            }

            _files.DeleteFolder(Folder);
        }
        catch (Exception exception)
        {
            Say(LogLevel.Warning, $"The folder of a run stays: {exception.GetType().Name}.");
        }
    }

    // Deletes an entry with everything in it, if it is there. A link goes as a link. deleted hears of each file.
    internal static void DeleteTree(IFileOps files, string path, Action? deleted)
    {
        if (!Exists(path))
        {
            return;
        }

        if (SafeTree.IsLink(path) || !Directory.Exists(path))
        {
            files.DeleteFile(path);
            deleted?.Invoke();
            return;
        }

        foreach (var entry in Directory.GetFileSystemEntries(path))
        {
            DeleteTree(files, entry, deleted);
        }

        files.DeleteFolder(path);
    }

    // No path may be written twice, and none moved twice: the second would take what the first one brought. The
    // plan sees to it, and this holds where the plan is wrong.
    private static void CheckPaths(FileJournal journal)
    {
        var from = new HashSet<string>(StringComparer.Ordinal);
        var to = new HashSet<string>(StringComparer.Ordinal);
        foreach (var move in journal.Moves)
        {
            if (!from.Add(move.From) || !to.Add(PlaceRules.Key(move.To)))
            {
                throw new FileRefusedException(FileProblem.SameNames);
            }
        }
    }

    // The journal is read again before it counts, because what cannot be read could not be taken back.
    private void Write(FileJournal journal)
    {
        var draft = Path.Combine(Folder, DraftName);
        if (File.Exists(draft))
        {
            // The app ended while an earlier start wrote it.
            _files.DeleteFile(draft);
        }

        var bytes = journal.ToBytes();
        _ = _files.CreateFile(draft, output =>
        {
            output.Write(bytes);
            return bytes.Length;
        });
        if (FileJournal.Parse(File.ReadAllBytes(draft))?.SaysTheSame(journal) != true)
        {
            throw new IOException("The journal does not say what was written.");
        }

        if (File.Exists(Journal))
        {
            _files.Replace(draft, Journal);
        }
        else
        {
            _files.Move(draft, Journal);
        }
    }

    // Takes back what was done and then removes the journal. It returns false when something could not go back:
    // then the journal stays with the folder, and the next start of the app tries again.
    private bool Undo(FileJournal journal)
    {
        var open = new List<JournalMove>();
        var stuck = new HashSet<string>(StringComparer.Ordinal);
        for (var i = journal.Moves.Count - 1; i >= 0; i--)
        {
            var move = journal.Moves[i];
            try
            {
                if (stuck.Contains(move.From))
                {
                    // What the run brought is still at the place.
                    open.Add(move);
                }
                else if (!IsOldEntryAtItsPlace(journal, i))
                {
                    UndoOne(Full(move.From), Full(move.To));
                }
            }
            catch (Exception exception)
            {
                open.Add(move);
                _ = stuck.Add(move.To);
                Say(LogLevel.Error, $"Taking a rename back failed with {exception.GetType().Name}.");
            }
        }

        try
        {
            if (open.Count == 0)
            {
                _files.DeleteFile(Journal);
            }
            else if (open.Count < journal.Moves.Count)
            {
                // The app goes on, and what is back is the player's: a later start must not take it for the run's.
                open.Reverse();
                Write(new FileJournal { Format = FileJournal.CurrentFormat, Moves = open, Apps = journal.Apps });
            }
        }
        catch (Exception exception)
        {
            Say(LogLevel.Error, $"Changing the journal of a run failed with {exception.GetType().Name}.");
            return false;
        }

        return open.Count == 0;
    }

    // Whether a rename that replaces something finds the old entry still at the place, or there again. Then nothing
    // of the run is there, also when the rename's origin has gone: the player may have deleted the source of a move
    // in the Files app before this start.
    private bool IsOldEntryAtItsPlace(FileJournal journal, int number) =>
        number > 0
        && journal.Moves[number - 1] is var aside
        && aside.From == journal.Moves[number].To
        && IsAside(Full(aside.To))
        && !Exists(Full(aside.To));

    private bool IsAside(string to) => Path.GetDirectoryName(to) == Old;

    // A rename was done when its origin is gone. What was moved aside lies in the run's folder, which nothing
    // else changes, so there it was done when the entry is there, whatever is at its old place by now.
    private void UndoOne(string from, string to)
    {
        var isAside = IsAside(to);
        if (!Exists(to) || (!isAside && IsStillAt(from, to)))
        {
            return;
        }

        var folder = Path.GetDirectoryName(from)!;
        if (SafeTree.RunsThroughLink(_container, Relative(folder), includeLast: true))
        {
            throw new IOException("A link leads to where the entry was.");
        }

        if (!Directory.Exists(folder))
        {
            _files.CreateDirectory(folder);
        }

        // Only what was moved aside can find its place taken, by something that came later. Both stay.
        _files.Move(to, isAside && Exists(from) ? Beside(from, Directory.Exists(to)) : from);
    }

    private static string Beside(string path, bool isFolder)
    {
        var folder = Path.GetDirectoryName(path)!;
        return Path.Combine(folder, FileManager.FreeName(Path.GetFileName(path), isFolder, FileManager.NamesIn(folder)));
    }

    // Whether the entry is still where the rename takes it from. A disk that takes two names for one, such as
    // the workstation's, has it at both after a rename of the case alone, so there the name as written decides.
    private static bool IsStillAt(string from, string to)
    {
        var folder = Path.GetDirectoryName(from)!;
        return folder == Path.GetDirectoryName(to)
            ? Directory.Exists(folder)
                && Directory.EnumerateFileSystemEntries(folder).Any(entry => Path.GetFileName(entry) == Path.GetFileName(from))
            : Exists(from);
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || SafeTree.IsLink(path);

    // What a run that is done still does in the places: a folder that it emptied goes. One that holds something
    // that stayed, such as a link, stays.
    private void Finish(FileJournal journal)
    {
        foreach (var emptied in journal.Emptied)
        {
            var folder = Full(emptied);
            try
            {
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    _files.DeleteFolder(folder);
                }
            }
            catch (Exception exception)
            {
                Say(LogLevel.Warning, $"An empty folder stays: {exception.GetType().Name}.");
            }
        }
    }

    private string Full(string relative) => Path.Combine([_container, .. relative.Split('/')]);

    private void Say(LogLevel level, string message) => _log.Write(level, nameof(FileManager), message);
}

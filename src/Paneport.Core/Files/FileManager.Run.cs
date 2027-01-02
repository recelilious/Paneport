// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Globalization;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Files;

// The run of a work. Everything that is written goes into a folder of the run's own first; then it is
// renamed into place entry by entry, and what it replaces is renamed into that folder before. A run whose
// renames are not all done is taken back, at once when one fails, and at the app's next start when the
// system ended the app (FileRun).
public sealed partial class FileManager
{
    /// <summary>The free space that a work that writes leaves besides what it writes.</summary>
    public const long SpaceMargin = 256L * 1024 * 1024;

    private const string ShareFolderName = "files";
    private const int PartBytes = 1024 * 1024;

    private readonly SemaphoreSlim _oneRun = new(1, 1);
    private readonly FileWorkGate _gate;
    private readonly FileRuns _runs;
    private readonly Lazy<Task> _recovery;

    // The folders whose copies a share still hands out; only used while a run or a release has its turn.
    private readonly HashSet<string> _shared = new(StringComparer.Ordinal);

    // What the recovery left to delete, which nothing else waits for; tests do.
    internal Task Cleared { get; private set; } = Task.CompletedTask;

    private string RunsFolder => StorageLayout.PathOf(_container, StorageLayout.Files);

    // The copies that a share hands out lie among the caches: they are lost without harm.
    private string ShareFolder => Path.Combine(StorageLayout.PathOf(_container, StorageLayout.Caches), ShareFolderName);

    /// <summary>
    /// Puts right what an ended run of the app left: a work whose renames were not all done is taken back. It
    /// happens once, at the first call, which the app makes at its start; everything else here waits for it.
    /// </summary>
    /// <returns>A task that completes when nothing is left to rename. It never fails.</returns>
    public Task RecoverAsync() => _recovery.Value;

    /// <summary>Says how much has to be freed before a work that writes has room, as the phone is now.</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The bytes, or 0 when there is room or the free space is not known.</returns>
    public long ShortOf(FilePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return _options.FreeBytes(_container) is { } free ? Math.Max(0, plan.Bytes + SpaceMargin - free) : 0;
    }

    /// <summary>
    /// Runs a plan, after checking everything again. One work runs at a time, on a worker thread.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="answer">What to do with names that are there already.</param>
    /// <param name="progress">Receives how far the run is, or null.</param>
    /// <param name="cancellationToken">Cancels the run until it begins to rename into place, and not after.</param>
    /// <returns>How it ended. A refused or failed work has changed nothing.</returns>
    /// <exception cref="OperationCanceledException">The run was cancelled, and nothing was changed.</exception>
    public async Task<FileResult> RunAsync(
        FilePlan plan, FileAnswer answer, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        await RecoverAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        await _oneRun.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // No title's Windows files are deleted under it.
            using var reading = await _gate.ReadAsync(cancellationToken).ConfigureAwait(false);

            // A phone that nobody touches locks itself and suspends the app, in the middle of a copy too.
            using var awake = _options.CopyHold?.Begin();
            return await Task.Run(() => RunCoreAsync(plan, answer, progress, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _ = _oneRun.Release();
        }
    }

    /// <summary>Gives back the paths of a share, whose copies are then deleted.</summary>
    /// <param name="result">What the run of the share gave.</param>
    /// <returns>A task that completes once the copies are gone.</returns>
    public async Task ReleaseShareAsync(FileResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        await _oneRun.WaitAsync().ConfigureAwait(false);
        try
        {
            if (result.SharedFolder is { } folder && _shared.Remove(folder))
            {
                await Task.Run(() => DeleteShare(folder)).ConfigureAwait(false);
            }
        }
        finally
        {
            _ = _oneRun.Release();
        }
    }

    /// <summary>Releases the lock that keeps the works one at a time.</summary>
    public void Dispose()
    {
        _oneRun.Dispose();
        if (_options.Gate is null)
        {
            _gate.Dispose();
        }
    }

    private static bool SameSteps(Layout one, Layout other) =>
        one.Steps.Select(step => (step.To, step.Replaced)).SequenceEqual(other.Steps.Select(step => (step.To, step.Replaced)));

    private void Recover()
    {
        IReadOnlyList<FileRun> over = [];
        IReadOnlyCollection<uint> apps = [];
        try
        {
            _files.CreateDirectory(RunsFolder);
            _options.Storage.MarkAgain(StorageLayout.Files);
            (over, apps) = _runs.Recover();
        }
        catch (Exception exception)
        {
            _options.Log.Write(LogLevel.Error, LogSource, $"Looking for ended runs failed with {exception.GetType().Name}.");
        }

        // The deletions can take long, and nothing has to wait for them.
        var shares = LeftShares();
        if (over.Count > 0 || apps.Count > 0 || shares.Length > 0)
        {
            Cleared = Task.Run(async () =>
            {
                foreach (var run in over)
                {
                    run.Clear();
                }

                foreach (var share in shares)
                {
                    DeleteShare(share);
                }

                await ClassifyAgainAsync(apps).ConfigureAwait(false);
            });
        }
    }

    // The copies that the shares of an earlier run of the app left. A share that begins while they are deleted has
    // its copies beside them, which stay.
    private string[] LeftShares()
    {
        try
        {
            return SafeTree.IsLink(ShareFolder) ? [ShareFolder]
                : Directory.Exists(ShareFolder) ? Directory.GetFileSystemEntries(ShareFolder)
                : [];
        }
        catch (Exception exception)
        {
            _options.Log.Write(LogLevel.Warning, LogSource, $"Looking for the copies of shares failed with {exception.GetType().Name}.");
            return [];
        }
    }

    // The layout of now, or a refusal when it is more than what the user saw in the plan.
    private async Task<Layout> CheckAgainAsync(FilePlan plan, FileAnswer answer, CancellationToken cancellationToken)
    {
        if (plan.Refusal is { } refused)
        {
            throw new FileRefusedException(refused);
        }

        if (answer == FileAnswer.None && plan.NamesThere.Count > 0)
        {
            throw new FileRefusedException(FileProblem.NeedsAnswer);
        }

        var replace = answer == FileAnswer.Replace;
        var fresh = await AnalyzeAsync(plan.Request, replace ? answer : FileAnswer.KeepBoth, cancellationToken)
            .ConfigureAwait(false);
        var seen = replace ? plan.ReplaceLayout : plan.KeepLayout;
        if (seen is null
            || !fresh.NamesThere.All(seen.NamesThere.Contains)
            || !fresh.Replaced.IsSubsetOf(seen.Replaced)
            || !fresh.Gone.IsSubsetOf(seen.Gone)
            || (fresh.Steam && !seen.Steam)
            || (fresh.Windows && !seen.Windows))
        {
            throw new FileRefusedException(FileProblem.Changed);
        }

        return fresh;
    }

    private async Task<FileResult> RunCoreAsync(
        FilePlan plan, FileAnswer answer, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        var writes = plan.Work is FileWork.Copy or FileWork.Import or FileWork.Unzip;
        Layout? layout = null;
        FileRun? run = null;
        var renamed = 0;
        try
        {
            if (plan.Work == FileWork.Share)
            {
                layout = await CheckAgainAsync(plan, answer, cancellationToken).ConfigureAwait(false);
                var shared = HandOver(layout, progress, cancellationToken);
                Done(plan.Work, layout);
                return shared;
            }

            if (writes)
            {
                layout = await CheckAgainAsync(plan, answer, cancellationToken).ConfigureAwait(false);
                run = _runs.New();
                WriteNew(plan, layout, run, progress, cancellationToken);
            }

            // From this last look until the last rename, no game and no download may begin on these files.
            using (await _gate.EnterAsync(cancellationToken).ConfigureAwait(false))
            {
                var now = await CheckAgainAsync(plan, answer, cancellationToken).ConfigureAwait(false);
                if (layout is not null && !SameSteps(layout, now))
                {
                    throw new FileRefusedException(FileProblem.Changed);
                }

                layout ??= now;
                cancellationToken.ThrowIfCancellationRequested();
                if (layout.NewFolder is { } made)
                {
                    _files.CreateDirectory(made);
                    renamed = 1;
                }
                else
                {
                    var whole = writes ? layout.Bytes : plan.Work == FileWork.Delete ? layout.Files : layout.Steps.Count;
                    tell(writes ? whole : 0, whole);
                    run ??= _runs.New();

                    // The files that a move brings into an added title from elsewhere keep their old times,
                    // by which they would count as what the title came with (save-export.md section 9.2).
                    // A move within the title keeps them, or the title's own files would look written.
                    var dates = plan.Work == FileWork.Move
                        && plan.Request.Target?.Place is { Kind: FilePlaceKind.AddedTitle } into
                        && into.Id != plan.Request.Items[0].Place.Id;
                    run.Commit(
                        JournalOf(plan.Work, layout, run),
                        count =>
                        {
                            renamed = count;
                            if (plan.Work is FileWork.Move or FileWork.Rename)
                            {
                                // A rename that makes way for another counts with it.
                                tell(Math.Min(count, whole), whole);
                            }
                        },
                        dates ? () => DateNow(layout) : null);
                }
            }

            Done(plan.Work, layout);
            return new FileResult(null, layout.Files, layout.Bytes)
            {
                Folder = plan.Work == FileWork.Unzip ? layout.Steps[0].To : null,
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var refusal = Refusal(exception);
            var why = refusal.Problem == FileProblem.Failed ? refusal.ErrorType : refusal.Problem.ToString();
            _options.Log.Write(LogLevel.Warning, LogSource, $"Not done: {plan.Work} ({why}).");
            return new FileResult(refusal, 0, 0);
        }
        finally
        {
            // Of a deletion, this is the long part.
            var deleted = 0;
            run?.Clear(plan.Work == FileWork.Delete ? () => tell(++deleted, Math.Max(deleted, layout?.Files ?? 0)) : null);
            if (renamed > 0 && layout is not null)
            {
                await AfterAsync(layout.Changed).ConfigureAwait(false);
            }
        }

        // From the renames on a cancel is not taken any more, and the page shows none.
        void tell(long done, long total) => progress?.Report(new FileProgress(done, total) { CanCancel = false });
    }

    private void Done(FileWork work, Layout layout) => _options.Log.Write(
        LogLevel.Information,
        LogSource,
        string.Create(CultureInfo.InvariantCulture, $"Done: {work} (files {layout.Files}, bytes {layout.Bytes})."));

    private void CheckSpace(long bytes)
    {
        if (_options.FreeBytes(_container) is { } free && bytes + SpaceMargin > free)
        {
            throw new FileRefusedException(FileProblem.NoSpace);
        }
    }

    // Gives the paths of a share. Where a folder holds something that stays, the path is that of a copy
    // without it, which is kept until the page gives it back.
    private FileResult HandOver(Layout layout, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        if (!layout.Shares.Any(share => share.Copy))
        {
            return new FileResult(null, layout.Files, layout.Bytes) { Paths = [.. layout.Shares.Select(share => share.Node.FullPath)] };
        }

        CheckSpace(layout.Bytes);
        var folder = Path.Combine(ShareFolder, Guid.NewGuid().ToString("N"));
        var handedOver = false;
        try
        {
            var paths = new List<string>();
            var copied = 0L;
            for (var i = 0; i < layout.Shares.Count; i++)
            {
                var (node, rules, copy) = layout.Shares[i];
                if (!copy)
                {
                    paths.Add(node.FullPath);
                    continue;
                }

                var made = Path.Combine(folder, i.ToString(CultureInfo.InvariantCulture), node.Name);
                copied = CopyTree(node, made, below => !rules.IsSteamFile(below.Path), copied, look);
                paths.Add(made);
            }

            cancellationToken.ThrowIfCancellationRequested();
            handedOver = _shared.Add(folder);
            return new FileResult(null, layout.Files, layout.Bytes) { Paths = paths, SharedFolder = folder };
        }
        finally
        {
            if (!handedOver)
            {
                DeleteShare(folder);
            }
        }

        void look(long written)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new FileProgress(written, Math.Max(layout.Bytes, written)));
        }
    }

    // Writes what comes in into the run's folder: copies, or the content of an archive, which is read and
    // checked again as it is now.
    private void WriteNew(
        FilePlan plan, Layout layout, FileRun run, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        var total = layout.Bytes;
        CheckSpace(total);
        if (plan.Work != FileWork.Unzip)
        {
            var copied = 0L;
            for (var top = 0; top < layout.Staged.Count; top++)
            {
                copied = CopyTree(layout.Staged[top], run.NewAt(top, string.Empty), static _ => true, copied, look);
            }

            return;
        }

        using var contents = ZipContents.Open(layout.Steps[0].From, plan.Request.Language);
        total = contents.Bytes;
        CheckSpace(total);
        var skip = contents.TopFolder is null ? 0 : 1;
        var root = run.NewAt(0, string.Empty);
        _files.CreateDirectory(root);
        var written = 0L;
        foreach (var (parts, entry) in contents.Items)
        {
            var to = Path.Combine([root, .. parts.Skip(skip)]);
            _files.CreateDirectory(entry is null ? to : Path.GetDirectoryName(to)!);
            if (entry is not null)
            {
                var before = written;
                written += _files.CreateFile(to, output => ZipContents.Extract(entry, output, part => look(before + part)));
            }
        }

        // Before each part of a file: a cancel, a game that starts and a title that goes to work end it at once.
        void look(long done)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var place in layout.Changed)
            {
                CheckChangeable(place);
            }

            progress?.Report(new FileProgress(done, Math.Max(total, done)));
        }
    }

    // Copies an entry with everything below it that may come along. look hears, before each part of a file, how
    // many bytes are written with those of before, and ends the copy by throwing. It returns their number.
    private long CopyTree(FileNode node, string to, Func<FileNode, bool> comes, long before, Action<long> look)
    {
        _files.CreateDirectory(Path.GetDirectoryName(to)!);
        foreach (var below in node.All())
        {
            var relative = Path.GetRelativePath(node.FullPath, below.FullPath);
            var place = relative == "." ? to : Path.Combine(to, relative);
            if (below.IsFolder)
            {
                _files.CreateDirectory(place);
            }
            else if (comes(below))
            {
                var written = before;
                before += CopyFile(below.FullPath, place, part => look(written + part));
            }
        }

        return before;
    }

    private long CopyFile(string source, string destination, Action<long> look)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        return _files.CreateFile(destination, output =>
        {
            var part = ArrayPool<byte>.Shared.Rent(PartBytes);
            try
            {
                var copied = 0L;
                int read;
                do
                {
                    look(copied);
                    read = input.Read(part, 0, PartBytes);
                    output.Write(part, 0, read);
                    copied += read;
                }
                while (read > 0);
                return copied;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(part);
            }
        });
    }

    // The renames of a work, in their order. What makes way goes aside right before what takes its place.
    private static FileJournal JournalOf(FileWork work, Layout layout, FileRun run)
    {
        var journal = new FileJournal
        {
            Format = FileJournal.CurrentFormat,
            Emptied = [.. layout.Emptied.Select(run.Relative)],
            Apps = [.. layout.Changed.SelectMany(place => place.AppIds).Distinct()],
        };
        var aside = 0;
        foreach (var step in layout.Steps)
        {
            if (work == FileWork.Delete)
            {
                journal.Moves.Add(run.Aside(step.From, aside++));
                continue;
            }

            if (step.Replaced is { } old)
            {
                journal.Moves.Add(run.Aside(old, aside++));
            }

            journal.Moves.Add(run.MoveOf(
                work is FileWork.Rename or FileWork.Move ? step.From : run.NewAt(step.Top, step.Below), step.To));
        }

        return journal;
    }

    // Gives every file that a move brought the time of now. The move is done by then, so nothing here fails it.
    // A link is neither followed nor changed, and a folder keeps its time.
    private void DateNow(Layout layout)
    {
        var rules = new PlaceRules(isDriveC: false);
        var now = DateTime.UtcNow;
        string? failed = null;
        foreach (var step in layout.Steps)
        {
            try
            {
                if (SafeTree.IsLink(step.To) || step.To.EndsWith('?'))
                {
                    continue;
                }

                date(step.To, Directory.Exists(step.To));
            }
            catch (Exception exception)
            {
                failed = exception.GetType().Name;
            }
        }

        if (failed is not null)
        {
            _options.Log.Write(LogLevel.Warning, LogSource, $"A moved file keeps its old time: {failed}.");
        }

        // One entry that cannot be dated does not keep the others from it.
        void date(string path, bool isFolder)
        {
            try
            {
                if (!isFolder)
                {
                    _files.SetModified(path, now);
                    return;
                }

                foreach (var entry in DiskEntry.Read(path).Where(entry => !rules.IsLink(entry)))
                {
                    date(entry.FullPath, entry.IsFolder);
                }
            }
            catch (Exception exception)
            {
                failed = exception.GetType().Name;
            }
        }
    }

    private void DeleteShare(string folder)
    {
        try
        {
            FileRun.DeleteTree(_files, folder, null);
        }
        catch (Exception exception)
        {
            _options.Log.Write(LogLevel.Warning, LogSource, $"The copies of a share stay: {exception.GetType().Name}.");
        }
    }

    // A changed title is classified again, and the folders that do not go into backups are marked again.
    private async Task AfterAsync(IReadOnlyList<FilePlace> changed)
    {
        foreach (var kind in changed.Select(place => place.Kind).Distinct())
        {
            if (kind == FilePlaceKind.DriveC)
            {
                _options.Storage.MarkAgain(StorageLayout.Prefixes);
            }
            else if (kind is FilePlaceKind.SteamTitle or FilePlaceKind.AddedTitle)
            {
                _options.Storage.MarkAgain(StorageLayout.Library);
            }
        }

        await ClassifyAgainAsync(changed.SelectMany(place => place.AppIds).Distinct()).ConfigureAwait(false);
    }

    private async Task ClassifyAgainAsync(IEnumerable<uint> apps)
    {
        foreach (var appId in apps)
        {
            try
            {
                if (_options.ClassifyAgain is { } classify)
                {
                    await classify(appId).ConfigureAwait(false);
                }
            }
            catch (Exception exception)
            {
                _options.Log.Write(LogLevel.Warning, LogSource, $"Classifying a title again failed with {exception.GetType().Name}.");
            }
        }
    }
}

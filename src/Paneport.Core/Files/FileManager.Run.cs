// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Files;

// The run of a work. Everything that is written goes into a folder of the run's own first; then it is
// renamed into place entry by entry, and what it replaces is renamed into that folder before. When a
// rename fails, all of them are taken back.
public sealed partial class FileManager
{
    /// <summary>The free space that a work that writes leaves besides what it writes.</summary>
    public const long SpaceMargin = 256L * 1024 * 1024;

    private const string StagingFolderName = "files";
    private const string NewName = "new";
    private const string OldName = "old";
    private const string FromSuffix = ".from";

    // Marks a run whose renames are all done, so that nothing of it is put back.
    private const string DoneName = "done";

    // Marks a run whose renames could not all be taken back, so that what it still holds is not deleted.
    private const string KeepName = "keep";

    private const string ShareName = "share";

    private readonly SemaphoreSlim _gate = new(1, 1);

    // The run folders whose copies a share still hands out; only used under the gate.
    private readonly HashSet<string> _shared = new(StringComparer.Ordinal);

    private string StagingFolder => Path.Combine(StorageLayout.PathOf(_container, StorageLayout.Caches), StagingFolderName);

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
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => RunCoreAsync(plan, answer, progress, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Gives back the paths of a share, whose copies are then deleted.</summary>
    /// <param name="result">What the run of the share gave.</param>
    /// <returns>A task that completes once the copies are gone.</returns>
    public async Task ReleaseShareAsync(FileResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (result.SharedFolder is { } folder && _shared.Remove(folder))
            {
                Clear(folder);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Releases the lock that keeps the works one at a time.</summary>
    public void Dispose() => _gate.Dispose();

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
        var run = Path.Combine(StagingFolder, Guid.NewGuid().ToString("N"));
        Layout? layout = null;
        var moved = false;
        try
        {
            Sweep();
            layout = await CheckAgainAsync(plan, answer, cancellationToken).ConfigureAwait(false);
            if (plan.Work == FileWork.Share)
            {
                var shared = HandOver(layout, run, progress, cancellationToken);
                Done(plan.Work, layout);
                return shared;
            }

            var writes = plan.Work is FileWork.Copy or FileWork.Import or FileWork.Unzip;
            if (writes)
            {
                CheckSpace(layout.Bytes);
                if (plan.Work == FileWork.Unzip)
                {
                    Unpack(layout.Steps[0].From, plan.Request.Language, run, progress, cancellationToken);
                }
                else
                {
                    Stage(layout, run, progress, cancellationToken);
                }

                // A copy takes time, so everything is looked at once more before anything moves.
                var fresh = await CheckAgainAsync(plan, answer, cancellationToken).ConfigureAwait(false);
                if (!fresh.Steps.Select(step => (step.To, step.Replaced))
                    .SequenceEqual(layout.Steps.Select(step => (step.To, step.Replaced))))
                {
                    throw new FileRefusedException(FileProblem.Changed);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            Commit(plan.Work, layout, run, writes ? null : progress, ref moved);
            Done(plan.Work, layout);
            return new FileResult(null, layout.Files, layout.Bytes);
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
            if (!_shared.Contains(run))
            {
                Clear(run);
            }

            if (moved && layout is not null)
            {
                await AfterAsync(layout.Changed).ConfigureAwait(false);
            }
        }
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
    // without it, made in the run's folder, which is kept until the page gives it back.
    private FileResult HandOver(Layout layout, string run, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        CheckSpace(layout.Bytes);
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

            var made = Path.Combine(run, ShareName, i.ToString(CultureInfo.InvariantCulture), node.Name);
            foreach (var below in node.All())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(node.FullPath, below.FullPath);
                var to = relative == "." ? made : Path.Combine(made, relative);
                if (below.IsFolder)
                {
                    _files.CreateDirectory(to);
                }
                else if (!rules.IsSteamFile(below.Path))
                {
                    copied += _files.CopyFile(below.FullPath, to, cancellationToken);
                    progress?.Report(new FileProgress(copied, Math.Max(layout.Bytes, copied)));
                }
            }

            paths.Add(made);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var kept = layout.Shares.Any(share => share.Copy) ? run : null;
        if (kept is not null)
        {
            _shared.Add(kept);
        }

        return new FileResult(null, layout.Files, layout.Bytes) { Paths = paths, SharedFolder = kept };
    }

    // Copies what comes in into the run's folder.
    private void Stage(Layout layout, string run, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        var copied = 0L;
        for (var top = 0; top < layout.Staged.Count; top++)
        {
            var node = layout.Staged[top];
            var staged = Path.Combine(run, NewName, top.ToString(CultureInfo.InvariantCulture));
            _files.CreateDirectory(Path.GetDirectoryName(staged)!);
            foreach (var below in node.All())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(node.FullPath, below.FullPath);
                var to = relative == "." ? staged : Path.Combine(staged, relative);
                if (below.IsFolder)
                {
                    _files.CreateDirectory(to);
                }
                else
                {
                    copied += _files.CopyFile(below.FullPath, to, cancellationToken);
                    progress?.Report(new FileProgress(copied, Math.Max(layout.Bytes, copied)));
                }
            }
        }
    }

    // Unpacks an archive into the run's folder. It is read and checked again as it is now.
    private void Unpack(
        string archive, string? language, string run, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        using var contents = ZipContents.Open(archive, language);
        var total = contents.Bytes;
        CheckSpace(total);
        var skip = contents.TopFolder is null ? 0 : 1;
        var staged = Path.Combine(run, NewName, "0");
        _files.CreateDirectory(staged);
        var written = 0L;
        foreach (var (parts, entry) in contents.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var to = Path.Combine([staged, .. parts.Skip(skip)]);
            if (entry is null)
            {
                _files.CreateDirectory(to);
            }
            else
            {
                _files.CreateDirectory(Path.GetDirectoryName(to)!);
                written += ZipContents.Extract(entry, to, cancellationToken);
                progress?.Report(new FileProgress(written, total));
            }
        }
    }

    // Renames everything into place. A cancel is not taken any more.
    private void Commit(FileWork work, Layout layout, string run, IProgress<FileProgress>? progress, ref bool moved)
    {
        if (layout.NewFolder is { } made)
        {
            _files.CreateDirectory(made);
            moved = true;
            return;
        }

        var done = new List<(string From, string To)>();
        var stashed = 0;
        try
        {
            foreach (var step in layout.Steps)
            {
                if (work == FileWork.Delete)
                {
                    Stash(step.From, run, stashed++, done);
                }
                else
                {
                    if (step.Replaced is not null)
                    {
                        Stash(step.Replaced, run, stashed++, done);
                    }

                    var from = work is FileWork.Rename or FileWork.Move
                        ? step.From
                        : Path.Combine(run, NewName, step.Top.ToString(CultureInfo.InvariantCulture), step.Below);
                    Rename(from, step.To, done);
                }

                progress?.Report(new FileProgress(done.Count, layout.Steps.Count));
            }

            if (stashed > 0)
            {
                File.WriteAllText(Path.Combine(run, DoneName), string.Empty);
            }
        }
        catch
        {
            moved = done.Count > 0;
            TakeBack(done, run);
            throw;
        }

        moved = done.Count > 0;
        foreach (var folder in layout.Emptied)
        {
            DeleteIfEmpty(folder);
        }
    }

    private void Rename(string from, string to, List<(string From, string To)> done)
    {
        _files.Move(from, to);
        done.Add((from, to));
    }

    // Moves an entry out of the way, into the run's folder. Where it was is noted first, so that a run
    // that the system ends in the middle can put it back.
    private void Stash(string path, string run, int number, List<(string From, string To)> done)
    {
        var old = Path.Combine(run, OldName);
        _files.CreateDirectory(old);
        var kept = Path.Combine(old, number.ToString(CultureInfo.InvariantCulture));
        File.WriteAllText(
            kept + FromSuffix, Path.GetRelativePath(_container, path).Replace(Path.DirectorySeparatorChar, '/'), Encoding.UTF8);
        Rename(path, kept, done);
    }

    private void TakeBack(List<(string From, string To)> done, string run)
    {
        for (var i = done.Count - 1; i >= 0; i--)
        {
            try
            {
                _files.Move(done[i].To, done[i].From);
            }
            catch (Exception exception)
            {
                File.WriteAllText(Path.Combine(run, KeepName), string.Empty);
                _options.Log.Write(LogLevel.Error, LogSource, $"Taking a rename back failed with {exception.GetType().Name}.");
            }
        }
    }

    private static void DeleteIfEmpty(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It holds something that stayed, such as a link, so it stays.
        }
    }

    // What earlier runs left goes before the next work.
    private void Sweep()
    {
        if (!IsOwnFolder(StagingFolder))
        {
            return;
        }

        foreach (var folder in Directory.GetDirectories(StagingFolder).Where(folder => !_shared.Contains(folder)))
        {
            Clear(folder);
        }
    }

    // Deletes a run's folder. What a run that did not finish had moved out of the way goes back first,
    // where its place is still free; a folder that holds something which cannot go back stays.
    private void Clear(string run)
    {
        try
        {
            if (!Directory.Exists(run))
            {
                return;
            }

            var old = Path.Combine(run, OldName);
            if (!SafeTree.IsLink(run) && !File.Exists(Path.Combine(run, DoneName)) && Directory.Exists(old))
            {
                foreach (var note in Directory.GetFiles(old, "*" + FromSuffix))
                {
                    PutBack(note[..^FromSuffix.Length], File.ReadAllText(note, Encoding.UTF8));
                }
            }

            // Of a run that could not take its renames back, what is still out of its place stays.
            if (File.Exists(Path.Combine(run, KeepName)) && Directory.Exists(old)
                && Directory.GetFileSystemEntries(old).Any(entry => !entry.EndsWith(FromSuffix, StringComparison.Ordinal)))
            {
                return;
            }

            // What was moved aside goes before the mark that says so, or a run that is ended here would be
            // taken for unfinished, and half of a deleted folder would come back.
            if (!SafeTree.IsLink(run))
            {
                SafeTree.DeleteTree(old);
            }

            SafeTree.DeleteTree(run);
        }
        catch (Exception exception)
        {
            _options.Log.Write(LogLevel.Warning, LogSource, $"A staging folder stays: {exception.GetType().Name}.");
        }
    }

    private void PutBack(string kept, string relative)
    {
        var parts = relative.Split('/');
        if (parts.Any(part => part is "" or "." or "..") || !(File.Exists(kept) || Directory.Exists(kept)))
        {
            return;
        }

        var place = Path.Combine([_container, .. parts]);
        if (File.Exists(place) || Directory.Exists(place))
        {
            return;
        }

        if (!IsOwnFolder(Path.GetDirectoryName(place)!))
        {
            throw new IOException("Where the entry was is not there.");
        }

        _files.Move(kept, place);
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

        foreach (var appId in changed.SelectMany(place => place.AppIds).Distinct())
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

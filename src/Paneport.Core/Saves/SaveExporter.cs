// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Steam;
using Paneport.Core.Storage;

namespace Paneport.Core.Saves;

/// <summary>
/// Copies the user folder of each Wine prefix into its own new folder of <c>Documents/Saves/</c>, where
/// the Files app shows it (C-0004 section 4; docs/design/save-export.md). It only reads the prefixes:
/// nothing inside one changes, and no symbolic link is followed or copied. The data folders of Valve's
/// client stay out of the copy, because they can hold a sign-in (C-0007 section 3).
/// </summary>
/// <remarks>
/// <para>
/// Each folder is named for its prefix and the time of the export, such as
/// <c>shared-20261217T083000Z</c>, with a number added when that name is taken. The copies are made
/// in a staging folder of <c>Library/Caches/Paneport/save-export/</c>, which is new for each run, and
/// each is renamed into the Saves folder once every copy is whole. Both folders are in the app
/// container, on one volume, so a rename takes one step. The only thing that an export does in the
/// Saves folder is to add those folders: it never replaces, changes or deletes anything there, and an
/// export that fails or is cancelled leaves no folder there. The only things that it deletes are
/// staging folders of the caches folder: those of its own run, and those that an earlier run that the
/// system ended left behind.
/// </para>
/// <para>
/// The log holds counts and exception types only, never a path or a file name. Everything runs one
/// export at a time, on a worker thread.
/// </para>
/// </remarks>
public sealed class SaveExporter : ISaveExporter, IDisposable
{
    /// <summary>The free space that an export leaves besides the copy.</summary>
    public const long SpaceMargin = 256L * 1024 * 1024;

    /// <summary>
    /// The folder that an export copies, relative to a prefix: the user of the template prefix, which
    /// the host gives every session as <c>USER</c> (docs/design/runtime-ios.md section 7).
    /// </summary>
    public const string UserFolder = "drive_c/users/paneport";

    /// <summary>
    /// The name of the folder of <c>Library/Caches/Paneport/</c> that holds the staging folders of the
    /// exports, one for each run.
    /// </summary>
    public const string StagingFolderName = "save-export";

    private const string LogSource = nameof(SaveExporter);
    private const long ReportEveryBytes = 1024 * 1024;
    private const int ReportEveryFiles = 64;

    private readonly string _containerRoot;
    private readonly IPrefixFiles _files;
    private readonly Func<string, long?> _freeBytes;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly Func<string> _newRunName;
    private readonly FileWorkGate? _work;
    private readonly IWrittenFiles? _written;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates the exporter for an app container.</summary>
    /// <param name="containerRoot">The app container's root folder.</param>
    /// <param name="files">The file operations.</param>
    /// <param name="freeBytes">The free space of the volume that holds a path, or null when unknown.</param>
    /// <param name="time">The clock, whose UTC time names the export's folders.</param>
    /// <param name="log">The log. No path or file name is written to it.</param>
    /// <param name="newRunName">
    /// Makes the name of a run's staging folder, which must not exist yet, or null for a random one.
    /// </param>
    /// <param name="work">What keeps a title's Windows files from being deleted under an export, or null where nothing deletes them.</param>
    /// <param name="written">What lists the files that the games wrote into their own folders, or null where only the prefixes are exported.</param>
    public SaveExporter(
        string containerRoot,
        IPrefixFiles files,
        Func<string, long?> freeBytes,
        TimeProvider time,
        ILog log,
        Func<string>? newRunName = null,
        FileWorkGate? work = null,
        IWrittenFiles? written = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerRoot);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(freeBytes);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _containerRoot = containerRoot;
        _files = files;
        _freeBytes = freeBytes;
        _time = time;
        _log = log;
        _newRunName = newRunName ?? (() => Guid.NewGuid().ToString("N"));
        _work = work;
        _written = written;
    }

    /// <inheritdoc />
    public async Task<SaveExportResult> ExportAsync(
        TitleId? title, IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var reading = _work is null ? null : await _work.ReadAsync(cancellationToken).ConfigureAwait(false);
            return await Task.Run(() => Run(title, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or SaveExportException))
        {
            // The exceptions of the file system, and any other that a path can cause, can name a local
            // path in their message, so the user and the log get their type only.
            _log.Write(LogLevel.Error, LogSource, $"Exporting the saves failed with {exception.GetType().Name}.");
            throw new SaveExportException(SaveTexts.NotExportedWithType(exception.GetType().Name), exception);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Releases the lock that serializes the exports.</summary>
    public void Dispose() => _gate.Dispose();

    // A prefix's folder name is made of the characters that PrefixInstaller allows. That leaves out a
    // staging folder that an install left behind, and a folder that Paneport did not make.
    private static bool IsPrefixName(string name) =>
        name.Length > 0 && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private SaveExportResult Run(
        TitleId? title, IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        // What earlier runs left in the caches folder goes first, so that the space it held counts as
        // free when the space is checked, and so that none of it can end up in this export.
        var stagingFolder = Path.Combine(StorageLayout.PathOf(_containerRoot, StorageLayout.Caches), StagingFolderName);
        SweepStaging(stagingFolder);

        var sources = FindSources(title, cancellationToken);
        if (sources.Count == 0)
        {
            _log.Write(LogLevel.Information, LogSource, "No prefix holds a user folder, so there is nothing to export.");
            return new SaveExportResult([], 0);
        }

        var total = sources.Sum(source => source.Bytes);
        if (_freeBytes(_containerRoot) is { } free && total + SpaceMargin > free)
        {
            _log.Write(LogLevel.Warning, LogSource, "The export needs more space than the device has free.");
            throw new SaveExportException(SaveTexts.NotEnoughSpace);
        }

        var savesFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Saves);
        _files.CreateDirectory(savesFolder);

        // The run's own staging folder, which is new: nothing of an earlier run is in it. If this call
        // fails, the folder is not this run's to delete.
        var runFolder = Path.Combine(stagingFolder, _newRunName());
        CreateNewFolder(runFolder);

        var stamp = _time.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var tally = new Tally(total, progress);
        var staged = new List<(string Staging, string Final)>();
        var exports = new List<ExportedSaves>();
        try
        {
            foreach (var source in sources)
            {
                var name = UniqueName(savesFolder, $"{source.Name}-{stamp}");
                var staging = Path.Combine(runFolder, name);
                staged.Add((staging, Path.Combine(savesFolder, name)));
                var (files, bytes) = Copy(source, staging, tally, cancellationToken);
                exports.Add(new ExportedSaves(source.Name, name, files, bytes));
            }

            // The renames make the folders appear and take little time, so a cancel that comes after
            // the last file stops the export here, and none comes after this check.
            cancellationToken.ThrowIfCancellationRequested();
            tally.Finish();
            var renamed = 0;
            foreach (var (staging, final) in staged)
            {
                try
                {
                    _files.MoveDirectory(staging, final);
                }
                catch (Exception exception) when (renamed > 0)
                {
                    // An earlier folder is in the Saves folder already, whole, so the user is told how
                    // many, as counts only: the messages of the file system can hold local paths.
                    var whole = renamed;
                    var wholeInEnglish = UiLanguage.InEnglish(() => SaveTexts.FoldersWhole(whole, staged.Count));
                    _log.Write(
                        LogLevel.Error,
                        LogSource,
                        $"Exporting the saves failed with {exception.GetType().Name}; {wholeInEnglish}.");
                    throw new SaveExportException(
                        SaveTexts.OthersFailed(exception.GetType().Name, SaveTexts.FoldersWhole(whole, staged.Count)),
                        exception);
                }

                renamed++;
            }
        }
        catch
        {
            // A folder that was renamed is whole and stays in the Saves folder, which this run never
            // deletes from; what is still staged goes with the run's staging folder.
            DeleteQuietly(runFolder);
            throw;
        }

        // Every copy has moved, so the run's staging folder is empty.
        DeleteQuietly(runFolder);

        var links = sources.Sum(source => source.Links);
        _log.Write(
            LogLevel.Information,
            LogSource,
            $"Exported saves (folders {exports.Count}, files {exports.Sum(export => export.Files)}, links left out {links}).");
        return new SaveExportResult(exports, links);
    }

    // The user folder of each prefix that has one, with its entries, in the order of the prefixes' names. Of one
    // title, it is that of the prefix of its own.
    private List<Source> FindSources(TitleId? title, CancellationToken cancellationToken)
    {
        var own = title?.ToString();
        var prefixesFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Prefixes);
        var sources = new List<Source>();
        foreach (var name in _files.ListFolders(prefixesFolder).Where(name => own is null ? IsPrefixName(name) : name == own))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FindUserFolder(Path.Combine(prefixesFolder, name)) is { } folder)
            {
                var entries = _files.List(folder).Where(entry => !ValveCacheTable.IsUserData(entry.Path)).ToList();
                sources.Add(new Source(name, folder, entries));
            }
        }

        return sources;
    }

    // The user folder of a prefix, or null when it has none. Each folder on the way must be a folder
    // and no link, so that the export never leaves the prefix through one.
    private string? FindUserFolder(string prefixFolder)
    {
        var folder = prefixFolder;
        foreach (var name in UserFolder.Split('/'))
        {
            if (!_files.ListFolders(folder).Contains(name, StringComparer.Ordinal))
            {
                return null;
            }

            folder = Path.Combine(folder, name);
        }

        return folder;
    }

    // The name that an export folder takes: the wanted one, or the wanted one with the first number from
    // 2 on that no folder or file of the Saves folder has.
    private string UniqueName(string savesFolder, string wanted)
    {
        var name = wanted;
        for (var number = 2; Exists(Path.Combine(savesFolder, name)); number++)
        {
            name = wanted + "-" + number.ToString(CultureInfo.InvariantCulture);
        }

        return name;
    }

    private bool Exists(string path) => _files.DirectoryExists(path) || _files.FileExists(path);

    // A staging folder is always new. One that exists is what another run left, and copying into it
    // would mix that run's files into this export, so it is a failure and not a folder to reuse.
    private void CreateNewFolder(string folder)
    {
        if (Exists(folder))
        {
            throw new IOException("A staging folder exists already.");
        }

        _files.CreateDirectory(folder);
    }

    // Copies a user folder's folders and files into the staging folder, which comes before what it
    // holds in the order of the entries. A link is left out. Returns how many files and bytes it copied:
    // the bytes read, which differ from the listing's sizes for a file that changed since.
    private (int Files, long Bytes) Copy(Source source, string staging, Tally tally, CancellationToken cancellationToken)
    {
        CreateNewFolder(staging);
        var files = 0;
        var bytes = 0L;
        foreach (var entry in source.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = entry.Path.Replace('/', Path.DirectorySeparatorChar);
            if (entry.Kind == PrefixEntryKind.Directory)
            {
                _files.CreateDirectory(Path.Combine(staging, relative));
            }
            else if (entry.Kind == PrefixEntryKind.File)
            {
                var copied = _files.CopyFile(
                    Path.Combine(source.Folder, relative), Path.Combine(staging, relative), cancellationToken);
                files++;
                bytes += copied;
                tally.Add(copied);
            }
        }

        return (files, bytes);
    }

    // Everything in the staging folder is a copy that Paneport made, in a folder that it made, so what a
    // run that the system ended or whose delete failed left there can go. Nothing outside it is touched.
    private void SweepStaging(string stagingFolder)
    {
        var removed = 0;
        foreach (var name in _files.ListFolders(stagingFolder))
        {
            if (DeleteQuietly(Path.Combine(stagingFolder, name)))
            {
                removed++;
            }
        }

        if (removed > 0)
        {
            _log.Write(
                LogLevel.Information, LogSource, $"Removed staging folders that earlier exports left ({removed}).");
        }
    }

    // Deletes a staging folder when it can. One that stays does no harm: the next export sweeps it
    // again, and a run's staging folder is new, so what stays cannot mix into an export. This runs in
    // the handler of a failure too, where its own failure must not replace the first one.
    private bool DeleteQuietly(string folder)
    {
        try
        {
            _files.DeleteDirectoryTree(folder);
            return true;
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"A staging folder stays: {exception.GetType().Name}.");
            return false;
        }
    }

    // A prefix's user folder with what it holds.
    private sealed class Source(string name, string folder, IReadOnlyList<PrefixEntry> entries)
    {
        public string Name { get; } = name;

        public string Folder { get; } = folder;

        public IReadOnlyList<PrefixEntry> Entries { get; } = entries;

        public long Bytes { get; } = entries.Where(entry => entry.Kind == PrefixEntryKind.File).Sum(entry => entry.Length);

        public int Links { get; } = entries.Count(entry => entry.Kind == PrefixEntryKind.Symlink);
    }

    // Counts the bytes copied and reports them: when a megabyte or a number of files has passed since
    // the last report, and at the end, so that thousands of small files do not flood the UI thread.
    private sealed class Tally(long total, IProgress<SaveExportProgress>? progress)
    {
        private long _total = total;
        private long _copied;
        private long _reported;
        private int _files;

        public void Add(long bytes)
        {
            _copied += bytes;
            _files++;
            if (_copied - _reported >= ReportEveryBytes || _files >= ReportEveryFiles)
            {
                Report();
            }
        }

        public void Report()
        {
            _reported = _copied;
            _files = 0;
            progress?.Report(new SaveExportProgress(_copied, Math.Max(_total, _copied)));
        }

        // The last report: the listing's total was an estimate, so the whole is what was copied.
        public void Finish()
        {
            _total = _copied;
            Report();
        }
    }
}

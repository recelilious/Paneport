// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;

namespace Paneport.Core.Saves;

/// <summary>
/// Copies the user folder of each Wine prefix into its own new folder of <c>Documents/Saves/</c>, where
/// the Files app shows it (C-0004 section 4; docs/design/save-export.md). It only reads the prefixes:
/// nothing inside one changes, and no symbolic link is followed or copied.
/// </summary>
/// <remarks>
/// <para>
/// Each folder is named for its prefix and the time of the export, such as
/// <c>shared-20261217T083000Z</c>, with a number added when that name is taken. The copies are made
/// in staging folders of the Saves folder, whose names start with a dot, and renamed into place once
/// every copy is whole, so that an export that fails or is cancelled leaves no folder behind. It never replaces or deletes a
/// folder of an earlier export. The only folders that it deletes are staging folders: those of its
/// own failed run, and those that a run that the system ended left behind.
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

    private const string LogSource = nameof(SaveExporter);
    private const string StagingPrefix = ".staging-";
    private const long ReportEveryBytes = 1024 * 1024;
    private const int ReportEveryFiles = 64;

    private readonly string _containerRoot;
    private readonly IPrefixFiles _files;
    private readonly Func<string, long?> _freeBytes;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates the exporter for an app container.</summary>
    /// <param name="containerRoot">The app container's root folder.</param>
    /// <param name="files">The file operations.</param>
    /// <param name="freeBytes">The free space of the volume that holds a path, or null when unknown.</param>
    /// <param name="time">The clock, whose UTC time names the export's folders.</param>
    /// <param name="log">The log. No path or file name is written to it.</param>
    public SaveExporter(
        string containerRoot, IPrefixFiles files, Func<string, long?> freeBytes, TimeProvider time, ILog log)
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
    }

    /// <inheritdoc />
    public async Task<SaveExportResult> ExportAsync(
        IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Run(progress, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The exceptions of the file system can name a local path in their message, so the user and
            // the log get their type only.
            _log.Write(LogLevel.Error, LogSource, $"Exporting the saves failed with {exception.GetType().Name}.");
            throw new SaveExportException($"The saves could not be exported ({exception.GetType().Name}).", exception);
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

    private SaveExportResult Run(IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        var sources = FindSources(cancellationToken);
        if (sources.Count == 0)
        {
            _log.Write(LogLevel.Information, LogSource, "No prefix holds a user folder, so there is nothing to export.");
            return new SaveExportResult([], 0);
        }

        var total = sources.Sum(source => source.Bytes);
        if (_freeBytes(_containerRoot) is { } free && total + SpaceMargin > free)
        {
            _log.Write(LogLevel.Warning, LogSource, "The export needs more space than the device has free.");
            throw new SaveExportException("There is not enough free space to export the saves.");
        }

        var savesFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Saves);
        _files.CreateDirectory(savesFolder);
        DeleteStaging(savesFolder);

        var stamp = _time.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var tally = new Tally(total, progress);
        var staged = new List<(string Staging, string Final)>();
        var exports = new List<ExportedSaves>();
        try
        {
            foreach (var source in sources)
            {
                var name = UniqueName(savesFolder, $"{source.Name}-{stamp}");
                var staging = Path.Combine(savesFolder, StagingPrefix + name);
                staged.Add((staging, Path.Combine(savesFolder, name)));
                var files = Copy(source, staging, tally, cancellationToken);
                exports.Add(new ExportedSaves(source.Name, name, files, source.Bytes));
            }

            // The renames make the folders appear and take little time, so a cancel that comes after
            // the last file stops the export here, and none comes after this check.
            cancellationToken.ThrowIfCancellationRequested();
            tally.Report();
            foreach (var (staging, final) in staged)
            {
                _files.MoveDirectory(staging, final);
            }
        }
        catch
        {
            // A folder that was renamed is whole and stays; what is still staged goes.
            foreach (var (staging, _) in staged)
            {
                DeleteQuietly(staging);
            }

            throw;
        }

        var links = sources.Sum(source => source.Links);
        _log.Write(
            LogLevel.Information,
            LogSource,
            $"Exported saves (folders {exports.Count}, files {exports.Sum(export => export.Files)}, links left out {links}).");
        return new SaveExportResult(exports, links);
    }

    // The user folder of each prefix that has one, with its entries, in the order of the prefixes' names.
    private List<Source> FindSources(CancellationToken cancellationToken)
    {
        var prefixesFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Prefixes);
        var sources = new List<Source>();
        foreach (var name in _files.ListFolders(prefixesFolder).Where(IsPrefixName))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FindUserFolder(Path.Combine(prefixesFolder, name)) is { } folder)
            {
                sources.Add(new Source(name, folder, _files.List(folder)));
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

    // Copies a user folder's folders and files into the staging folder, which comes before what it
    // holds in the order of the entries. A link is left out. Returns how many files it copied.
    private int Copy(Source source, string staging, Tally tally, CancellationToken cancellationToken)
    {
        _files.CreateDirectory(staging);
        var files = 0;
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
                _files.CopyFile(Path.Combine(source.Folder, relative), Path.Combine(staging, relative));
                files++;
                tally.Add(entry.Length);
            }
        }

        return files;
    }

    // A staging folder holds only a copy, so one that a stopped export left behind can go.
    private void DeleteStaging(string savesFolder)
    {
        foreach (var name in _files.ListFolders(savesFolder).Where(name => name.StartsWith(StagingPrefix, StringComparison.Ordinal)))
        {
            DeleteQuietly(Path.Combine(savesFolder, name));
        }
    }

    private void DeleteQuietly(string folder)
    {
        try
        {
            _files.DeleteDirectoryTree(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"A staging folder stays: {exception.GetType().Name}.");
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
            progress?.Report(new SaveExportProgress(_copied, Math.Max(total, _copied)));
        }
    }
}

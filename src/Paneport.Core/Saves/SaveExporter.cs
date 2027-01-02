// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Texts;

namespace Paneport.Core.Saves;

/// <summary>
/// Copies the user folder of each Wine prefix, and what each title wrote into its own folder, into new
/// folders of <c>Documents/Saves/</c>, where the Files app shows them (C-0004 section 4;
/// docs/design/save-export.md). With a prefix's user folder go the registry entries of programs, as one
/// file that Windows can import, and what programs wrote in <c>C:\users\Public</c>, <c>C:\ProgramData</c>
/// and <c>C:\windows</c>, all without what came with the prefix. It only reads the prefixes and the
/// titles' folders: nothing inside one changes, and no symbolic link is followed or copied. What Valve's
/// client keeps that can hold a sign-in or names the account stays out (C-0007 section 3). What an install
/// or an update put aside from a title goes into a folder of its own inside the title's.
/// </summary>
/// <remarks>
/// <para>
/// Each folder is named for its prefix or its title and the time of the export, such as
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
    /// <summary>The free space that an export of everything leaves besides the copy.</summary>
    public const long SpaceMargin = 256L * 1024 * 1024;

    /// <summary>
    /// The free space that the export of one title leaves besides the copy. It is small, because a game is removed
    /// where the device is full, and its saves have to get out first.
    /// </summary>
    public const long TitleSpaceMargin = 16L * 1024 * 1024;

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

    // The folder, inside a title's, of what an install or an update put aside from it.
    private const string PutAsideFolderName = "kept";

    private const string LogSource = nameof(SaveExporter);
    private const long ReportEveryBytes = 1024 * 1024;
    private const int ReportEveryFiles = 64;

    // The most bytes of a title's name in the name of its folder, without the time.
    private const int MaxNameBytes = 200;

    // What Windows allows in no name.
    private const string BadNameCharacters = "\\/:*?\"<>|";

    private readonly string _containerRoot;
    private readonly IPrefixFiles _files;
    private readonly Func<string, long?> _freeBytes;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly Func<string> _newRunName;
    private readonly FileWorkGate? _work;
    private readonly IWrittenFiles? _written;
    private readonly ISteamLibrary? _downloads;
    private readonly ICopyHold? _copyHold;
    private readonly string? _templateFolder;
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
    /// <param name="downloads">The downloads, which are held while an export runs so that no update ends under it, or null where there are none.</param>
    /// <param name="copyHold">What keeps the device at work while an export runs, or null where it needs no such thing.</param>
    /// <param name="templateFolder">
    /// The template's folder in the bundle, with which an export tells what came with a prefix, or null where
    /// there is none: then nothing did.
    /// </param>
    public SaveExporter(
        string containerRoot,
        IPrefixFiles files,
        Func<string, long?> freeBytes,
        TimeProvider time,
        ILog log,
        Func<string>? newRunName = null,
        FileWorkGate? work = null,
        IWrittenFiles? written = null,
        ISteamLibrary? downloads = null,
        ICopyHold? copyHold = null,
        string? templateFolder = null)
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
        _downloads = downloads;
        _copyHold = copyHold;
        _templateFolder = templateFolder;
    }

    /// <inheritdoc />
    public async Task<SaveExportResult> ExportAsync(
        TitleId? title, IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The order matters. An export that waits for a removal must not hold the downloads, because the
            // removal of a Steam title waits for the download queue.
            using var reading = _work is null ? null : await _work.ReadAsync(cancellationToken).ConfigureAwait(false);
            using var awake = _copyHold?.Begin();

            // No update ends between the list and the last copy, or a file of Steam's new version could
            // count as one that a game wrote.
            var held = _downloads is null
                ? null
                : await _downloads.HoldAsync(DownloadTexts.WaitingForExport, cancellationToken).ConfigureAwait(false);
            try
            {
                return await Task.Run(() => RunAsync(title, progress, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                if (held is not null)
                {
                    await held.DisposeAsync().ConfigureAwait(false);
                }
            }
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

    private async Task<SaveExportResult> RunAsync(
        TitleId? title, IProgress<SaveExportProgress>? progress, CancellationToken cancellationToken)
    {
        // What earlier runs left in the caches folder goes first, so that the space it held counts as
        // free when the space is checked, and so that none of it can end up in this export.
        var stagingFolder = Path.Combine(StorageLayout.PathOf(_containerRoot, StorageLayout.Caches), StagingFolderName);
        SweepStaging(stagingFolder);

        // The prefixes first, then the titles whose folders hold something to copy.
        var extras = new PrefixExtras(_files, _templateFolder, _log);
        var sources = FindSources(title, extras, out var unread, cancellationToken);
        var written = _written is null
            ? []
            : await _written.ListWrittenAsync(title, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        sources.AddRange(written
            .GroupBy(game => game.Title)
            .Where(games => games.Any(game => game.Entries.Any(entry => entry.Kind == PrefixEntryKind.File)))
            .Select(games => new Source(
                games.First().Name,
                games.First().Folder,
                games.FirstOrDefault(game => !game.IsPutAside)?.Entries ?? [])
            {
                Title = games.Key,
                PutAside = [.. games.Where(game => game.IsPutAside
                    && game.Entries.Any(entry => entry.Kind == PrefixEntryKind.File))],
            }));
        IReadOnlyList<string> unknown =
            [.. written.Where(game => game.IsUnknown).Select(game => game.Name).Distinct(StringComparer.Ordinal)];
        var shareable = written.Where(game => game.IsUnknown).All(game => game.Title.Source == TitleSource.Local);
        var large = written.Sum(game => game.LargeFilesChanged);
        var left = string.Create(
            CultureInfo.InvariantCulture,
            $"titles not told apart {unknown.Count}, large files left out {large}, registry entries not read {unread}");
        if (sources.Count == 0)
        {
            _log.Write(LogLevel.Information, LogSource, $"There is nothing to export ({left}).");
            return new SaveExportResult([], 0)
            {
                UnknownTitles = unknown,
                UnknownCanBeShared = shareable,
                LargeFilesLeft = large,
                RegistryEntriesLeft = unread,
            };
        }

        var total = sources.Sum(source => source.Bytes);
        var margin = title is null ? SpaceMargin : TitleSpaceMargin;
        if (_freeBytes(_containerRoot) is { } free && total + margin > free)
        {
            _log.Write(LogLevel.Warning, LogSource, "The export needs more space than the device has free.");
            throw new SaveExportException(SaveTexts.NotEnoughSpace);
        }

        var savesFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Saves);
        _files.CreateDirectory(savesFolder);

        // The names that are taken, as Windows compares them. The device tells names apart by case alone.
        var taken = new HashSet<string>(
            _files.ListFolders(savesFolder).Select(PlaceRules.Key), StringComparer.Ordinal);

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
                var name = UniqueName(savesFolder, FolderNameOf(source, stamp), taken);
                var staging = Path.Combine(runFolder, name);
                staged.Add((staging, Path.Combine(savesFolder, name)));
                var (files, bytes) = Copy(source, staging, tally, cancellationToken);
                exports.Add(new ExportedSaves(source.Name, name, files, bytes) { IsTitleFolder = source.Title is not null });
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
            $"Exported saves (folders {exports.Count}, files {exports.Sum(export => export.Files)}, links left out {links}, {left}).");
        return new SaveExportResult(exports, links)
        {
            UnknownTitles = unknown,
            UnknownCanBeShared = shareable,
            LargeFilesLeft = large,
            RegistryEntriesLeft = unread,
        };
    }

    // The prefixes that have something to export, in the order of their names. Of everything, a prefix with a
    // user folder, even an empty one, or with something else that an export takes. Of one title, only the
    // prefix of its own, and only where something did not come with it: else the result would read as if the
    // title's saves were in it. unread is what could not be read of every prefix that was looked at.
    private List<Source> FindSources(
        TitleId? title, PrefixExtras extras, out int unread, CancellationToken cancellationToken)
    {
        var own = title?.ToString();
        var prefixesFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Prefixes);
        var sources = new List<Source>();
        unread = 0;
        foreach (var name in _files.ListFolders(prefixesFolder).Where(name => own is null ? IsPrefixName(name) : name == own))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var prefix = Path.Combine(prefixesFolder, name);
            var user = extras.FindFolder(prefix, UserFolder);
            List<PrefixEntry> entries = user is null
                ? []
                : [.. _files.List(user).Where(entry => !ValveCacheTable.IsUserData(entry.Path))];
            var extra = extras.Read(prefix, cancellationToken);
            unread += extra.Unread;
            var hasUserFolder = own is null
                ? user is not null
                : entries.Any(entry => entry.Kind == PrefixEntryKind.File
                    && PrefixSaveRules.CanBeKept(entry.Path)
                    && !extras.CameWithPrefix(prefix, entry with { Path = $"{UserFolder}/{entry.Path}" }));
            if (hasUserFolder || extra.Entries.Count > 0 || extra.Registry is not null)
            {
                // Without a user folder there are no entries, so nothing is read from the folder that is given.
                sources.Add(new Source(name, user ?? prefix, entries)
                {
                    Extra = extra,
                    DriveC = Path.Combine(prefix, "drive_c"),
                });
            }
        }

        return sources;
    }

    // The name of a source's folder before a number: a prefix's name and the time; a title's name in the
    // library made valid for Windows, or its identity where nothing of that name is left, and the time.
    private static string FolderNameOf(Source source, string stamp)
    {
        if (source.Title is not { } title)
        {
            return $"{source.Name}-{stamp}";
        }

        var name = AsFolderName(source.Name);
        return name.Length > 0 && InstallPath.IsFolderName($"{name}-{stamp}") ? $"{name}-{stamp}" : $"{title}-{stamp}";
    }

    // A name without what Windows allows in none, without spaces and dots at its ends, where a dot would
    // hide the folder in the Files app, and cut between two characters to the bytes that a name may take.
    private static string AsFolderName(string name)
    {
        var kept = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var character = name[i];
            if (char.IsHighSurrogate(character) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1]))
            {
                kept.Append(character).Append(name[++i]);
            }
            else if (!char.IsSurrogate(character) && !char.IsControl(character)
                && !BadNameCharacters.Contains(character, StringComparison.Ordinal))
            {
                kept.Append(character);
            }
        }

        var trimmed = kept.ToString().Trim(' ', '.');
        var length = 0;
        var bytes = 0;
        foreach (var rune in trimmed.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > MaxNameBytes)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
        }

        return trimmed[..length].Trim(' ', '.');
    }

    // The name that an export folder takes in the Saves folder, or drive_c and registry.reg in a staging folder:
    // the wanted one and its ending, or that with the first number from 2 on before the ending that no folder or
    // file of the folder has and that taken does not hold. Two titles can have one name, which Windows takes
    // for one name in any case of its letters.
    private string UniqueName(string folder, string wanted, HashSet<string> taken, string ending = "")
    {
        var name = wanted + ending;
        for (var number = 2; taken.Contains(PlaceRules.Key(name)) || Exists(Path.Combine(folder, name)); number++)
        {
            name = wanted + "-" + number.ToString(CultureInfo.InvariantCulture) + ending;
        }

        _ = taken.Add(PlaceRules.Key(name));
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

    // Copies a source into a new staging folder: its folders and files, and beside them what else it takes of
    // its prefix, drive_c and registry.reg, or what was put aside from its title, kept, each under another name
    // where the folder has that one.
    // Returns how many files and bytes it copied: the bytes read, which differ from the listing's sizes for a
    // file that changed since.
    private (int Files, long Bytes) Copy(Source source, string staging, Tally tally, CancellationToken cancellationToken)
    {
        CreateNewFolder(staging);
        var (files, bytes) = CopyEntries(source.Folder, source.Entries, staging, tally, cancellationToken);

        // The names at the top of the user folder or the title's folder, a link's too.
        var given = source.Entries.Where(entry => !entry.Path.Contains('/', StringComparison.Ordinal))
            .Select(entry => PlaceRules.Key(entry.Path))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var aside in source.PutAside)
        {
            var kept = Path.Combine(staging, UniqueName(staging, PutAsideFolderName, given));
            _files.CreateDirectory(kept);
            var (more, moreBytes) = CopyEntries(aside.Folder, aside.Entries, kept, tally, cancellationToken);
            files += more;
            bytes += moreBytes;
        }

        if (source.Extra is not { } extra)
        {
            return (files, bytes);
        }

        if (extra.Entries.Count > 0)
        {
            var driveC = Path.Combine(staging, UniqueName(staging, "drive_c", given));
            _files.CreateDirectory(driveC);
            var (more, moreBytes) = CopyEntries(source.DriveC, extra.Entries, driveC, tally, cancellationToken);
            files += more;
            bytes += moreBytes;
        }

        if (extra.Registry is { } registry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _files.WriteAllBytes(Path.Combine(staging, UniqueName(staging, "registry", given, ".reg")), registry);
            files++;
            bytes += registry.Length;
            tally.Add(registry.Length);
        }

        return (files, bytes);
    }

    // Copies folders and files of one folder into another. A folder comes before what it holds in the order of
    // the entries. A link is left out.
    private (int Files, long Bytes) CopyEntries(
        string from, IReadOnlyList<PrefixEntry> entries, string to, Tally tally, CancellationToken cancellationToken)
    {
        var files = 0;
        var bytes = 0L;
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = entry.Path.Replace('/', Path.DirectorySeparatorChar);
            if (entry.Kind == PrefixEntryKind.Directory)
            {
                _files.CreateDirectory(Path.Combine(to, relative));
            }
            else if (entry.Kind == PrefixEntryKind.File)
            {
                var copied = _files.CopyFile(Path.Combine(from, relative), Path.Combine(to, relative), cancellationToken);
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

    // A folder with what an export copies of it: a prefix's user folder and what else is taken of that
    // prefix, or a title's own folder.
    private sealed class Source(string name, string folder, IReadOnlyList<PrefixEntry> entries)
    {
        // The prefix's name, or the title's name in the library.
        public string Name { get; } = name;

        // The title whose folder this is, or null for a prefix.
        public TitleId? Title { get; init; }

        // The prefix's user folder, or the title's folder.
        public string Folder { get; } = folder;

        public IReadOnlyList<PrefixEntry> Entries { get; } = entries;

        // What else is taken of a prefix, and the drive C that its paths are relative to. Null for a title.
        public PrefixExtra? Extra { get; init; }

        public string DriveC { get; init; } = string.Empty;

        // What was put aside from the title, for each app that has something to copy there.
        public IReadOnlyList<WrittenFiles> PutAside { get; init; } = [];

        public long Bytes => All.Where(entry => entry.Kind == PrefixEntryKind.File).Sum(entry => entry.Length)
            + (Extra?.Registry?.Length ?? 0);

        public int Links => All.Count(entry => entry.Kind == PrefixEntryKind.Symlink);

        private IEnumerable<PrefixEntry> All =>
            Entries.Concat(PutAside.SelectMany(aside => aside.Entries)).Concat(Extra?.Entries ?? []);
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

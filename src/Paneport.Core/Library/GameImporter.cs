// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;

namespace Paneport.Core.Library;

/// <summary>
/// Brings a game that the user has as a folder of files into the library, classifies it, and removes
/// it again (stage M6.5; docs/design/session-flow.md section 2). It never changes a file of a game.
/// </summary>
/// <remarks>
/// <para>
/// A folder inside the app container is moved; one from elsewhere, or one that holds a link, is
/// copied into a staging folder of the library, which takes the game's place only once the copy and
/// its device entry are done, so that a cancelled or failed import leaves nothing behind. What an
/// import leaves when the app itself ends goes at the next start or look (<see cref="SweepAsync"/>).
/// A copy leaves links out: the classifier does not follow them, and Wine would.
/// </para>
/// <para>
/// Each game's files lie in the library folder under the title's identity, and its device entry holds
/// the computed classification with the SHA-256 of the main program. Everything here runs one
/// operation at a time, on worker threads.
/// </para>
/// </remarks>
public sealed partial class GameImporter : IDisposable
{
    /// <summary>The free space that an import leaves besides the copy.</summary>
    public const long SpaceMargin = 256L * 1024 * 1024;

    private const string LogSource = nameof(GameImporter);
    private static string FilesMissing => AddTexts.FilesMissing;
    private const string StagingPrefix = ".staging-";
    private const int BufferSize = 1024 * 1024;

    private readonly string _containerRoot;
    private readonly string _libraryFolder;
    private readonly string _prefixesFolder;
    private readonly StorageBootstrap _storage;
    private readonly CompatDatabase _compat;
    private readonly Func<string, long?> _freeBytes;
    private readonly ILog _log;
    private readonly ICopyHold? _copyHold;
    private readonly IOwnRateStore? _ownRates;
    private readonly ILastUsedStore? _lastUsed;
    private readonly ControlPresetStore? _presets;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TitleId? _removing;

    /// <summary>Creates the importer.</summary>
    /// <param name="containerRoot">The app container's root folder.</param>
    /// <param name="storage">The storage layout, whose library mark is renewed after an import.</param>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="freeBytes">The free space of the volume that holds a path, or null when unknown.</param>
    /// <param name="log">The log. No path or file name is written to it.</param>
    /// <param name="copyHold">Keeps the device at work while files are copied; null where it needs no such thing.</param>
    /// <param name="ownRates">Where the games' own rates are kept, which a removal forgets; null where none are.</param>
    /// <param name="lastUsed">Where the times of use are kept, which an import and a removal write; null where none are.</param>
    /// <param name="presets">Where the user's control presets are kept, of which a removal deletes the title's own; null where none are.</param>
    /// <param name="gameCheckFolder">
    /// The app's folder that holds the check program; null where the app brings none. It is also taken as null while
    /// the library has a folder under that program's identity, which is a title that the user added before.
    /// </param>
    public GameImporter(
        string containerRoot,
        StorageBootstrap storage,
        CompatDatabase compat,
        Func<string, long?> freeBytes,
        ILog log,
        ICopyHold? copyHold = null,
        IOwnRateStore? ownRates = null,
        ILastUsedStore? lastUsed = null,
        ControlPresetStore? presets = null,
        string? gameCheckFolder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerRoot);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(freeBytes);
        ArgumentNullException.ThrowIfNull(log);
        _containerRoot = Path.GetFullPath(containerRoot);
        _libraryFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Library);
        _prefixesFolder = StorageLayout.PathOf(_containerRoot, StorageLayout.Prefixes);
        _storage = storage;
        _compat = compat;
        _freeBytes = freeBytes;
        _log = log;
        _copyHold = copyHold;
        _ownRates = ownRates;
        _lastUsed = lastUsed;
        _presets = presets;

        // An app without the check program gave a program that the user added under its name that identity. Such a
        // title is the user's: it has a folder of that name in the library, which the check program never has.
        if (gameCheckFolder is not null && Directory.Exists(Path.Combine(_libraryFolder, GameCheck.Id.ToString())))
        {
            _log.Write(
                LogLevel.Information,
                LogSource,
                "A title that the user added has the check program's identity, so the app takes no check program.");
        }
        else
        {
            _gameCheckFolder = gameCheckFolder;
        }
    }

    /// <summary>Gets the folder that the user fills through the Files app.</summary>
    public string ImportFolder => StorageLayout.PathOf(_containerRoot, StorageLayout.Import);

    /// <summary>Gets the folder of a title's files, which may not exist.</summary>
    /// <param name="id">A local title's identity.</param>
    /// <returns>The folder's full path.</returns>
    public string InstallFolderOf(TitleId id)
    {
        CheckLocal(id);
        return IsGameCheck(id) ? _gameCheckFolder! : Path.Combine(_libraryFolder, id.ToString());
    }

    /// <summary>
    /// Gets whether a title has Windows files of its own on the phone. A start makes them, and a removal leaves
    /// them with the saves in them, unless the player asks for them to go too.
    /// </summary>
    /// <param name="id">The title, an added or a Steam one.</param>
    /// <returns>Whether their folder is there.</returns>
    public bool HasOwnWindowsFiles(TitleId id) =>
        Directory.Exists(Path.Combine(_prefixesFolder, PrefixNames.Of(id, PrefixMode.Isolated)));

    /// <summary>
    /// Gets whether control presets belong to a title alone. A removal of an added title deletes them, and that of
    /// a Steam title leaves them.
    /// </summary>
    /// <param name="id">The title, an added or a Steam one.</param>
    /// <returns>Whether there is one.</returns>
    public bool HasOwnControlPresets(TitleId id) => _presets?.HasAnyOf(id) == true;

    // The user's own control presets, which the pages of the presets work on, or null.
    internal ControlPresetStore? Presets => _presets;

    // Whether the title is a copy that has not taken its place: one that runs, or one that the next
    // sweep deletes with its entry.
    internal bool IsUnfinishedCopy(TitleId id) =>
        Directory.Exists(StagingFolderOf(id)) && !Directory.Exists(InstallFolderOf(id));

    /// <summary>Lists the folders in the Import folder, by name.</summary>
    /// <returns>The folders' full paths.</returns>
    public IReadOnlyList<string> ImportableFolders() =>
        Directory.Exists(ImportFolder)
            ? [.. new DirectoryInfo(ImportFolder).EnumerateDirectories()
                .Where(folder => (folder.Attributes & FileAttributes.ReparsePoint) == 0)
                .Where(folder => !folder.Name.StartsWith('.'))
                .Select(folder => folder.FullName)
                .Order(StringComparer.OrdinalIgnoreCase)]
            : [];

    /// <summary>
    /// Deletes what an import left behind when the app ended in the middle of it. The app does this at
    /// each start; an import that runs is waited for, and its files stay.
    /// </summary>
    /// <param name="cancellationToken">Cancels the sweep before it starts.</param>
    /// <returns>A task that completes once the leftovers are gone.</returns>
    /// <exception cref="ImportException">The library folder could not be read.</exception>
    public Task SweepAsync(CancellationToken cancellationToken) =>
        RunAsync(
            async () =>
            {
                await SweepCoreAsync().ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Looks at a folder that the user chose, without changing anything in it. What an interrupted
    /// import left in the library goes first, so that it takes no room from this one.
    /// </summary>
    /// <param name="sourceFolder">The folder's full path.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>What the import would do.</returns>
    /// <exception cref="ImportException">The folder cannot be imported; the message says why.</exception>
    public Task<ImportCandidate> InspectAsync(string sourceFolder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFolder);
        return RunAsync(
            () => InspectCoreAsync(Path.GetFullPath(sourceFolder), cancellationToken),
            cancellationToken);
    }

    /// <summary>Imports a folder as a title.</summary>
    /// <param name="candidate">What <see cref="InspectAsync"/> found.</param>
    /// <param name="program">The main program, one of the candidate's <see cref="ImportCandidate.Programs"/>.</param>
    /// <param name="name">The title's name.</param>
    /// <param name="progress">Receives the progress of a copy.</param>
    /// <param name="cancellationToken">Cancels the import, which then leaves nothing behind.</param>
    /// <returns>The new title's identity.</returns>
    /// <exception cref="ImportException">The import failed; the message says why.</exception>
    public Task<TitleId> ImportAsync(
        ImportCandidate candidate,
        string program,
        string name,
        IProgress<ImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(name);
        if (!candidate.Programs.Contains(program, StringComparer.Ordinal))
        {
            throw new ArgumentException("The program is not one of the candidate's.", nameof(program));
        }

        return RunAsync(
            async () =>
            {
                var id = await ImportCoreAsync(candidate, program, name.Trim(), progress, cancellationToken).ConfigureAwait(false);
                if (_lastUsed is not null)
                {
                    await _lastUsed.ArrivedAsync(id).ConfigureAwait(false);
                }

                return id;
            },
            cancellationToken);
    }

    /// <summary>Says whether a title is being removed now. Any thread.</summary>
    /// <param name="id">A local title's identity.</param>
    /// <returns>True from before its first file goes until <see cref="RemoveAsync"/> ends.</returns>
    public bool IsRemoving(TitleId id) => Volatile.Read(ref _removing) == id;

    /// <summary>
    /// Removes a title: its files, the control presets that belong to it alone, its device entry, the frame rate that
    /// it was found to hold and its times of use. The saves in its Windows files stay, so an import of the same title
    /// gets the same ones again (C-0008 section 5).
    /// </summary>
    /// <param name="id">A local title's identity.</param>
    /// <param name="cancellationToken">Cancels the removal before it starts.</param>
    /// <returns>A task that completes once the title is gone.</returns>
    /// <exception cref="ImportException">The files could not be removed.</exception>
    public Task RemoveAsync(TitleId id, CancellationToken cancellationToken) => TakeAwayAsync(id, null, cancellationToken);

    /// <summary>
    /// Removes a title as <see cref="RemoveAsync"/> does, and the Windows files that it has of its
    /// own. Nothing is then kept of it, so an import of the same program is that of one that was
    /// never here.
    /// </summary>
    /// <param name="id">A local title's identity.</param>
    /// <param name="deleteWindowsFiles">
    /// Deletes those files, before anything else of the title goes, and says whether it did. Where it
    /// did not, nothing changed and the title stays.
    /// </param>
    /// <param name="cancellationToken">Cancels the removal before it starts.</param>
    /// <returns>A task that completes once the title is gone.</returns>
    /// <exception cref="ImportException">The files could not be removed.</exception>
    public Task RemoveWithWindowsFilesAsync(
        TitleId id, Func<CancellationToken, Task<bool>> deleteWindowsFiles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(deleteWindowsFiles);
        return TakeAwayAsync(id, deleteWindowsFiles, cancellationToken);
    }

    /// <summary>
    /// Classifies a title's files again and writes the result to its device entry, as before each
    /// launch. The program's hash is taken anew, and a declaration of <c>ceg</c> stays only while
    /// the main program is the same file, whatever else the classification finds.
    /// </summary>
    /// <param name="id">A local title's identity.</param>
    /// <param name="cancellationToken">Cancels the classification.</param>
    /// <returns>What the classifier found.</returns>
    /// <exception cref="ImportException">The title's files or entry cannot be read.</exception>
    public Task<ClassificationResult> RefreshAsync(TitleId id, CancellationToken cancellationToken)
    {
        CheckLocal(id);
        return RunAsync(() => RefreshCoreAsync(id, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Lists the programs of a title's folder, as <see cref="ImportCandidate.Programs"/> does. It only
    /// reads, so it does not wait for an operation that runs.
    /// </summary>
    /// <param name="id">A local title's identity.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The programs, or none when the title has no files.</returns>
    /// <exception cref="ImportException">The files cannot be listed.</exception>
    public Task<IReadOnlyList<string>> ProgramsOfAsync(TitleId id, CancellationToken cancellationToken)
    {
        var folder = InstallFolderOf(id);
        return WorkAsync(
            () => Task.FromResult<IReadOnlyList<string>>(
                Directory.Exists(folder) ? ReadFolder(folder, cancellationToken).Programs : []),
            cancellationToken);
    }

    /// <summary>
    /// Makes another program of a title's folder its main program, for a user who chose the wrong one at
    /// the import. The files stay as they are. The program is classified and hashed, and a declaration
    /// of <c>ceg</c> goes, because it was given for the old program.
    /// </summary>
    /// <param name="id">A local title's identity.</param>
    /// <param name="program">One of <see cref="ProgramsOfAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the change, which then leaves the old program.</param>
    /// <returns>What the classifier found.</returns>
    /// <exception cref="ImportException">
    /// The title's files or entry cannot be read, or the program is not one of its files.
    /// </exception>
    public Task<ClassificationResult> ChangeProgramAsync(
        TitleId id, string program, CancellationToken cancellationToken)
    {
        CheckImported(id);
        ArgumentNullException.ThrowIfNull(program);
        return RunAsync(
            async () =>
            {
                var loaded = await _compat.Device.LoadAsync(id, cancellationToken).ConfigureAwait(false);
                var folder = InstallFolderOf(id);
                if (loaded.Entry is not { } old || !Directory.Exists(folder))
                {
                    throw new ImportException(FilesMissing);
                }

                // The list holds no path that leaves the folder and no link.
                if (!ReadFolder(folder, cancellationToken).Programs.Contains(program, StringComparer.Ordinal))
                {
                    throw new ImportException(AddTexts.NotAmongFiles);
                }

                return await ClassifyAsync(id, old, program, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
    }

    /// <summary>
    /// Records or takes back the user's declaration that a local title carries no Steam CEG (C-0007
    /// section 5), for the program as it is now. It opens nothing where a marker is set.
    /// </summary>
    /// <param name="id">A local title's identity.</param>
    /// <param name="declared">True to declare; false to take the declaration back.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>A task that completes once the entry is saved.</returns>
    /// <exception cref="ImportException">
    /// A marker is set, so the declaration is refused, or the entry cannot be read or written.
    /// </exception>
    public Task DeclareNoCegAsync(TitleId id, bool declared, CancellationToken cancellationToken) =>
        DeclareNoCegAsync(id, declared, program: null, cancellationToken);

    /// <summary>
    /// Records or takes back the declaration for the program that the user was shown. A declaration
    /// covers one main program, so it is refused when a change of the program came first.
    /// </summary>
    /// <param name="id">A local title's identity.</param>
    /// <param name="declared">True to declare; false to take the declaration back.</param>
    /// <param name="program">The main program that the user was shown, or null for the one of now.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>A task that completes once the entry is saved.</returns>
    /// <exception cref="ImportException">
    /// A marker is set or the title has another main program, so the declaration is refused, or the
    /// entry cannot be read or written.
    /// </exception>
    public Task DeclareNoCegAsync(TitleId id, bool declared, string? program, CancellationToken cancellationToken)
    {
        CheckImported(id);
        return RunAsync(
            async () =>
            {
                if (declared && program is not null)
                {
                    var loaded = await _compat.Device.LoadAsync(id, cancellationToken).ConfigureAwait(false);
                    if (loaded.Entry?.Executable?.Path is { } current && current != program)
                    {
                        throw new ImportException(AddTexts.ProgramChangedMeanwhile);
                    }
                }

                var found = await RefreshCoreAsync(id, cancellationToken).ConfigureAwait(false);
                if (declared && (found.Drm.SteamApi != false || found.Drm.SteamStub != false))
                {
                    throw new ImportException(AddTexts.SteamMarkerFound);
                }

                var ceg = declared ? CegStatus.No : CegStatus.Unknown;
                await _compat.Device.UpdateAsync(
                    id,
                    entry => entry is null ? null : entry with { Drm = found.Drm with { Ceg = ceg } },
                    cancellationToken).ConfigureAwait(false);
                _log.Write(
                    LogLevel.Information,
                    LogSource,
                    declared ? "The user declared a title free of CEG." : "The user took a CEG declaration back.");
                return true;
            },
            cancellationToken);
    }

    /// <summary>Releases the importer's lock.</summary>
    public void Dispose() => _gate.Dispose();

    // Makes a slug of C-0008 section 1 from a name: lowercase ASCII letters and digits, joined by
    // single hyphens, with the other characters as boundaries.
    internal static string SlugOf(string name)
    {
        var slug = new StringBuilder();
        var boundary = false;
        foreach (var character in name.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                if (boundary && slug.Length > 0)
                {
                    slug.Append('-');
                }

                boundary = false;
                slug.Append(char.ToLowerInvariant(character));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                boundary = true;
            }
        }

        var text = slug.Length > TitleId.MaxSlugLength ? slug.ToString(0, TitleId.MaxSlugLength) : slug.ToString();
        text = text.TrimEnd('-');
        return text.Length == 0 ? "game" : text;
    }

    private Task<bool> TakeAwayAsync(
        TitleId id, Func<CancellationToken, Task<bool>>? deleteWindowsFiles, CancellationToken cancellationToken)
    {
        CheckImported(id);
        return RunAsync(
            async () =>
            {
                Volatile.Write(ref _removing, id);
                try
                {
                    // The Windows files come first: where they cannot go, the title stays as it is.
                    if (deleteWindowsFiles is not null && !await deleteWindowsFiles(cancellationToken).ConfigureAwait(false))
                    {
                        throw new ImportException(TitleTexts.RemovalFailed);
                    }

                    return await RemoveCoreAsync(id, forget: deleteWindowsFiles is not null, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    Volatile.Write(ref _removing, null);
                }
            },
            cancellationToken);
    }

    private async Task<bool> RemoveCoreAsync(TitleId id, bool forget, CancellationToken cancellationToken)
    {
        // The files go first: a removal that stops in between leaves a title that shows as
        // not installed, which can be removed again.
        var folder = InstallFolderOf(id);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        // Before the entry goes, so that a removal that stops in between forgets nothing of the
        // saves. Where the title's own Windows files went, now or in a removal that stopped after
        // them, there are none to find again.
        if (_lastUsed is not null)
        {
            var prefix = await PrefixItRanInAsync(id, _lastUsed).ConfigureAwait(false);
            await (forget || (prefix == PrefixMode.Isolated && !HasOwnWindowsFiles(id))
                ? _lastUsed.ForgetAsync([id])
                : _lastUsed.RemovedAsync(id, prefix)).ConfigureAwait(false);
        }

        // Before the entry as well: without an entry the title is gone from the library, and what is left here could
        // not be removed again.
        if (_presets is not null)
        {
            await _presets.DeleteAllOfAsync(id, cancellationToken).ConfigureAwait(false);
        }

        await _compat.Device.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        if (_ownRates is not null)
        {
            await _ownRates.RemoveAsync(id, cancellationToken).ConfigureAwait(false);
        }

        _log.Write(LogLevel.Information, LogSource, "Removed an imported title.");
        return true;
    }

    // Runs one operation at a time.
    private async Task<T> RunAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await WorkAsync(operation, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Runs an operation on a worker thread, and turns the exceptions of the file system, whose messages
    // can hold local paths, into an ImportException that names only their type.
    private async Task<T> WorkAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(operation, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Error, LogSource, $"A file operation failed with {exception.GetType().Name}.");
            throw new ImportException(AddTexts.ReadWriteFailed(exception.GetType().Name), exception);
        }
    }

    private async Task<ImportCandidate> InspectCoreAsync(string source, CancellationToken cancellationToken)
    {
        // First, so that a look that is refused below sweeps too.
        await SweepCoreAsync().ConfigureAwait(false);
        if (!Directory.Exists(source))
        {
            throw new ImportException(AddTexts.FolderGone);
        }

        var inside = IsBelow(source, _containerRoot);
        var documents = Path.Combine(_containerRoot, "Documents");
        if (IsBelow(_containerRoot, source) || SamePath(source, _containerRoot)
            || (inside && (!IsBelow(source, documents) || SamePath(source, ImportFolder))))
        {
            throw new ImportException(AddTexts.ChooseOneGame);
        }

        var (programs, total) = ReadFolder(source, cancellationToken);
        if (programs.Count == 0)
        {
            throw new ImportException(AddTexts.NoProgramInFolder);
        }

        var match = await MatchAsync(source, programs, cancellationToken).ConfigureAwait(false);
        var name = match?.Name ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
        var moves = inside && !HoldsLink(source, cancellationToken);
        return new ImportCandidate(source, name, programs, total, _freeBytes(_containerRoot), moves, match);
    }

    // The .exe files of a folder, relative with forward slashes and the shallowest first, and the size of
    // all its files.
    private static (List<string> Programs, long TotalBytes) ReadFolder(string folder, CancellationToken cancellationToken)
    {
        var programs = new List<string>();
        long total = 0;
        foreach (var file in FilesOf(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            total += file.Length;
            var relative = Relative(folder, file.FullName);
            if (file.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && TitleEntryRules.IsRelativePath(relative))
            {
                programs.Add(relative);
            }
        }

        programs.Sort((left, right) =>
        {
            var depth = left.Count(character => character == '/').CompareTo(right.Count(character => character == '/'));
            return depth != 0 ? depth : StringComparer.OrdinalIgnoreCase.Compare(left, right);
        });
        return (programs, total);
    }

    // The reviewed local title whose exeSha256 values list one of the folder's programs.
    private async Task<ReviewedMatch?> MatchAsync(
        string source, IReadOnlyList<string> programs, CancellationToken cancellationToken)
    {
        var reviewed = (await _compat.Bundled.LoadAllAsync(cancellationToken).ConfigureAwait(false))
            .Select(file => file.Result.Entry)
            .Where(entry => entry?.Id.ExeSha256 is { Count: > 0 } && entry.Id.SteamAppId is null)
            .Select(entry => entry!)
            .ToList();
        if (reviewed.Count == 0)
        {
            return null;
        }

        var found = new List<(TitleEntry Entry, string Program)>();
        foreach (var program in programs)
        {
            var hash = await HashAsync(Path.Combine(source, program), cancellationToken).ConfigureAwait(false);
            found.AddRange(reviewed.Where(entry => entry.Id.ExeSha256!.Contains(hash)).Select(entry => (entry, program)));
        }

        if (found.Count == 0)
        {
            return null;
        }

        // The entry's own program wins over another file with a listed hash.
        var best = found.FirstOrDefault(pair => pair.Entry.Executable?.Path == pair.Program);
        var (matched, path) = best.Entry is null ? found[0] : best;
        return new ReviewedMatch(matched.Id.ToTitleId(), matched.Name, path);
    }

    private async Task<TitleId> ImportCoreAsync(
        ImportCandidate candidate,
        string program,
        string name,
        IProgress<ImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (name.Length == 0)
        {
            throw new ImportException(AddTexts.NameNeeded);
        }

        if (candidate.LacksSpace)
        {
            throw new ImportException(AddTexts.NotEnoughSpaceToCopy);
        }

        var id = await ChooseIdAsync(candidate, program, name, cancellationToken).ConfigureAwait(false);
        var target = InstallFolderOf(id);
        var staging = StagingFolderOf(id);
        Directory.CreateDirectory(_libraryFolder);
        await SweepCoreAsync().ConfigureAwait(false);
        var saved = false;
        IDisposable? hold = null;
        try
        {
            var folder = candidate.SourceFolder;
            if (!candidate.Moves || HoldsLink(folder, cancellationToken))
            {
                // Held until the copy has its place in the library, or is deleted again.
                hold = _copyHold?.Begin();
                await CopyAsync(candidate, staging, progress, cancellationToken).ConfigureAwait(false);
                folder = staging;
            }

            // The files are classified where they are before a move, so that a failure moves nothing.
            var classified = FolderClassifier.Classify(folder, program, cancellationToken);
            var hash = await HashAsync(Path.Combine(folder, program), cancellationToken).ConfigureAwait(false);
            var entry = new TitleEntry
            {
                Id = new TitleEntryId { Slug = id.Slug!, ExeSha256 = [hash] },
                Name = name,
                Executable = new ExecutableSpec { Path = program },
                Architecture = ArchitectureOf(classified.Machine),
                Drm = classified.Drm,
                Prefix = await KeptPrefixOfAsync(id).ConfigureAwait(false),
            };
            cancellationToken.ThrowIfCancellationRequested();

            // The entry comes first: a move that stops in between leaves the user's files where they
            // were and a title that shows as not installed.
            await _compat.Device.SaveAsync(entry, cancellationToken).ConfigureAwait(false);
            saved = true;
            Directory.Move(folder, target);
            _storage.MarkAgain(StorageLayout.Library);
            Report(classified);
            return id;
        }
        catch
        {
            if (saved)
            {
                await _compat.Device.DeleteAsync(id, CancellationToken.None).ConfigureAwait(false);
            }

            await SweepCoreAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            hold?.Dispose();
        }
    }

    // The Windows files in which a title ran that was removed before, or null for a title that never was here.
    private async Task<PrefixMode?> KeptPrefixOfAsync(TitleId id)
    {
        if (_lastUsed is not null)
        {
            await _lastUsed.LoadAsync(CancellationToken.None).ConfigureAwait(false);
            if (_lastUsed.Snapshot.GetValueOrDefault(id).Prefix is { } kept)
            {
                return kept;
            }
        }

        return HasOwnWindowsFiles(id) ? PrefixMode.Isolated : null;
    }

    // The Windows files in which a title ran, or null where it never did. Where nothing can say that, because its
    // entry or the times of use are damaged, it counts as one that ran.
    private async Task<PrefixMode?> PrefixItRanInAsync(TitleId id, ILastUsedStore lastUsed)
    {
        TitleEntryResult? device = null;
        try
        {
            device = await _compat.Device.LoadAsync(id, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The removal is the way out of a damaged entry, so it goes on.
        }

        if (device?.Entry?.Prefix is { } noted)
        {
            return noted;
        }

        if (HasOwnWindowsFiles(id))
        {
            return PrefixMode.Isolated;
        }

        await lastUsed.LoadAsync(CancellationToken.None).ConfigureAwait(false);
        var neverRan = device is { Status: not TitleEntryStatus.Rejected }
            && !lastUsed.ReadFailed && lastUsed.Snapshot.GetValueOrDefault(id).Played is null;
        return neverRan ? null : PrefixMode.Shared;
    }

    private async Task<ClassificationResult> RefreshCoreAsync(TitleId id, CancellationToken cancellationToken)
    {
        var loaded = await _compat.Device.LoadAsync(id, cancellationToken).ConfigureAwait(false);
        var folder = InstallFolderOf(id);
        if (loaded.Entry is not { Executable.Path: { } program } old || !Directory.Exists(folder)
            || !File.Exists(Path.Combine(folder, program)))
        {
            throw new ImportException(FilesMissing);
        }

        return await ClassifyAsync(id, old, program, cancellationToken).ConfigureAwait(false);
    }

    // Classifies the title's files with this main program and records both. A declaration of ceg stays
    // only when the program is the one that the old entry names, and unchanged.
    private async Task<ClassificationResult> ClassifyAsync(
        TitleId id, TitleEntry old, string program, CancellationToken cancellationToken)
    {
        var folder = InstallFolderOf(id);
        var classified = FolderClassifier.Classify(folder, program, cancellationToken);
        var hash = await HashAsync(Path.Combine(folder, program), cancellationToken).ConfigureAwait(false);
        var same = old.Executable?.Path == program && old.Id.ExeSha256 is { Count: 1 } hashes && hashes[0] == hash;
        var declared = same && old.Drm?.Ceg == CegStatus.No;
        var drm = classified.Drm with { Ceg = declared ? CegStatus.No : CegStatus.Unknown };
        await _compat.Device.UpdateAsync(
            id,
            entry => entry is null
                ? null
                : entry with
                {
                    Id = entry.Id with { ExeSha256 = [hash] },

                    // Arguments and a working directory belong to the program that they were set for.
                    Executable = entry.Executable?.Path == program
                        ? entry.Executable
                        : new ExecutableSpec { Path = program },
                    Architecture = ArchitectureOf(classified.Machine),
                    Drm = drm,
                },
            cancellationToken).ConfigureAwait(false);
        Report(classified);
        return classified;
    }

    // The reviewed entry's identity when its program is chosen; otherwise a slug from the name that
    // no reviewed entry, device entry or folder has.
    private async Task<TitleId> ChooseIdAsync(
        ImportCandidate candidate, string program, string name, CancellationToken cancellationToken)
    {
        if (candidate.Match is { } match && match.Program == program)
        {
            if (await IsTakenAsync(match.Id, bundled: false, cancellationToken).ConfigureAwait(false))
            {
                throw new ImportException(AddTexts.AlreadyInLibrary);
            }

            return match.Id;
        }

        var slug = SlugOf(name);
        for (var number = 1; ; number++)
        {
            var suffix = number == 1 ? string.Empty : "-" + number.ToString(CultureInfo.InvariantCulture);
            var stem = slug.Length + suffix.Length > TitleId.MaxSlugLength
                ? slug[..(TitleId.MaxSlugLength - suffix.Length)].TrimEnd('-')
                : slug;
            var id = TitleId.Local(stem + suffix);
            if (!await IsTakenAsync(id, bundled: true, cancellationToken).ConfigureAwait(false))
            {
                return id;
            }
        }
    }

    private async Task<bool> IsTakenAsync(TitleId id, bool bundled, CancellationToken cancellationToken)
    {
        if (IsGameCheck(id) || Directory.Exists(InstallFolderOf(id)))
        {
            return true;
        }

        var device = await _compat.Device.LoadAsync(id, cancellationToken).ConfigureAwait(false);
        if (device.Status != TitleEntryStatus.Missing)
        {
            return true;
        }

        return bundled
            && (await _compat.Bundled.LoadAsync(id, cancellationToken).ConfigureAwait(false)).Status
                != TitleEntryStatus.Missing;
    }

    // A staging folder holds only a copy, so one that a stopped import left behind can go. When the
    // app ended after the title's entry was saved and before the copy took its place, the entry names
    // a game without files, and it goes first, so that a sweep that stops in between is done again.
    private async Task SweepCoreAsync()
    {
        if (!Directory.Exists(_libraryFolder))
        {
            return;
        }

        foreach (var folder in Directory.EnumerateDirectories(_libraryFolder, StagingPrefix + "*").ToList())
        {
            try
            {
                if (TitleId.TryParse(Path.GetFileName(folder)[StagingPrefix.Length..], out var id)
                    && id.Source == TitleSource.Local && !Directory.Exists(InstallFolderOf(id)))
                {
                    await _compat.Device.DeleteAsync(id, CancellationToken.None).ConfigureAwait(false);
                }

                Directory.Delete(folder, recursive: true);
                _log.Write(LogLevel.Information, LogSource, "Deleted the copy of an import that did not finish.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.Write(LogLevel.Warning, LogSource, $"A staging folder stays: {exception.GetType().Name}.");
            }
        }
    }

    private static async Task CopyAsync(
        ImportCandidate candidate,
        string staging,
        IProgress<ImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        long copied = 0;
        Directory.CreateDirectory(staging);
        foreach (var file in FilesOf(candidate.SourceFolder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = Path.Combine(staging, Relative(candidate.SourceFolder, file.FullName));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            await using (source.ConfigureAwait(false))
            {
                var destination = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await using (destination.ConfigureAwait(false))
                {
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        copied += read;
                        progress?.Report(new ImportProgress(copied, Math.Max(candidate.TotalBytes, copied)));
                    }
                }
            }
        }
    }

    // Whether the folder is a link or holds one anywhere, so that a move would bring it into the
    // library. No link is followed.
    private static bool HoldsLink(string folder, CancellationToken cancellationToken)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(folder));
        var everything = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
        if (IsLink(pending.Peek()))
        {
            return true;
        }

        while (pending.TryPop(out var directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var entry in directory.EnumerateFileSystemInfos("*", everything))
            {
                if (IsLink(entry))
                {
                    return true;
                }

                if (entry is DirectoryInfo child)
                {
                    pending.Push(child);
                }
            }
        }

        return false;
    }

    private static bool IsLink(FileSystemInfo entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;

    // The files of a folder. Links are left out: what they point at is not part of the game.
    private static IEnumerable<FileInfo> FilesOf(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false,
        });

    private static async Task<string> HashAsync(string file, CancellationToken cancellationToken)
    {
        var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using (stream.ConfigureAwait(false))
        {
            return Convert.ToHexStringLower(
                await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }
    }

    private void Report(ClassificationResult classified) =>
        _log.Write(
            LogLevel.Information,
            LogSource,
            "Classified a title: "
            + (classified.Findings.Count == 0
                ? "no marker."
                : string.Join(", ", classified.Findings.Select(finding => finding.Reason).Distinct()) + "."));

    private static TitleArchitecture? ArchitectureOf(PeMachine? machine) => machine switch
    {
        PeMachine.Amd64 => TitleArchitecture.X64,
        PeMachine.I386 => TitleArchitecture.X86,
        _ => null,
    };

    private static string Relative(string folder, string file) =>
        Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');

    private string StagingFolderOf(TitleId id) => Path.Combine(_libraryFolder, StagingPrefix + id);

    private static bool SamePath(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), StringComparison.Ordinal);

    private static bool IsBelow(string path, string folder) =>
        Path.TrimEndingDirectorySeparator(path).StartsWith(
            Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static void CheckLocal(TitleId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (id.Source != TitleSource.Local)
        {
            throw new ArgumentException("Only a local title is imported.", nameof(id));
        }
    }
}

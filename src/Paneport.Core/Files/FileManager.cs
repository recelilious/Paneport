// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Texts;

namespace Paneport.Core.Files;

/// <summary>
/// The rules of the file manager and its work on files (C-0004 section 4, "File manager";
/// docs/design/file-manager.md). It shows the places only, follows no link and creates none.
/// </summary>
public sealed partial class FileManager : IDisposable, IWrittenFiles
{
    private const string LogSource = nameof(FileManager);
    private const string DriveFolder = "drive_c";

    // In front of the identity of a drive C's place, which is followed by the prefix's name.
    private const string DriveId = "drive/";

    private readonly FileManagerOptions _options;
    private readonly string _container;
    private readonly LibraryFolders _library;
    private readonly IFileSystem _manifestFiles = new PhysicalFileSystem();
    private readonly InstalledTitles _installed;
    private readonly IFileOps _files;

    /// <summary>Creates the file manager.</summary>
    /// <param name="options">What it needs.</param>
    public FileManager(FileManagerOptions options)
        : this(options, new PhysicalFileOps())
    {
    }

    internal FileManager(FileManagerOptions options, IFileOps files)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _files = files;
        _container = Path.GetFullPath(options.ContainerRoot);
        _library = new LibraryFolders(
            StorageLayout.PathOf(_container, StorageLayout.Library),
            StorageLayout.PathOf(_container, StorageLayout.Downloads));

        // The store's log lines carry app ids, which name titles, so it gets a log that drops them.
        _installed = new InstalledTitles(_library, _manifestFiles, new SilentLog());
        _runs = new FileRuns(_container, RunsFolder, _files, options.Log);
        _recovery = new Lazy<Task>(() => Task.Run(Recover));
        _gate = options.Gate ?? new FileWorkGate();
        _gate.Follow(RecoverAsync);
    }

    /// <summary>Says whether a Windows session starts or runs, so that nothing is changed.</summary>
    /// <param name="phase">The phase of the launch flow.</param>
    /// <param name="holder">Who has the one session of this launch of the app (<see cref="LaunchSession.Holder"/>).</param>
    /// <returns>
    /// True while a game starts, runs or stops. Another holder's session counts from its preparation on, and
    /// until the app closes, because nothing says when its programs have ended.
    /// </returns>
    public static bool IsSession(GameLaunchPhase phase, SessionUser? holder) =>
        IsSessionPhase(phase) || holder is SessionUser.FirstTry or SessionUser.Console;

    /// <summary>Says whether a launch in this phase holds a game session, so that nothing is changed.</summary>
    /// <param name="phase">The launch's phase.</param>
    /// <returns>True while a session starts, runs or stops.</returns>
    public static bool IsSessionPhase(GameLaunchPhase phase) => phase is GameLaunchPhase.Checking
        or GameLaunchPhase.Preparing or GameLaunchPhase.Starting or GameLaunchPhase.Launching
        or GameLaunchPhase.Running or GameLaunchPhase.Stopping;

    /// <summary>Lists the places, in their order. A place whose folder is not there is left out.</summary>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The titles by name, then each drive C, then Imported and Exported.</returns>
    public Task<IReadOnlyList<FilePlace>> PlacesAsync(CancellationToken cancellationToken) =>
        LookAsync("Listing the places", () => ReadPlacesAsync(cancellationToken), cancellationToken);

    /// <summary>Lists a folder.</summary>
    /// <param name="location">The folder.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>Its entries, without links and without Valve's folders.</returns>
    /// <exception cref="IOException">The folder is not there or cannot be read. Its message names no path.</exception>
    public Task<FileListing> ListAsync(FileLocation location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(location);
        return LookAsync("Listing a folder", () => ListCoreAsync(location, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Gives the place of <c>Documents/Import/</c>, and makes its folder when it is not there.
    /// </summary>
    /// <param name="cancellationToken">Cancels it.</param>
    /// <returns>The place, or null when the folder cannot be there, such as for a file of that name.</returns>
    public Task<FilePlace?> ImportedAsync(CancellationToken cancellationToken) =>
        LookAsync(
            "Making a place",
            async () =>
            {
                var root = StorageLayout.PathOf(_container, StorageLayout.Import);
                if (!Directory.Exists(root) && !File.Exists(root) && IsOwnFolder(Path.GetDirectoryName(root)!))
                {
                    _files.CreateDirectory(root);
                }

                var places = await ReadPlacesAsync(cancellationToken).ConfigureAwait(false);
                return places.FirstOrDefault(place => place.Kind == FilePlaceKind.Imported);
            },
            cancellationToken);

    /// <summary>Gives the full path of a file, to show it. A folder has none.</summary>
    /// <param name="location">The file.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>The path.</returns>
    /// <exception cref="IOException">The file is not there. Its message names no path.</exception>
    public Task<string> PathOfAsync(FileLocation location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(location);
        return LookAsync(
            "Finding a file",
            async () =>
            {
                var places = await ReadPlacesAsync(cancellationToken).ConfigureAwait(false);
                var found = await FindAsync(places, location, cancellationToken).ConfigureAwait(false);
                return found.Entry.IsFolder
                    ? throw new FileRefusedException(FileProblem.NotThere)
                    : found.Entry.FullPath;
            },
            cancellationToken);
    }

    /// <summary>Gives the name that a new folder would get in a folder: the first that is free.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>The name.</returns>
    /// <exception cref="IOException">The folder is not there. Its message names no path.</exception>
    public Task<string> NewFolderNameAsync(FileLocation folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return LookAsync(
            "Looking at a folder",
            async () =>
            {
                var places = await ReadPlacesAsync(cancellationToken).ConfigureAwait(false);
                var found = await FindAsync(places, folder, cancellationToken).ConfigureAwait(false);
                return AllowedFreeName(FileTexts.NewFolder, isFolder: true, NamesIn(found.Entry.FullPath));
            },
            cancellationToken);
    }

    // Looks at the files on a worker thread, once what an ended run left is put right. A failure gives the
    // sentence for the user, and the log gets the type.
    private Task<T> LookAsync<T>(string what, Func<Task<T>> look, CancellationToken cancellationToken) =>
        Task.Run(
            async () =>
            {
                try
                {
                    await RecoverAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                    return await look().ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _options.Log.Write(LogLevel.Warning, LogSource, $"{what} failed with {exception.GetType().Name}.");
                    throw new IOException(Refusal(exception).Text);
                }
            },
            cancellationToken);

    // A refusal for whatever stopped a work: an exception's message can hold a path, so only its type.
    private static FileRefusal Refusal(Exception exception) => exception is FileRefusedException refused
        ? refused.Refusal
        : new FileRefusal(FileProblem.Failed, ErrorType: exception.GetType().Name);

    private static FileItemKind KindOf(string name, bool isFolder)
    {
        if (isFolder)
        {
            return FileItemKind.Folder;
        }

        return Path.GetExtension(name).ToUpperInvariant() switch
        {
            ".EXE" or ".MSI" or ".BAT" or ".CMD" or ".COM" => FileItemKind.Program,
            ".ZIP" or ".7Z" or ".RAR" => FileItemKind.Archive,
            ".PNG" or ".JPG" or ".JPEG" or ".BMP" or ".GIF" or ".WEBP" or ".TGA" => FileItemKind.Picture,
            ".TXT" or ".INI" or ".CFG" or ".LOG" or ".JSON" or ".XML" or ".MD" or ".REG" => FileItemKind.Text,
            _ => FileItemKind.Other,
        };
    }

    private static bool IsPrefixName(string name) =>
        name.Length > 0 && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private bool IsInTheLibrary(string path) => path.StartsWith(
        StorageLayout.PathOf(_container, StorageLayout.Library) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    // Whether each folder from the container down to this one is a folder and no link.
    private bool IsOwnFolder(string path)
    {
        var relative = Path.GetRelativePath(_container, path).Replace(Path.DirectorySeparatorChar, '/');
        return Directory.Exists(path) && !SafeTree.RunsThroughLink(_container, relative, includeLast: true);
    }

    private Task<IReadOnlyList<FilePlace>> ReadPlacesAsync(CancellationToken cancellationToken) =>
        ReadPlacesAsync(null, cancellationToken);

    // unreadable receives the app of each app manifest that cannot be read, which has no place.
    private async Task<IReadOnlyList<FilePlace>> ReadPlacesAsync(
        ICollection<uint>? unreadable, CancellationToken cancellationToken)
    {
        var titles = new List<FilePlace>();
        var titleNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var steam = IsOwnFolder(_library.SteamApps)
            ? await _installed.LoadAllAsync(unreadable, cancellationToken).ConfigureAwait(false)
            : [];

        // Two app manifests can name one folder, which is then one place with the files of both.
        foreach (var group in steam.Where(manifest => InstallPath.IsFolderName(manifest.InstallFolder))
            .GroupBy(manifest => PlaceRules.Key(manifest.InstallFolder), StringComparer.Ordinal))
        {
            var first = group.First();
            var name = string.IsNullOrWhiteSpace(first.Name) ? LibraryTexts.UnnamedApp(first.AppId) : first.Name;
            foreach (var manifest in group)
            {
                titleNames[TitleId.Steam(manifest.AppId).ToString()] = name;
            }

            var root = _library.InstallFolderOf(first.InstallFolder);
            if (IsOwnFolder(root))
            {
                titles.Add(new FilePlace(
                    FilePlaceKind.SteamTitle, "steam/" + group.Key, name, root, [.. group.Select(manifest => manifest.AppId)]));
            }
        }

        foreach (var title in await _options.AddedTitles.GetTitlesAsync(cancellationToken).ConfigureAwait(false))
        {
            if (title.Id.Source != TitleSource.Local)
            {
                continue;
            }

            titleNames[title.Id.ToString()] = title.Name;

            // A title that the app brings has its files in the app, where the player has nothing to change.
            var root = Path.GetFullPath(_options.AddedFolderOf(title.Id));
            if (IsInTheLibrary(root) && IsOwnFolder(root))
            {
                titles.Add(new FilePlace(FilePlaceKind.AddedTitle, "added/" + title.Id, title.Name, root, []) { Title = title.Id });
            }
        }

        var places = new List<FilePlace>(titles.OrderBy(place => place.Name, StringComparer.OrdinalIgnoreCase));
        var prefixes = StorageLayout.PathOf(_container, StorageLayout.Prefixes);
        if (IsOwnFolder(prefixes))
        {
            foreach (var entry in DiskEntry.Read(prefixes)
                .Where(entry => entry is { IsFolder: true, IsLink: false } && IsPrefixName(entry.Name))
                .OrderByDescending(entry => entry.Name == PrefixNames.Shared))
            {
                var root = Path.Combine(entry.FullPath, DriveFolder);
                if (IsOwnFolder(root))
                {
                    var name = entry.Name == PrefixNames.Shared
                        ? FileTexts.DriveC
                        : FileTexts.DriveCOf(titleNames.GetValueOrDefault(entry.Name, entry.Name));
                    places.Add(new FilePlace(FilePlaceKind.DriveC, DriveId + entry.Name, name, root, []));
                }
            }
        }

        foreach (var (kind, folder, name) in new[]
        {
            (FilePlaceKind.Imported, StorageLayout.Import, FileTexts.Imported),
            (FilePlaceKind.Exported, StorageLayout.Saves, FileTexts.Exported),
        })
        {
            var root = StorageLayout.PathOf(_container, folder);
            if (IsOwnFolder(root))
            {
                places.Add(new FilePlace(kind, folder.RelativePath, name, root, []));
            }
        }

        return places;
    }

    // Whether the title of the place is being installed, updated, checked or removed. A Steam title
    // has a download then, also a paused or a failed one and one that the library has not read yet
    // at the app's start, or the mark of a removal that runs or did not finish. The drive C of a
    // title's own Windows files is at work while they are deleted with the title.
    private bool IsBusy(FilePlace place) =>
        (place.Title is { } title && _options.IsBeingRemoved?.Invoke(title) == true)
        || (place.Kind == FilePlaceKind.DriveC && TitleId.TryParse(place.Id[DriveId.Length..], out var owner)
            && _options.IsDriveBeingDeleted?.Invoke(owner) == true)
        || place.AppIds.Any(appId => HasDownload(appId) || IsMarkedForRemoval(appId));

    private bool HasDownload(uint appId) =>
        _options.SteamLibrary?.State.Downloads.Any(download => download.AppId == appId) == true
        || File.Exists(Path.Combine(_library.DownloadOf(appId), DownloadFolder.RecordName));

    private bool IsMarkedForRemoval(uint appId) => File.Exists(_library.RemovalMarkOf(appId));

    // The title of the place whose page settles why nothing can be changed. A removal takes the download along.
    private uint? DownloadingIn(FilePlace place) => place.AppIds.Any(IsMarkedForRemoval)
        ? null
        : place.AppIds.Where(HasDownload).Select(static appId => (uint?)appId).FirstOrDefault();

    private FileRefusal? Unchangeable(FilePlace place)
    {
        if (_options.GameRuns())
        {
            return new FileRefusal(FileProblem.GameRuns);
        }

        return IsBusy(place) ? new FileRefusal(FileProblem.TitleBusy) { AppId = DownloadingIn(place) } : null;
    }

    // The rules of a place, read now: for a Steam title, what its installed manifests name and those of an
    // update that is not finished, whose files may already be in the folder.
    private async Task<PlaceRules> RulesOfAsync(FilePlace place, CancellationToken cancellationToken)
    {
        if (place.Kind != FilePlaceKind.SteamTitle)
        {
            return new PlaceRules(place.Kind == FilePlaceKind.DriveC)
            {
                WineWrites = place.Kind is not (FilePlaceKind.Imported or FilePlaceKind.Exported),
            };
        }

        var named = new List<string>();
        var read = await ReadManifestsAsync(place, data => named.AddRange(NamedBy(data)), cancellationToken)
            .ConfigureAwait(false);
        return new PlaceRules(named, !read.Known);
    }

    // Hands on each manifest that names files of a Steam title's place: the installed ones of its apps and
    // those of an update that is not finished. Every rule on whose a file is starts here. Known is false
    // when one is missing or cannot be read, so that not every file of Steam's is named.
    private async Task<ManifestsRead> ReadManifestsAsync(
        FilePlace place, Action<DepotManifestData> hand, CancellationToken cancellationToken)
    {
        var known = true;
        var committing = false;
        var updated = DateTimeOffset.MinValue;
        foreach (var appId in place.AppIds)
        {
            var manifest = await _installed.LoadAsync(appId, logProblems: false, cancellationToken).ConfigureAwait(false);
            known &= manifest is { Depots.Count: > 0 };
            if (manifest?.LastUpdated > updated)
            {
                updated = manifest.LastUpdated;
            }

            var installed = new DownloadFolder(_manifestFiles, _library.InstalledManifestsOf(appId));
            foreach (var depot in manifest?.Depots ?? [])
            {
                known &= await ReadManifestAsync(
                    installed, new DepotVersion(appId, depot.DepotId, depot.ManifestId), hand, cancellationToken).ConfigureAwait(false);
            }

            var download = await ReadDownloadAsync(appId, hand, cancellationToken).ConfigureAwait(false);
            known &= download.Known;
            committing |= download.IsCommitting;
        }

        return new ManifestsRead(known, committing, updated);
    }

    // Hands on the manifests of an unfinished download. One that is not there yet has brought no file. Known
    // is false when the download or one of its manifests is there and cannot be read.
    private async Task<(bool Known, bool IsCommitting)> ReadDownloadAsync(
        uint appId, Action<DepotManifestData> hand, CancellationToken cancellationToken)
    {
        var folder = new DownloadFolder(_manifestFiles, _library.DownloadOf(appId));
        if (!File.Exists(Path.Combine(folder.Path, DownloadFolder.RecordName)))
        {
            return (true, false);
        }

        DownloadRecord? record = null;
        try
        {
            record = await folder.LoadRecordAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _options.Log.Write(LogLevel.Warning, LogSource, $"Reading a download's record failed with {exception.GetType().Name}.");
        }

        var known = record is not null;
        foreach (var depot in record?.Depots ?? [])
        {
            var version = new DepotVersion(depot.AppId, depot.DepotId, depot.ManifestId);
            if (File.Exists(folder.ManifestPathOf(version)))
            {
                known &= await ReadManifestAsync(folder, version, hand, cancellationToken).ConfigureAwait(false);
            }
        }

        return (known, record?.Phase == DownloadPhase.Committing);
    }

    // Hands on a manifest. It returns false when it is missing or cannot be read.
    private async Task<bool> ReadManifestAsync(
        DownloadFolder folder, DepotVersion version, Action<DepotManifestData> hand, CancellationToken cancellationToken)
    {
        DepotManifestData? data = null;
        try
        {
            data = await folder.LoadManifestAsync(version, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _options.Log.Write(LogLevel.Warning, LogSource, $"Reading a manifest failed with {exception.GetType().Name}.");
        }

        if (data is not null)
        {
            hand(data);
        }

        return data is not null;
    }

    // What a manifest names, also its links, each as the key of its path.
    private static IEnumerable<string> NamedBy(DepotManifestData data)
    {
        foreach (var file in data.Files.Where(file => !file.IsDirectory))
        {
            if (InstallPath.TryParse(file.Name, out var path))
            {
                yield return KeyOf(path);
            }
        }
    }

    // The key of a path with '/' between its names.
    private static string KeyOf(string path) => string.Join('/', path.Split('/').Select(PlaceRules.Key));

    // Finds a location among the places of now, one name at a time. Each name has to be one that
    // Windows allows and has to be on the disk exactly so, and nothing on the way may be a link. A
    // name that could reach something else, or something of Valve's, finds nothing.
    private async Task<Found> FindAsync(
        IReadOnlyList<FilePlace> places,
        FileLocation location,
        CancellationToken cancellationToken,
        Dictionary<string, PlaceRules>? read = null)
    {
        var place = places.FirstOrDefault(candidate => candidate.Id == location.Place.Id)
            ?? throw new FileRefusedException(FileProblem.NotThere);
        if (read is null || !read.TryGetValue(place.Id, out var rules))
        {
            rules = await RulesOfAsync(place, cancellationToken).ConfigureAwait(false);
            read?.Add(place.Id, rules);
        }

        var entry = new DiskEntry(place.Name, place.Root, true, false, 0, default);
        var keys = new List<string>();
        var names = location.Path.Length == 0 ? [] : location.Path.Split('/');
        foreach (var name in names)
        {
            keys.Add(PlaceRules.Key(name));
            if (!entry.IsFolder || !InstallPath.IsFolderName(name) || rules.IsHidden(keys))
            {
                throw new FileRefusedException(FileProblem.NotThere);
            }

            entry = DiskEntry.Read(entry.FullPath).FirstOrDefault(child => child.Name == name && !child.IsLink)
                ?? throw new FileRefusedException(FileProblem.NotThere);
        }

        return new Found(location with { Place = place }, rules, entry, [.. keys]);
    }

    private async Task<FileListing> ListCoreAsync(FileLocation location, CancellationToken cancellationToken)
    {
        var places = await ReadPlacesAsync(cancellationToken).ConfigureAwait(false);
        var folder = await FindAsync(places, location, cancellationToken).ConfigureAwait(false);
        if (!folder.Entry.IsFolder)
        {
            throw new FileRefusedException(FileProblem.NotThere);
        }

        var unchangeable = Unchangeable(folder.Location.Place);
        var items = new List<FileItem>();
        foreach (var entry in DiskEntry.Read(folder.Entry.FullPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string[] path = [.. folder.Path, PlaceRules.Key(entry.Name)];
            if (!folder.Rules.IsLink(entry) && !folder.Rules.IsHidden(path))
            {
                items.Add(ItemOf(folder.Location.Child(entry.Name), entry, path, folder.Rules, unchangeable, cancellationToken));
            }
        }

        items.Sort((left, right) =>
        {
            var folders = (right.Kind == FileItemKind.Folder).CompareTo(left.Kind == FileItemKind.Folder);
            return folders != 0 ? folders : StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
        });
        return new FileListing(folder.Location, items, unchangeable);
    }

    private static FileItem ItemOf(
        FileLocation location,
        DiskEntry entry,
        string[] path,
        PlaceRules rules,
        FileRefusal? unchangeable,
        CancellationToken cancellationToken)
    {
        var size = entry.Size;
        var program = rules.IsSteamProgram(path);
        var holdsProgram = false;
        var steam = !entry.IsFolder && rules.IsSteamFile(path);
        var readable = true;
        if (entry.IsFolder)
        {
            try
            {
                // Only a title whose files are not known has to be looked through; the manifests say the rest.
                var node = rules.Unknown ? FileNode.Of(entry, path, rules, cancellationToken) : null;
                holdsProgram = node?.HoldsSteamProgram(rules) ?? rules.IsAboveSteamProgram(path);
                steam = node?.HoldsSteamFile(rules) ?? rules.IsAboveSteamFile(path);
                size = DiskEntry.Read(entry.FullPath)
                    .Count(child => !rules.IsLink(child) && !rules.IsHidden([.. path, PlaceRules.Key(child.Name)]));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // It is gone by now, or it cannot be read. The entries beside it still show.
                readable = false;
                size = 0;
            }
        }

        var system = entry.IsFolder && (rules.IsSystemFolder(path) || rules.IsAboveHidden(path));
        var allowed = FileActions.Copy;
        if (entry.IsFolder || !steam)
        {
            allowed |= FileActions.Share;
        }

        if (unchangeable is null && !program && !holdsProgram)
        {
            allowed |= FileActions.Replace;
            if (!system)
            {
                allowed |= FileActions.Rename | FileActions.Move | FileActions.Delete;
            }
        }

        // A name that Windows does not allow cannot be given to any work, and what cannot be read is no work's.
        if (!readable || !InstallPath.IsFolderName(entry.Name))
        {
            allowed = FileActions.None;
        }

        var owner = steam || program ? FileOwner.Steam
            : rules.IsWindows(path) || (entry.IsFolder && rules.IsSystemFolder(path)) ? FileOwner.Windows
            : FileOwner.User;
        return new FileItem(location, entry.Name, KindOf(entry.Name, entry.IsFolder), size, new DateTimeOffset(entry.Modified, TimeSpan.Zero), owner, allowed)
        {
            StaysInApp = steam || program,
            IsUnreadable = !readable,
        };
    }

    // What the manifests of a Steam title's place say besides the files that they name: whether all were
    // read, whether an update is being put in place, and when the last one ended.
    private sealed record ManifestsRead(bool Known, bool IsCommitting, DateTimeOffset LastUpdated);

    // A location that was found: its place's rules, what the disk has there, and the keys of its names.
    private sealed record Found(FileLocation Location, PlaceRules Rules, DiskEntry Entry, string[] Path);

    private sealed class SilentLog : ILog
    {
        public void Write(LogLevel level, string source, string message)
        {
        }
    }
}

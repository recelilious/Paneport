// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Security.Cryptography;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;

namespace Paneport.Core.Dock;

/// <summary>
/// Unpacks the verified packages of a pinned Valve client build into a prefix, and checks the unpacked
/// programs before each Dock session (<c>docs/design/dock-host.md</c> section 7.2).
/// </summary>
/// <remarks>
/// <para>
/// Everything is unpacked and checked in a staging folder beside the client folder first. Then the list
/// of files is written beside the packages, the marker goes, the files that an earlier build put there
/// and what lies in the way go, each staged file is moved into place, and the marker comes last. A run
/// that stops at any point leaves no marker, or the state from before, and the next call starts again
/// from the packages. The client folder is never replaced as a whole, so the files that the client wrote
/// stay, and nothing under its <c>userdata</c> and <c>steamapps</c> folders is ever read, written or
/// deleted.
/// </para>
/// <para>
/// No link is followed, and one that Wine keeps as a file or folder whose name ends in a question mark
/// counts as a link. The check of a link and the use of a path are two steps, as in the save export;
/// no Windows program runs while the app calls this, so nothing changes the prefix in between. The
/// caller keeps it so. The log holds build ids, counts and reasons, never a path.
/// </para>
/// </remarks>
public sealed class ClientInstaller : IDisposable
{
    /// <summary>The folder of Valve's client inside a prefix, with <c>/</c> between names.</summary>
    public const string DefaultClientFolder = "drive_c/Program Files (x86)/Steam";

    /// <summary>The most entries that the packages of one build may hold together.</summary>
    public const int MaxEntries = 20_000;

    /// <summary>The most bytes that the packages of one build may give when they are unpacked, 1 GiB.</summary>
    public const long MaxUnpackedBytes = 1024L * 1024 * 1024;

    /// <summary>The most names that the path of a package entry may have.</summary>
    public const int MaxDepth = 32;

    private const string LogSource = "ClientInstaller";
    private const string DrivesFolder = "dosdevices";
    private const string DriveName = "c:";
    private const string DriveTarget = "../drive_c";
    internal const string StagingSuffix = ".paneport-staging";
    private const string TemporarySuffix = ".new";

    private readonly ClientPinTable _table;
    private readonly ClientPackageVerifier _verifier;
    private readonly string _prefixesRoot;
    private readonly string _runtimeRoot;
    private readonly string _clientsRoot;
    private readonly string[] _clientFolder;
    private readonly IBackupMarks _marks;
    private readonly ILog _log;
    private readonly IClientFolderFiles _files;
    private readonly SemaphoreSlim _gate = new(1, 1);

    // What this run of the app saw when it unpacked a candidate, by build id; only used under the gate.
    private readonly Dictionary<string, ClientUnpackedPins> _observed = new(StringComparer.Ordinal);

    /// <summary>Creates the installer for an app container.</summary>
    /// <param name="table">The pin table.</param>
    /// <param name="containerRoot">The app container's root folder.</param>
    /// <param name="marks">The backup marks, renewed on the prefixes and runtime folders after files in them changed.</param>
    /// <param name="log">The log. No path is written to it.</param>
    /// <param name="clientFolder">The client folder inside a prefix, relative, with <c>/</c> between names.</param>
    /// <exception cref="ArgumentException">The client folder is not a relative path of at least two plain names, or names <c>userdata</c> or <c>steamapps</c>.</exception>
    public ClientInstaller(
        ClientPinTable table,
        string containerRoot,
        IBackupMarks marks,
        ILog log,
        string clientFolder = DefaultClientFolder)
        : this(table, containerRoot, marks, log, clientFolder, new PhysicalClientFolderFiles())
    {
    }

    internal ClientInstaller(
        ClientPinTable table,
        string containerRoot,
        IBackupMarks marks,
        ILog log,
        string clientFolder,
        IClientFolderFiles files)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentException.ThrowIfNullOrWhiteSpace(containerRoot);
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientFolder);
        _clientFolder = clientFolder.Split('/');
        if (_clientFolder.Length < 2
            || !_clientFolder.All(name => InstallPath.IsFolderName(name) && !ClientFolderView.IsOwnPath(name)))
        {
            throw new ArgumentException("The client folder must be a relative path of plain names.", nameof(clientFolder));
        }

        _table = table;
        _verifier = new ClientPackageVerifier(table);
        _prefixesRoot = StorageLayout.PathOf(containerRoot, StorageLayout.Prefixes);
        _runtimeRoot = StorageLayout.PathOf(containerRoot, StorageLayout.Runtime);
        _clientsRoot = ClientPackageDownloader.FolderOf(containerRoot);
        _marks = marks;
        _log = log;
        _files = files;
    }

    /// <summary>
    /// Says whether a build is unpacked in a prefix, and changes nothing. It looks at the marker and the
    /// kept list only; <see cref="CheckAsync"/> compares the programs.
    /// </summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="prefixFolder">The prefix's full path, directly under the prefixes folder.</param>
    /// <param name="cancellationToken">Cancels the wait for a run that is going on.</param>
    /// <returns>A result that is ready, or the reason that it is not.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public Task<ClientInstallResult> GetStateAsync(string buildId, string prefixFolder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buildId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);
        return RunAsync(
            buildId,
            () =>
            {
                var build = FindBuild(buildId);
                var target = Locate(prefixFolder);
                return ReadReadyList(build, target) is { } list
                    ? new ClientInstallResult(null, false, 0, 0, Observe(ExpectedOf(build)!, list.Files), "The Steam client build is unpacked.")
                    : Refused(ClientInstallRefusal.NotUnpacked, []);
            },
            Refused,
            cancellationToken);
    }

    /// <summary>
    /// Unpacks a build into a prefix, unless it is ready there. The packages must be on storage; each is
    /// checked against its pin again. Links in the client folder are removed, never followed, and so is a
    /// folder where a file of the build belongs, or a file where it needs a folder. A check that found
    /// one of these makes the build not ready, so the next call here puts it right.
    /// </summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="prefixFolder">The prefix's full path, directly under the prefixes folder. The prefix installer must have made it.</param>
    /// <param name="progress">Receives how far the unpacking is, or null.</param>
    /// <param name="cancellationToken">Cancels the unpacking, up to the moment when the first file of the client folder changes.</param>
    /// <returns>A result that is ready, or the reason that it is not.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled; the client folder is as it was.</exception>
    public Task<ClientInstallResult> InstallAsync(
        string buildId,
        string prefixFolder,
        IProgress<ClientInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buildId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);
        return RunAsync(buildId, () => Install(buildId, prefixFolder, progress, cancellationToken), Refused, cancellationToken);
    }

    /// <summary>
    /// Compares the client folder's programs with the kept list, which is due before each Dock session.
    /// A listed program that changed or is missing is unpacked again from its verified package. A program
    /// that the list does not name is deleted, whatever its name: Windows looks for libraries in the
    /// client folder first. A file counts as a program when its name ends in <c>.dll</c> or <c>.exe</c>
    /// or it starts with the letters <c>MZ</c>, now or in its package; only the letters count for one that
    /// is deleted. A link anywhere in the folder, and a folder or file in the way of a program, refuse the
    /// session and make the build not ready, so that <see cref="InstallAsync"/> puts it right.
    /// </summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="prefixFolder">The prefix's full path, directly under the prefixes folder.</param>
    /// <param name="cancellationToken">Cancels the check; the next one starts again.</param>
    /// <returns>Whether the session may start, with the counts.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public Task<ClientCheckResult> CheckAsync(string buildId, string prefixFolder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buildId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);
        return RunAsync(
            buildId,
            () => Check(buildId, prefixFolder, cancellationToken),
            (refusal, _) => new ClientCheckResult(refusal, 0, 0, 0, 0, ClientInstallTexts.Describe(refusal)),
            cancellationToken);
    }

    /// <summary>Releases the lock that serializes the runs.</summary>
    public void Dispose() => _gate.Dispose();

    private static ClientInstallResult Refused(ClientInstallRefusal refusal, IReadOnlyList<string> details) =>
        new(refusal, false, 0, 0, null, ClientInstallTexts.Describe(refusal)) { Details = details };

    // Runs one piece of work on a worker thread, one at a time, and turns a refusal or a failure of the
    // file system into a result. The log gets a refusal without its details.
    private async Task<T> RunAsync<T>(
        string buildId, Func<T> work, Func<ClientInstallRefusal, IReadOnlyList<string>, T> refuse, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(work, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Log(LogLevel.Information, buildId, "Cancelled; the next call starts again.");
            throw;
        }
        catch (ClientInstallRefusedException exception)
        {
            if (exception.InnerException is { } failure)
            {
                LogStorageFailure(buildId, failure);
            }
            else
            {
                var level = exception.Refusal == ClientInstallRefusal.NotUnpacked ? LogLevel.Information : LogLevel.Warning;
                Log(level, buildId, $"Not ready: {exception.Message}");
            }

            return refuse(exception.Refusal, exception.Details);
        }
        catch (InvalidDataException)
        {
            Log(LogLevel.Error, buildId, "A package is no zip file that can be read.");
            return refuse(ClientInstallRefusal.PackageUnreadable, []);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogStorageFailure(buildId, exception);
            return refuse(ClientInstallRefusal.StorageFailed, []);
        }
        finally
        {
            _gate.Release();
        }
    }

    // The message can name a local path, so only the type is logged.
    private void LogStorageFailure(string buildId, Exception exception) =>
        Log(LogLevel.Error, buildId, $"Reading or writing a file failed with {exception.GetType().Name}.");

    private ClientInstallResult Install(
        string buildId, string prefixFolder, IProgress<ClientInstallProgress>? progress, CancellationToken cancellationToken)
    {
        var build = FindBuild(buildId);
        var target = Locate(prefixFolder);
        if (ReadReadyList(build, target) is { } ready)
        {
            // A run that ended between the marker and its cleanup left the staging folder.
            DeleteStagingQuietly(target, buildId);
            return new ClientInstallResult(null, false, 0, 0, Observe(ExpectedOf(build)!, ready.Files), "The Steam client build was unpacked already.");
        }

        var tally = new ClientInstallTally(build.Packages.Sum(package => 2 * package.Size), progress);
        PrepareStaging(target);

        // What is known of the packages' entries once all of them were read, for the record of a try.
        var details = new List<string>();
        try
        {
            var content = UnpackAll(build, target.Staging, tally, details, cancellationToken);
            var library = LibraryOf(content.Files);
            if (build.Unpacked is { } pins && library != pins.Library)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.LibraryMismatch);
            }

            var list = ClientFileList.Of(build, content.Files).Write();
            if (list.Length > ClientFileList.MaxBytes)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.TooLarge);
            }

            var observed = new ClientUnpackedPins(library, HashOf(list));
            if (build.Unpacked is not null && observed != build.Unpacked)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.ListMismatch);
            }

            // From the first change of the client folder on the run goes to its end: what is left is
            // moves, which take little time, and a stop there would cost a whole new run.
            cancellationToken.ThrowIfCancellationRequested();
            PutInPlace(build, target, content, list, observed.ListSha256);
            if (build.IsCandidate)
            {
                _observed[build.Id] = observed;
            }

            Log(
                LogLevel.Information,
                buildId,
                string.Create(CultureInfo.InvariantCulture, $"Unpacked (files {content.Files.Count}, bytes {content.Bytes}, left out {content.LeftOut})."));
            return new ClientInstallResult(
                null, true, content.Files.Count, content.LeftOut, Observe(observed, content.Files), "The Steam client build was unpacked.")
            {
                Details = details,
            };
        }
        catch (ClientInstallRefusedException exception) when (exception.InnerException is null)
        {
            throw new ClientInstallRefusedException(exception.Refusal, [.. details, .. exception.Details]);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.StorageFailed, details, exception);
        }
        finally
        {
            DeleteStagingQuietly(target, buildId);
        }
    }

    // Unpacks every package into the staging folder. The packages stay open together, because all
    // entries of all of them are checked before the first is written: a build that is refused is then
    // refused with everything that is wrong with it. The details get their lines before that.
    private Content UnpackAll(
        ClientBuildPin build, string staging, ClientInstallTally tally, List<string> details, CancellationToken cancellationToken)
    {
        var packages = new List<ClientPackageReader>();
        try
        {
            var claims = new ClientPathClaims();
            var names = new ClientPackageNames();
            var plans = new List<ClientPackageReader.Plan>();
            var entryCount = 0;
            var bytes = 0L;
            foreach (var pin in build.Packages)
            {
                var package = OpenPackage(build, pin, MaxEntries - entryCount, tally, cancellationToken);
                packages.Add(package);
                var plan = package.ReadPlan(claims, names, entryCount, bytes);
                plans.Add(plan);
                entryCount += plan.EntryCount;
                bytes = plan.BytesSoFar;
            }

            // The Dock host loads the library from the top of the client folder and from nowhere else. Where
            // another file has its name, the details say so.
            var problems = plans.SelectMany(plan => plan.Problems).ToList();
            var libraries = build.Packages.Zip(plans)
                .SelectMany(pair => pair.Second.Entries.Where(entry => !entry.IsFolder), (pair, entry) => (pair.First.File, entry.Path))
                .Where(file => ClientFileList.IsLibrary(file.Path[(file.Path.LastIndexOf('/') + 1)..]))
                .ToList();
            var others = libraries.Where(file => !ClientFileList.IsLibrary(file.Path)).ToList();

            // Nobody knows the packages of a candidate before they are tried, and only a test build has one.
            // So what refuses a pinned build is only left out there, and the details name it: a try then
            // shows more than the name of a file.
            var isTried = build.IsCandidate && others.Count < libraries.Count;
            details.Add(names.Describe());
            if (isTried && problems.Count > 0)
            {
                details.Add(ClientInstallTexts.LeftOutOfTry);
            }

            details.AddRange(ClientInstallTexts.DescribeEntries(problems));
            details.AddRange(ClientInstallTexts.DescribeLibraries(others));
            if (others.Count == libraries.Count || (problems.Count > 0 && !isTried))
            {
                throw new ClientInstallRefusedException(problems.Count > 0 ? problems[0].Refusal : ClientInstallRefusal.LibraryMissing);
            }

            var files = new List<ClientFile>();
            var folders = new List<string>();
            var end = build.Packages.Sum(pin => pin.Size);
            foreach (var (pin, package, plan) in build.Packages.Zip(packages, plans))
            {
                foreach (var (entry, path, isFolder) in plan.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var destination = InstallPath.Combine(staging, path);
                    if (isFolder)
                    {
                        _files.CreateFolder(destination);
                        folders.Add(path);
                        continue;
                    }

                    _files.CreateFolder(Path.GetDirectoryName(destination)!);
                    var (hash, isProgram) = package.Unpack(entry, destination, cancellationToken);
                    files.Add(new ClientFile(path, entry.Length, hash, isProgram, pin.File));
                    tally.Add(entry.CompressedLength);
                }

                end += pin.Size;
                tally.MoveTo(end);
            }

            return new Content(files, folders, bytes, plans.Sum(plan => plan.LeftOut) + problems.Count);
        }
        finally
        {
            foreach (var package in packages)
            {
                package.Dispose();
            }
        }
    }

    // Replaces the build in the client folder. Everything that can refuse comes before the first change.
    private void PutInPlace(ClientBuildPin build, Target target, Content content, byte[] list, string listSha256)
    {
        var listPath = ListPathOf(build.Id);
        RequireFilePlace(listPath);
        var view = ClientFolderView.Read(_files, target.Folder);
        var clearing = Clear(view, content);
        var moves = content.Files
            .Select(file => (Source: InstallPath.Combine(target.Staging, file.Path), Destination: view.Find(file.Path).FullPath))
            .ToList();
        var folders = content.Folders.Select(folder => view.Find(folder).FullPath).ToList();
        var marker = Path.Combine(target.Folder, ClientMarker.FileName);

        // The list comes before the files that it names, so that a run that stops from here on leaves no
        // file that no list names. The build is not ready without its marker.
        ReplaceFile(listPath, listPath + TemporarySuffix, list);
        DropMarker(marker);
        foreach (var (node, removal) in clearing)
        {
            switch (removal)
            {
                case Removal.File:
                    _files.DeleteFile(node.FullPath);
                    break;
                case Removal.Link:
                    _files.DeleteLink(node.FullPath);
                    break;
                case Removal.EmptyFolder:
                    _files.DeleteFolder(node.FullPath);
                    break;
                default:
                    _files.DeleteTree(node.FullPath);
                    break;
            }
        }

        _files.CreateFolder(target.Folder);
        foreach (var (source, destination) in moves)
        {
            _files.CreateFolder(Path.GetDirectoryName(destination)!);
            _files.MoveFile(source, destination);
        }

        foreach (var folder in folders)
        {
            _files.CreateFolder(folder);
        }

        ReplaceFile(marker, Path.Combine(target.Staging, ClientMarker.FileName), ClientMarker.Write(build.Id, listSha256));
        MarkFolders(build.Id);
    }

    // What has to go before a build comes, in the order in which it is deleted; the view loses it at
    // once. Nothing is deleted here, and nothing in the client's own folders is in the view.
    private List<(ClientFolderView.Node Node, Removal Removal)> Clear(ClientFolderView view, Content content)
    {
        var clearing = new List<(ClientFolderView.Node, Removal)>();
        void take(ClientFolderView.Node node, Removal removal)
        {
            node.Remove();
            clearing.Add((node, removal));
        }

        foreach (var link in view.Leaves().Where(node => node.Entry.Kind == ClientFolderKind.Link).ToList())
        {
            take(link, Removal.Link);
        }

        // What a build put here goes. The marker that names the build may be gone, after a run that was
        // cut short, so the files of every kept list count. A folder on the way to one of them goes when
        // it is empty then, so that the new build may have a file of its name.
        foreach (var path in KeptLists().SelectMany(list => list.Files).Select(file => file.Path).Distinct(StringComparer.Ordinal))
        {
            if (view.Find(path) is { IsBlocked: false, Kind: ClientFolderKind.File, Node: { } node })
            {
                take(node, Removal.File);
            }

            for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
            {
                if (view.Find(path[..slash]) is { IsBlocked: false, Kind: ClientFolderKind.Folder, Node: { Children.Count: 0 } folder })
                {
                    take(folder, Removal.EmptyFolder);
                }
            }
        }

        // What still lies in the way of the new build is not of it: a file where it needs a folder, or a
        // folder where it has a file.
        foreach (var (path, isFolder) in content.Files.Select(file => (file.Path, false)).Concat(content.Folders.Select(folder => (folder, true))))
        {
            var place = view.Find(path);
            if (place.Node is { } node && (place.IsBlocked || place.Kind != (isFolder ? ClientFolderKind.Folder : ClientFolderKind.File)))
            {
                take(node, place.Kind == ClientFolderKind.Folder ? Removal.Tree : Removal.File);
            }
        }

        return clearing;
    }

    // Takes the marker away, whatever lies in its place, so that the build is not ready.
    private void DropMarker(string marker)
    {
        switch (_files.KindOf(marker))
        {
            case ClientFolderKind.Folder:
                _files.DeleteTree(marker);
                break;
            case ClientFolderKind.Link:
                _files.DeleteLink(marker);
                break;
            default:
                _files.DeleteFile(marker);
                break;
        }
    }

    private ClientCheckResult Check(string buildId, string prefixFolder, CancellationToken cancellationToken)
    {
        var build = FindBuild(buildId);
        var target = Locate(prefixFolder);
        var list = ReadReadyList(build, target) ?? throw new ClientInstallRefusedException(ClientInstallRefusal.NotUnpacked);
        var view = ClientFolderView.Read(_files, target.Folder);
        var links = view.Leaves().Count(node => node.Entry.Kind == ClientFolderKind.Link);
        if (links > 0)
        {
            return Blocked(buildId, target, ClientInstallRefusal.LinkInTheWay, links);
        }

        var listed = new HashSet<ClientFolderView.Node>();
        var broken = new List<(ClientFile File, string Destination)>();
        var compared = 0;
        foreach (var file in list.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var place = view.Find(file.Path);
            var node = place is { IsBlocked: false, Kind: ClientFolderKind.File } ? place.Node : null;
            if (node is not null)
            {
                listed.Add(node);
            }

            if (!file.IsProgram && !ClientProgram.HasName(file.Path) && (node is null || !StartsAsProgram(node.FullPath)))
            {
                continue;
            }

            if (place.Node is not null && node is null)
            {
                return Blocked(buildId, target, ClientInstallRefusal.PlaceTaken, 0);
            }

            compared++;
            if (node is null || !IsUnchanged(node, file, cancellationToken))
            {
                broken.Add((file, place.FullPath));
            }
        }

        var extras = view.Leaves().Where(node => !listed.Contains(node) && StartsAsProgram(node.FullPath)).ToList();
        foreach (var extra in extras)
        {
            _files.DeleteFile(extra.FullPath);
        }

        if (broken.Count > 0)
        {
            Repair(build, target, broken, cancellationToken);
            MarkFolders(buildId);
        }

        Log(
            extras.Count + broken.Count > 0 ? LogLevel.Warning : LogLevel.Information,
            buildId,
            $"Checked the programs (compared {compared}, unpacked again {broken.Count}, deleted {extras.Count}).");
        return new ClientCheckResult(null, compared, broken.Count, extras.Count, 0, "The Steam client's programs match the kept list.");
    }

    // A check does not remove what blocks it: unpacking does, and it runs only when the build is not
    // ready. So the marker goes, or the build would stay blocked for good.
    private ClientCheckResult Blocked(string buildId, Target target, ClientInstallRefusal refusal, int links)
    {
        DropMarker(Path.Combine(target.Folder, ClientMarker.FileName));
        Log(LogLevel.Warning, buildId, $"The client folder is blocked and has to be unpacked again (links {links}): {ClientInstallTexts.Describe(refusal)}");
        return new ClientCheckResult(refusal, 0, 0, 0, links, ClientInstallTexts.Describe(refusal));
    }

    // Unpacks single files again. Each is whole in the staging folder before it takes its place, and a
    // run that stops leaves files that the next check finds.
    private void Repair(
        ClientBuildPin build, Target target, List<(ClientFile File, string Destination)> broken, CancellationToken cancellationToken)
    {
        PrepareStaging(target);
        try
        {
            var moves = new List<(string Source, string Destination)>();
            foreach (var pin in build.Packages)
            {
                var wanted = broken.Where(item => item.File.Package == pin.File).ToList();
                if (wanted.Count == 0)
                {
                    continue;
                }

                using var package = OpenPackage(build, pin, MaxEntries, null, cancellationToken);
                foreach (var (file, destination) in wanted)
                {
                    var staged = Path.Combine(target.Staging, moves.Count.ToString(CultureInfo.InvariantCulture));
                    if (package.Find(file.Path) is not { } entry
                        || entry.Length != file.Size
                        || package.Unpack(entry, staged, cancellationToken).Sha256 != file.Sha256)
                    {
                        // The package and the list both match their pins, so the pins do not belong
                        // together. Only a new pin table helps.
                        throw new ClientInstallRefusedException(ClientInstallRefusal.ListMismatch);
                    }

                    moves.Add((staged, destination));
                }
            }

            foreach (var (source, destination) in moves)
            {
                _files.CreateFolder(Path.GetDirectoryName(destination)!);
                _files.MoveFile(source, destination);
            }
        }
        finally
        {
            DeleteStagingQuietly(target, build.Id);
        }
    }

    private ClientBuildPin FindBuild(string buildId) =>
        _table.Builds.Count == 0 ? throw new ClientInstallRefusedException(ClientInstallRefusal.NoSupportedBuild)
        : _table.FindBuild(buildId) ?? throw new ClientInstallRefusedException(ClientInstallRefusal.UnknownBuild);

    // Finds the client folder of a prefix, one name at a time from the prefix down, and refuses a link
    // on the way. The part of it that does not exist is not made here.
    private Target Locate(string prefixFolder)
    {
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(prefixFolder));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_prefixesRoot));
        if (!string.Equals(Path.GetDirectoryName(prefix), root, comparison)
            || !Path.GetFileName(prefix).All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.NotAPrefix);
        }

        // The prefix installer leaves a folder without its marker alone for good, so unpacking into a
        // prefix that it has not made yet would keep it from ever making one.
        RequireNoLink(prefix);
        var marker = Path.Combine(prefix, TemplateMarker.FileName);
        RequireNoLink(marker);
        if (_files.KindOf(marker) != ClientFolderKind.File || !TemplateMarker.TryParse(ReadSmallFile(marker, ClientFileList.MaxBytes), out _, out _))
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.PrefixNotManaged);
        }

        RequireOwnDrive(prefix);
        var parent = prefix;
        var current = prefix;
        var exists = true;
        foreach (var name in _clientFolder)
        {
            parent = current;
            var found = exists ? ClientFolderView.Matches(_files.List(current), name) : [];
            if (found.Any(entry => entry.Kind == ClientFolderKind.Link))
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.LinkInTheWay);
            }

            // Only one of the two would be checked, and Wine may take the other.
            if (found.Count > 1)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.AmbiguousFolder);
            }

            exists = found.Count == 1;
            current = Path.Combine(current, exists ? found[0].Name : name);
            if (exists && found[0].Kind == ClientFolderKind.File)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.PlaceTaken);
            }
        }

        var staging = Path.Combine(parent, _clientFolder[^1] + StagingSuffix);
        RequireNoLink(staging);
        return new Target(current, staging, exists);
    }

    // Windows programs find the client folder through drive C:, so the checks here cover what they see
    // only while that drive is the prefix's own folder. A session makes the link when it does not exist.
    private void RequireOwnDrive(string prefix)
    {
        var drives = Path.Combine(prefix, DrivesFolder);
        RequireNoLink(drives);
        if (_files.KindOf(drives) == ClientFolderKind.Missing)
        {
            return;
        }

        if (_files.KindOf(drives) != ClientFolderKind.Folder
            || _files.List(drives).FirstOrDefault(entry => entry.Name == DriveName) is { } drive
                && (drive.Kind != ClientFolderKind.Link || _files.LinkTargetOf(Path.Combine(drives, DriveName)) != DriveTarget))
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.DriveElsewhere);
        }
    }

    // The kept list, when the client folder holds exactly the pinned build, and null when it does not.
    private ClientFileList? ReadReadyList(ClientBuildPin build, Target target)
    {
        var listPath = ListPathOf(build.Id);
        RequireNoLink(_clientsRoot);
        RequireNoLink(Path.GetDirectoryName(listPath)!);
        RequireNoLink(listPath);
        var marker = Path.Combine(target.Folder, ClientMarker.FileName);
        if (ExpectedOf(build) is not { } expected
            || !target.Exists
            || _files.KindOf(marker) != ClientFolderKind.File
            || _files.KindOf(listPath) != ClientFolderKind.File)
        {
            return null;
        }

        return ClientMarker.Matches(ReadSmallFile(marker, ClientMarker.MaxBytes), build.Id, expected.ListSha256)
            && ReadPinnedList(listPath, expected) is { } list
            && list.Matches(build, expected.Library)
            ? list
            : null;
    }

    // What the unpacked files of a build have to be: its pins, or for a candidate what this run of the
    // app observed when it unpacked it, and null when it did not.
    private ClientUnpackedPins? ExpectedOf(ClientBuildPin build) => build.Unpacked ?? _observed.GetValueOrDefault(build.Id);

    private static ClientInstallObservation Observe(ClientUnpackedPins unpacked, IReadOnlyList<ClientFile> files) => new(
        unpacked,
        files.First(ClientFileList.IsLibrary).Package,
        [.. files.Select(file => file.Path).Append(ClientMarker.FileName).Order(StringComparer.Ordinal)]);

    // The library among the unpacked files, at the top of the client folder, where the plan found it.
    private static ClientLibraryPin LibraryOf(IReadOnlyList<ClientFile> files)
    {
        var library = files.First(ClientFileList.IsLibrary);
        return new ClientLibraryPin(ClientLibraryPin.RequiredFile, library.Size, library.Sha256);
    }

    // A kept list that has the expected SHA-256, and else null.
    private ClientFileList? ReadPinnedList(string path, ClientUnpackedPins expected)
    {
        var bytes = ReadSmallFile(path, ClientFileList.MaxBytes);
        return HashOf(bytes) == expected.ListSha256 ? ClientFileList.TryParse(bytes) : null;
    }

    // The lists of every build that was ever unpacked and whose folder is still there. They say what an
    // earlier build put into the client folder. A build that this version of the app no longer pins has
    // no pin for its list, and neither has a candidate of an earlier run; such a list counts here all the
    // same, because it only names files to delete, and whoever can change it can delete those files too.
    private List<ClientFileList> KeptLists()
    {
        var lists = new List<ClientFileList>();
        foreach (var folder in _files.List(_clientsRoot).Where(entry => entry.Kind == ClientFolderKind.Folder))
        {
            var path = ListPathOf(folder.Name);
            if (_files.KindOf(path) != ClientFolderKind.File)
            {
                continue;
            }

            var list = _table.FindBuild(folder.Name) is { } build && ExpectedOf(build) is { } expected
                ? ReadPinnedList(path, expected)
                : ClientFileList.TryParse(ReadSmallFile(path, ClientFileList.MaxBytes));
            if (list is not null)
            {
                lists.Add(list);
            }
        }

        return lists;
    }

    private string ListPathOf(string buildId) => Path.Combine(_clientsRoot, buildId, ClientFileList.FileName);

    private ClientPackageReader OpenPackage(
        ClientBuildPin build, ClientPackagePin pin, int entryLimit, ClientInstallTally? tally, CancellationToken cancellationToken) =>
        ClientPackageReader.Open(
            _files, _verifier, build.Id, pin, Path.Combine(_clientsRoot, build.Id, pin.File), entryLimit, tally, cancellationToken);

    private static string HashOf(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // Reads a whole file; one that is larger than it can be when the app wrote it reads as empty.
    private byte[] ReadSmallFile(string path, int maxBytes)
    {
        using var stream = _files.OpenRead(path);
        if (stream.Length > maxBytes)
        {
            return [];
        }

        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private bool IsUnchanged(ClientFolderView.Node node, ClientFile file, CancellationToken cancellationToken)
    {
        if (node.Entry.Length != file.Size)
        {
            return false;
        }

        using var stream = _files.OpenRead(node.FullPath);
        return ClientPackageReader.HashOf(stream, null, cancellationToken) == (file.Size, file.Sha256);
    }

    private bool StartsAsProgram(string path)
    {
        using var stream = _files.OpenRead(path);
        Span<byte> start = stackalloc byte[ClientProgram.StartLength];
        return ClientProgram.IsStart(start[..stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)]);
    }

    private void RequireNoLink(string path)
    {
        if (_files.KindOf(path) == ClientFolderKind.Link)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.LinkInTheWay);
        }
    }

    private void RequireFilePlace(string path)
    {
        RequireNoLink(path);
        if (_files.KindOf(path) == ClientFolderKind.Folder)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.PlaceTaken);
        }
    }

    private void ReplaceFile(string path, string temporary, byte[] bytes)
    {
        _files.DeleteFile(temporary);
        using (var stream = _files.CreateFile(temporary))
        {
            stream.Write(bytes);
            stream.Flush();
        }

        _files.MoveFile(temporary, path);
    }

    // What an earlier run left in the staging folder is never used. The folder holds copies of package
    // files only, so it can go whole.
    private void PrepareStaging(Target target)
    {
        _files.DeleteTree(target.Staging);
        _files.CreateFolder(target.Staging);
    }

    // A staging folder that stays only costs space until the next run. This runs after a failure too,
    // where its own failure must not replace the first one.
    private void DeleteStagingQuietly(Target target, string buildId)
    {
        try
        {
            _files.DeleteTree(target.Staging);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log(LogLevel.Warning, buildId, $"The staging folder stays: {exception.GetType().Name}.");
        }
    }

    // Files were replaced in both folders, which are to stay out of the backups (C-0004 section 4).
    private void MarkFolders(string buildId)
    {
        foreach (var folder in new[] { _prefixesRoot, _runtimeRoot })
        {
            try
            {
                _marks.SetExcluded(folder);
            }
            catch (Exception exception)
            {
                Log(LogLevel.Error, buildId, $"Marking a folder as excluded from backup failed with {exception.GetType().Name}.");
            }
        }
    }

    // A build id that the caller passed may not have passed the reader's rules, so it is cut.
    private void Log(LogLevel level, string buildId, string message) =>
        _log.Write(level, LogSource, $"Build {(ClientPinReader.IsSafeName(buildId) ? buildId : "(not a valid name)")}: {message}");

    // How an entry of the client folder is deleted. A link is always deleted as itself.
    private enum Removal
    {
        File,
        Link,
        EmptyFolder,
        Tree,
    }

    // The client folder and the staging folder beside it, and whether the client folder exists.
    private sealed record Target(string Folder, string Staging, bool Exists);

    // What the packages gave.
    private sealed record Content(IReadOnlyList<ClientFile> Files, IReadOnlyList<string> Folders, long Bytes, int LeftOut);
}

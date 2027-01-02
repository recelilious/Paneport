// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Downloads;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Files;

// A container in a temporary folder with a Steam title, an added title, a shared prefix and the two
// folders of Documents, all with invented names. Not a test.
internal sealed class FileWorkspace : IDisposable
{
    public const uint App = 4100000100;
    public const uint Depot = 4100000101;
    public const ulong Manifest = 77;
    public const string SteamFolder = "Orchard Game";

    // What the manifest of the Steam title names; the other files of its folder are the user's.
    public static readonly string[] Named =
        ["orchard.exe", "engine.dll", "filter.sys", "data/pack.dat", "data/notes.txt", "bin/x64/core.dll"];

    public FileWorkspace()
    {
        Container = Path.Combine(Path.GetTempPath(), "paneport-files-" + Guid.NewGuid().ToString("N"));
        foreach (var folder in StorageLayout.Folders)
        {
            Directory.CreateDirectory(StorageLayout.PathOf(Container, folder));
        }

        Directory.CreateDirectory(Runs);
        Outside = Path.Combine(Container + "-outside");
        Directory.CreateDirectory(Outside);
    }

    public string Container { get; }

    // A folder outside the container, for imports and for what a link points to.
    public string Outside { get; }

    public FakeSteamLibrary Steam { get; } = new();

    public FakeBackupMarks Marks { get; } = new();

    public RecordingLog Log { get; } = new();

    public bool GameRuns { get; set; }

    public long? FreeBytes { get; set; } = long.MaxValue / 2;

    public List<uint> Classified { get; } = [];

    public List<Title> AddedTitles { get; } = [];

    public LibraryFolders Folders => new(PathOf(StorageLayout.Library), PathOf(StorageLayout.Downloads));

    public string PathOf(StorageFolder folder) => StorageLayout.PathOf(Container, folder);

    public string Game => Folders.InstallFolderOf(SteamFolder);

    public string Drive => Path.Combine(PathOf(StorageLayout.Prefixes), "shared", "drive_c");

    public string Imported => PathOf(StorageLayout.Import);

    public string Exported => PathOf(StorageLayout.Saves);

    // The folders of the runs, and those of the copies that a share hands out.
    public string Runs => PathOf(StorageLayout.Files);

    public string Shares => Path.Combine(PathOf(StorageLayout.Caches), "files");

    public FileWorkGate Gate { get; } = new();

    public ICopyHold? CopyHold { get; init; }

    public string? PhoneLanguage { get; init; }

    public TitleId? BeingRemoved { get; set; }

    public TitleId? DriveBeingDeleted { get; set; }

    internal FileManager Manager(IFileOps? files = null) => new(Options(), files ?? new PhysicalFileOps());

    public FileManagerOptions Options() => new()
    {
        ContainerRoot = Container,
        Storage = new StorageBootstrap(Container, new PhysicalFileSystem(), Marks, Log),
        AddedTitles = new FakeLibraryService(AddedTitles),
        AddedFolderOf = id => id == GameCheck.Id
            ? Path.Combine(Outside, GameCheck.FolderName)
            : Path.Combine(PathOf(StorageLayout.Library), id.ToString()),
        IsBeingRemoved = id => id == BeingRemoved,
        IsDriveBeingDeleted = id => id == DriveBeingDeleted,
        SteamLibrary = Steam,
        GameRuns = () => GameRuns,
        Gate = Gate,
        CopyHold = CopyHold,
        PhoneLanguage = PhoneLanguage,
        LastUsed = KeepsNoTimes ? null : Uses,
        Time = Time,
        ClassifyAgain = appId =>
        {
            Classified.Add(appId);
            return Task.CompletedTask;
        },
        FreeBytes = _ => FreeBytes,
        Log = Log,
    };

    // A file below a folder, with its folders. The content is the path when none is given.
    public static string Write(string root, string relative, string? content = null)
    {
        var path = At(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content ?? relative);
        return path;
    }

    // An archive of these files and folders; names says how their names are written in it.
    public static byte[] Zip(Encoding? names, params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true, names))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                if (content.Length > 0)
                {
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write(content);
                }
            }
        }

        return stream.ToArray();
    }

    public static byte[] Zip(params (string Name, string Content)[] entries) => Zip(null, entries);

    public static string At(string root, string relative) =>
        Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    // The installed Steam title: its app manifest, the manifest of its depot as the app writes it, its
    // named files, and two files of the user's.
    public void AddSteamTitle(bool withDepotManifest = true)
    {
        foreach (var name in Named)
        {
            Write(Game, name);
        }

        Write(Game, "data/save.sav");
        Write(Game, "mods/extra.dll");
        var manifest = new AppManifest(
            App, "Orchard", SteamFolder, 1, "english", false, DateTimeOffset.UnixEpoch, 1,
            [new AppManifestDepot(Depot, Manifest, 1)]);
        Write(Folders.SteamApps, Path.GetFileName(Folders.AppManifestOf(App)), AppManifestText.Write(manifest));
        if (withDepotManifest)
        {
            // Named with backslashes, as SteamKit2 gives names on Windows.
            var data = new DepotManifestData(
                Depot, Manifest, [.. Named.Select(name => new ManifestFile(name.Replace('/', '\\'), 1, false, []))]);
            var folder = Folders.InstalledManifestsOf(App);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(
                Path.Combine(folder, DownloadFolder.ManifestNameOf(new DepotVersion(App, Depot, Manifest))),
                ManifestFileFormat.Write(data));
        }
    }

    // The time at which the added titles came onto the phone and the Steam title was last updated.
    public static readonly DateTimeOffset Came = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    // When each title came, as the app's store keeps it; AddAddedTitle notes it.
    public KeptTimes Uses { get; } = new();

    public TimeProvider Time { get; init; } = TimeProvider.System;

    // An app that keeps no such times.
    public bool KeepsNoTimes { get; init; }

    // The installed Steam title with the manifests of these depots, whose files are written with a time from
    // before its last update. It was last updated when Came says.
    public void InstallDepots(params SyntheticDepot[] depots)
    {
        var folder = Folders.InstalledManifestsOf(App);
        Directory.CreateDirectory(folder);
        foreach (var depot in depots)
        {
            depot.WriteTo(Game);
            File.WriteAllBytes(
                Path.Combine(folder, DownloadFolder.ManifestNameOf(depot.Version(App))),
                ManifestFileFormat.Write(depot.Manifest()));
        }

        var manifest = new AppManifest(
            App, "Orchard", SteamFolder, 1, "english", false, Came, 1,
            [.. depots.Select(depot => new AppManifestDepot(depot.DepotId, depot.ManifestId, 1))]);
        Write(Folders.SteamApps, Path.GetFileName(Folders.AppManifestOf(App)), AppManifestText.Write(manifest));
        Date(Game, Came.AddDays(-1));
    }

    // An unfinished update with the manifests of these depots, which has come as far as the phase says.
    public void AddUpdateOf(DownloadPhase phase, params SyntheticDepot[] depots)
    {
        var folder = Folders.DownloadOf(App);
        Directory.CreateDirectory(folder);
        var record = new DownloadRecord
        {
            AppId = App,
            Name = "Orchard",
            InstallFolder = SteamFolder,
            Kind = DownloadKind.Update,
            State = DownloadState.Paused,
            Phase = phase,
            Depots = [.. depots.Select(depot => new DownloadDepot(depot.Version(App), 1))],
        };
        File.WriteAllBytes(Path.Combine(folder, DownloadFolder.RecordName), record.ToBytes());
        foreach (var depot in depots)
        {
            File.WriteAllBytes(
                Path.Combine(folder, DownloadFolder.ManifestNameOf(depot.Version(App))),
                ManifestFileFormat.Write(depot.Manifest()));
        }
    }

    // Gives a file, or every file below a folder, a time of change.
    public static void Date(string path, DateTimeOffset time)
    {
        var files = File.Exists(path) ? [path] : Directory.GetFiles(path, "*", SearchOption.AllDirectories);
        foreach (var file in files)
        {
            File.SetLastWriteTimeUtc(file, time.UtcDateTime);
        }
    }

    // An update of the Steam title that is not finished: its record, and its manifest with the names that it
    // brings, or without one where it has not come so far.
    public void AddUpdate(params string[]? named)
    {
        var version = new DepotVersion(App, Depot, Manifest + 1);
        var folder = Folders.DownloadOf(App);
        Directory.CreateDirectory(folder);
        var record = new DownloadRecord
        {
            AppId = App,
            Name = "Orchard",
            InstallFolder = SteamFolder,
            Kind = DownloadKind.Update,
            State = DownloadState.Paused,
            Depots = [new DownloadDepot(version, 1)],
        };
        File.WriteAllBytes(Path.Combine(folder, DownloadFolder.RecordName), record.ToBytes());
        if (named is not null)
        {
            var data = new DepotManifestData(Depot, version.ManifestId, [.. named.Select(name => new ManifestFile(name, 1, false, []))]);
            File.WriteAllBytes(Path.Combine(folder, DownloadFolder.ManifestNameOf(version)), ManifestFileFormat.Write(data));
        }
    }

    public string AddAddedTitle(string slug = "lantern", string name = "Lantern")
    {
        var id = TitleId.Local(slug);
        AddedTitles.Add(new Title(id, name, InstallState.Installed, LaunchPath.Direct));
        var folder = Path.Combine(PathOf(StorageLayout.Library), id.ToString());
        Write(folder, "lantern.exe");
        Date(folder, Came.AddDays(-1));
        Uses.Keep(id, Came);
        return folder;
    }

    // A title that the app brings, with its files in the app.
    public void AddGameCheck()
    {
        AddedTitles.Add(new Title(GameCheck.Id, "Game check", InstallState.Installed, LaunchPath.Direct) { IsBuiltIn = true });
        Write(Path.Combine(Outside, GameCheck.FolderName), GameCheck.Program);
    }

    // Drive C of a prefix with Windows' folders, the user's, and Valve's client with its data folders.
    public string AddDrive(string prefix = "shared")
    {
        var drive = Path.Combine(PathOf(StorageLayout.Prefixes), prefix, "drive_c");
        Write(drive, "windows/system32/kernel.dll");
        Write(drive, "users/paneport/Documents/slot.sav");
        Write(drive, "users/paneport/AppData/Local/Orchard/settings.ini");
        Write(drive, "Program Files/Tool/tool.exe");
        Write(drive, "Program Files (x86)/Other/other.txt");
        Write(drive, "ProgramData/shared.txt");
        foreach (var secret in Secrets)
        {
            Write(drive, secret);
        }

        return drive;
    }

    // Invented files where Valve's client keeps what it keeps.
    public static readonly string[] Secrets =
    [
        "Program Files (x86)/Steam/config/kept-state.vdf",
        "Program Files (x86)/Steam.paneport-staging/kept-staged.bin",
        "ProgramData/Steam/kept-program.bin",
        .. ValveCacheTable.UserDataFolders.Select(static folder => $"users/paneport/{folder}/kept.bin"),
        "users/other/AppData/Roaming/Steam/kept-roaming.bin",
    ];

    public static async Task<FilePlace> PlaceAsync(FileManager manager, FilePlaceKind kind) =>
        (await manager.PlacesAsync(CancellationToken.None)).First(place => place.Kind == kind);

    public static async Task<FileLocation> LocationAsync(FileManager manager, FilePlaceKind kind, string path = "") =>
        new(await PlaceAsync(manager, kind), path);

    public static async Task<FileItem> ItemAsync(FileManager manager, FilePlaceKind kind, string path)
    {
        var slash = path.LastIndexOf('/');
        var folder = await LocationAsync(manager, kind, slash < 0 ? string.Empty : path[..slash]);
        var listing = await manager.ListAsync(folder, CancellationToken.None);
        return Assert.Single(listing.Items, item => item.Name == path[(slash + 1)..]);
    }

    // Every file and folder below a folder with the hash of its content, so that two equal lists are
    // two equal trees.
    public static IReadOnlyList<string> Describe(string root) => !Directory.Exists(root) ? [] :
    [
        .. Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        })
            .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')
                + (File.Exists(path) ? " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))[..16] : "/"))
            .Order(StringComparer.Ordinal),
    ];

    // What the runs and the shares left.
    public IReadOnlyList<string> StagingEntries() => [.. Describe(Runs), .. Describe(Shares)];

    // Whether copies of a share are still there.
    public bool HoldsShares()
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(Shares).Any();
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    // Deletes the two folders of this workspace and no more: a link in them goes as a link.
    public void Dispose()
    {
        Gate.Dispose();
        SafeTree.DeleteTree(Container);
        SafeTree.DeleteTree(Outside);
    }
}

// The times that the app keeps of each title, held in memory.
internal sealed class KeptTimes : ILastUsedStore
{
    private readonly Dictionary<TitleId, LastUse> _uses = [];

    public event EventHandler? Changed;

    public IReadOnlyDictionary<TitleId, LastUse> Snapshot => _uses;

    public bool ReadFailed { get; set; }

    // Notes that a title came at a time.
    public void Keep(TitleId id, DateTimeOffset arrived, bool isUncertain = false)
    {
        _uses[id] = new LastUse(null, arrived) { ArrivedIsUncertain = isUncertain };
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Lose(TitleId id) => _ = _uses.Remove(id);

    public Task LoadAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task PlayedAsync(TitleId id) => throw new NotSupportedException();

    public Task ArrivedAsync(TitleId id) => throw new NotSupportedException();

    public Task RemovedAsync(TitleId id, PrefixMode? prefix) => throw new NotSupportedException();

    public Task ForgetAsync(IReadOnlyCollection<TitleId> ids) => throw new NotSupportedException();
}

// What the disk of the test does, which differs between the systems that run it.
internal static class DiskOfTheTest
{
    // Whether "a" and "A" are two names, as on the phone's disk. Those of Windows take them for one, so that a test of
    // two such names has nothing to look at there and ends. On Linux it always runs.
    public static bool TellsTheCaseOfNames(FileWorkspace workspace)
    {
        var probe = FileWorkspace.Write(workspace.Outside, "probe");
        var tells = !File.Exists(FileWorkspace.At(workspace.Outside, "PROBE"));
        File.Delete(probe);
        Assert.True(tells || !OperatingSystem.IsLinux());
        return tells;
    }

    // Shuts a folder until the result is disposed. A process with every right reads it all the same, but on Windows.
    public static IDisposable Shut(string folder)
    {
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            Assert.Skip("This user can read every folder.");
        }

        var shut = new ShutFolder(folder);
        Assert.Throws<UnauthorizedAccessException>(() => Directory.GetFileSystemEntries(folder));
        return shut;
    }

    private sealed class ShutFolder : IDisposable
    {
        private readonly string _folder;

        public ShutFolder(string folder)
        {
            _folder = folder;
            Set(isShut: true);
        }

        public void Dispose() => Set(isShut: false);

        private void Set(bool isShut)
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    _folder,
                    isShut ? UnixFileMode.None : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                return;
            }

            // A rule that denies counts for an administrator too, and the owner may always take it away again.
            using var user = WindowsIdentity.GetCurrent();
            var rule = new FileSystemAccessRule(user.User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
            var folder = new DirectoryInfo(_folder);
            var rules = folder.GetAccessControl();
            if (isShut)
            {
                rules.AddAccessRule(rule);
            }
            else
            {
                rules.RemoveAccessRuleSpecific(rule);
            }

            folder.SetAccessControl(rules);
        }
    }
}

// The physical operations, failing the renames with the numbers that a test gives, counted from 1, and
// running a hook at each copy, rename and deletion. The first rename of a run is that of its journal, and the
// last one marks it as done. Another journal in the place of the first counts as a rename too.
internal sealed class FailingOps(
    int[]? failMoves = null,
    Action<int>? beforeCopy = null,
    Action<int>? beforeMove = null,
    Action? afterCopy = null,
    Action? beforeDelete = null,
    Action? beforeDate = null) : IFileOps
{
    private readonly PhysicalFileOps _inner = new();

    public int Moves { get; private set; }

    public int Copies { get; private set; }

    public void Move(string source, string destination)
    {
        Rename();
        _inner.Move(source, destination);
    }

    public void Replace(string source, string destination)
    {
        Rename();
        _inner.Replace(source, destination);
    }

    public long CreateFile(string path, Func<Stream, long> write)
    {
        // A run writes its journal as a draft, which is no copy.
        if (Path.GetFileName(path) == "draft")
        {
            return _inner.CreateFile(path, write);
        }

        beforeCopy?.Invoke(++Copies);
        var written = _inner.CreateFile(path, write);
        afterCopy?.Invoke();
        return written;
    }

    public void CreateDirectory(string path) => _inner.CreateDirectory(path);

    public void SetModified(string path, DateTime modified)
    {
        beforeDate?.Invoke();
        _inner.SetModified(path, modified);
    }

    public void DeleteFile(string path)
    {
        beforeDelete?.Invoke();
        _inner.DeleteFile(path);
    }

    public void DeleteFolder(string path)
    {
        beforeDelete?.Invoke();
        _inner.DeleteFolder(path);
    }

    private void Rename()
    {
        Moves++;
        beforeMove?.Invoke(Moves);
        if (failMoves?.Contains(Moves) == true)
        {
            throw new IOException("The entry could not be renamed.");
        }
    }
}

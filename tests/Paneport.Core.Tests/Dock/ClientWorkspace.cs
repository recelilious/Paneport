// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Dock;

// An app container in a temporary folder with one managed prefix, and package zip files of our own
// content where the downloader would have put them.
internal sealed class ClientWorkspace : IDisposable
{
    public const string Build = "build-1";
    public const string Library = "steamclient64.dll";
    public const string LibraryContent = "MZ library of build 1";

    private readonly TemporaryFolder _folder = new();
    private readonly List<(string Id, List<(string File, byte[] Bytes)> Packages, byte[] Library)> _builds = [];

    private ClientBuildPin? _candidate;

    public ClientWorkspace(bool managed = true)
    {
        Container = _folder.FileOf("container");
        Directory.CreateDirectory(PrefixesFolder);
        if (managed)
        {
            Directory.CreateDirectory(Path.Combine(Prefix, "drive_c"));
            File.WriteAllText(
                Path.Combine(Prefix, TemplateMarker.FileName),
                """{ "schema": 1, "version": 1, "wineRevision": "rev", "replaceOnUpdate": ["drive_c/windows/"] }""");
        }
    }

    public string Container { get; }

    public string Outside => _folder.FileOf("outside");

    public string PrefixesFolder => StorageLayout.PathOf(Container, StorageLayout.Prefixes);

    public string Prefix => Path.Combine(PrefixesFolder, "default");

    public string ProgramFiles => Path.Combine(Prefix, "drive_c", "Program Files (x86)");

    public string Client => Path.Combine(ProgramFiles, "Steam");

    public string Staging => Path.Combine(ProgramFiles, "Steam.paneport-staging");

    public string Marker => Path.Combine(Client, "paneport-client.json");

    public FakeBackupMarks Marks { get; } = new();

    public RecordingLog Log { get; } = new();

    public string BuildFolder(string id = Build) =>
        Path.Combine(StorageLayout.PathOf(Container, StorageLayout.Runtime), "steam-client", id);

    public string ListOf(string id = Build) => Path.Combine(BuildFolder(id), "~unpacked-files.txt");

    // The build that most tests use: two packages, with a library, another program and a data file.
    public static ClientWorkspace WithStandardBuild()
    {
        var workspace = new ClientWorkspace();
        workspace.AddStandardBuild();
        return workspace;
    }

    public void AddStandardBuild() => AddBuild(
        Build,
        LibraryContent,
        new ZipBuilder().Add(Library, LibraryContent).Add("bin/", string.Empty).Add("bin/helper.dll", "MZ helper 1").Add("only-in-1.dll", "MZ only in 1").Build(),
        new ZipBuilder().Add("resource/text.txt", "text 1").Add("empty/", string.Empty).Build());

    public static IReadOnlyList<string> StandardTree { get; } =
    [
        "bin/helper.dll=MZ helper 1",
        "only-in-1.dll=MZ only in 1",
        "resource/text.txt=text 1",
        $"{Library}={LibraryContent}",
    ];

    // Puts a build's packages on storage, pinned as they are.
    public void AddBuild(string id, string library, params byte[][] packages) =>
        _builds.Add((id, Store(id, packages), Encoding.UTF8.GetBytes(library)));

    // Puts the packages of a candidate on storage; the table then holds the candidate only.
    public void AddCandidate(string id, params byte[][] packages) => _candidate = ClientBuildPin.CreateCandidate(
        id,
        [.. Store(id, packages).Select(package => new ClientPackagePin(package.File, package.Bytes.Length, Convert.ToHexStringLower(SHA256.HashData(package.Bytes))))]);

    private List<(string File, byte[] Bytes)> Store(string id, byte[][] packages)
    {
        var named = packages.Select((bytes, index) => ($"package-{index}.zip", bytes)).ToList();
        Directory.CreateDirectory(BuildFolder(id));
        foreach (var (file, bytes) in named)
        {
            File.WriteAllBytes(Path.Combine(BuildFolder(id), file), bytes);
        }

        return named;
    }

    // Takes a build out of the pin table, as a new version of the app does; its files stay on storage.
    public void Unpin(string id) => _builds.RemoveAll(build => build.Id == id);

    public ClientPinTable Table()
    {
        if (_candidate is not null)
        {
            return ClientPinTable.ForCandidate(new Uri("https://updates.example.com/"), _candidate);
        }

        var builds = _builds.Select(build => ChangePins(ClientPinMaker.BuildOf(build.Id, build.Packages, Library, build.Library)));
        var json = $$"""{"schema":1,"updateServer":"https://updates.example.com/","builds":[{{string.Join(",", builds)}}]}""";
        return ClientPinReader.Read(Encoding.UTF8.GetBytes(json)).Table!;
    }

    // Changes the text of a build's pins before the table is read.
    public Func<string, string> ChangePins { get; set; } = pins => pins;

    // Without files of its own a test runs on ones that do not wait for the storage.
    public ClientInstaller Installer(IClientFolderFiles? files = null) =>
        new(Table(), Container, Marks, Log, ClientInstaller.DefaultClientFolder, files ?? new StoppingClientFolderFiles());

    public async Task<ClientInstallResult> InstallAsync(
        string id = Build, IClientFolderFiles? files = null, IProgress<ClientInstallProgress>? progress = null, CancellationToken token = default)
    {
        using var installer = Installer(files);
        return await installer.InstallAsync(id, Prefix, progress, token);
    }

    public async Task<ClientCheckResult> CheckAsync(string id = Build, IClientFolderFiles? files = null, CancellationToken token = default)
    {
        using var installer = Installer(files);
        return await installer.CheckAsync(id, Prefix, token);
    }

    public async Task<ClientInstallResult> StateAsync(string id = Build)
    {
        using var installer = Installer();
        return await installer.GetStateAsync(id, Prefix, CancellationToken.None);
    }

    public string InClient(string relative) => Path.Combine(Client, relative.Replace('/', Path.DirectorySeparatorChar));

    public void WriteInClient(string relative, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(InClient(relative))!);
        File.WriteAllText(InClient(relative), content);
    }

    // The files that the client wrote itself, in every place that must be left alone.
    public static IReadOnlyList<string> OwnFiles { get; } =
    [
        "config/DialogConfig.vdf=config",
        "steamapps/common/Game/game.exe=MZ game",
        "steamapps/libraryfolders.vdf=folders",
        "userdata/1/remote/save.dat=save",
        "userdata/1/remote/tool.dll=MZ tool",
        "written.log=log",
    ];

    public void WriteOwnFiles()
    {
        foreach (var file in OwnFiles)
        {
            var parts = file.Split('=');
            WriteInClient(parts[0], parts[1]);
        }
    }

    // Every file of the client folder as "path=content", without the marker, in path order.
    public IReadOnlyList<string> ClientTree() => [.. TreeOf(Client).Where(line => !line.StartsWith("paneport-client.json=", StringComparison.Ordinal))];

    public static IReadOnlyList<string> TreeOf(string root) => !Directory.Exists(root)
        ? []
        : [.. Sorted(new PhysicalPrefixFiles().List(root)
            .Where(entry => entry.Kind == PrefixEntryKind.File)
            .Select(entry => $"{entry.Path}={File.ReadAllText(Path.Combine(root, entry.Path))}"))];

    public static IEnumerable<string> Sorted(IEnumerable<string> lines) => lines.OrderBy(line => line, StringComparer.Ordinal);

    // Everything in the container with its content, to show that a call changed nothing.
    public IReadOnlyList<string> Everything() =>
    [
        .. new PhysicalPrefixFiles().List(Container).Select(entry =>
            entry.Kind == PrefixEntryKind.File
                ? $"{entry.Path}={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Container, entry.Path))))}"
                : $"{entry.Path} {entry.Kind}"),
    ];

    public void Dispose() => _folder.Dispose();
}

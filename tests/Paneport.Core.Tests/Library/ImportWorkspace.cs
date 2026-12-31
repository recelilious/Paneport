// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

// An app container in a temporary folder with the storage layout, an importer and a library over
// it, a bundled snapshot that a test may add titles to, and folders of synthetic game files.
internal sealed class ImportWorkspace : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly string _bundledFolder;

    public ImportWorkspace()
    {
        Root = Path.Combine(_folder.Path, "container");
        _bundledFolder = Path.Combine(_folder.Path, "bundled");
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(_bundledFolder);
        Storage = new StorageBootstrap(Root, new PhysicalFileSystem(), Marks, Log);
        Storage.Run();
        Device = new DeviceLayerStore(Storage.PathOf(StorageLayout.Compat));
        var library = new LibraryFolders(Storage.PathOf(StorageLayout.Library), Storage.PathOf(StorageLayout.Downloads));
        Compat = new CompatDatabase(
            new BundledSnapshot(_bundledFolder), Device, UserDefaults, new InstalledSteamFactsSource(new PhysicalFileSystem(), library));
        Presets = new ControlPresetStore(Storage.PathOf(StorageLayout.Controls), new PhysicalFileSystem(), Log);
        StartAgain();
    }

    // Another start of the app over the same container, with a new importer and library, or of an app that was built
    // without the check program.
    [MemberNotNull(nameof(Importer), nameof(Library))]
    public void StartAgain(bool bringsGameCheck = true)
    {
        Importer?.Dispose();
        Importer = new GameImporter(
            Root, Storage, Compat, _ => FreeSpace?.Invoke() ?? FreeBytes, Log, Hold, presets: Presets,
            gameCheckFolder: bringsGameCheck ? GameCheckFolder : null);
        Library = new ImportedLibrary(Compat, Importer, Log);
    }

    public string Root { get; }

    public RecordingLog Log { get; } = new();

    // The hold that the importer takes for a copy.
    public RecordingHold Hold { get; } = new();

    public FakeBackupMarks Marks { get; } = new();

    public StorageBootstrap Storage { get; }

    public DeviceLayerStore Device { get; }

    public CompatDatabase Compat { get; }

    // What the user chose for all titles.
    public FakeUserDefaultsStore UserDefaults { get; } = new();

    // The same database as an app on a phone of that language has, over the same files.
    public CompatDatabase CompatOnPhone(string language) => new(
        new BundledSnapshot(_bundledFolder), Device, UserDefaults, phoneLanguage: language);

    // The folder of the bundled entries, which a test may write steam-<app ID>.json files to.
    public string BundledFolder => _bundledFolder;

    // The user's own control presets.
    public ControlPresetStore Presets { get; }

    // The folder of the app that holds the check program, once BringGameCheck wrote it.
    public string GameCheckFolder => Path.Combine(_folder.Path, "bundle", GameCheck.FolderName);

    public GameImporter Importer { get; private set; }

    public ImportedLibrary Library { get; private set; }

    public long? FreeBytes { get; set; } = long.MaxValue / 2;

    // What the volume says at the time of a look, in place of FreeBytes.
    public Func<long>? FreeSpace { get; set; }

    // How often the library folder was marked as excluded from backup.
    public int LibraryMarks =>
        Marks.Marks.GetValueOrDefault(
            Storage.PathOf(StorageLayout.Library).Replace(Path.DirectorySeparatorChar, '/'));

    // A link to a folder: a junction on Windows, where a symbolic link needs a privilege, and a
    // symbolic link elsewhere.
    public static void LinkFolder(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    // Keeps the files of a folder from being deleted: Windows by an open file, the others by the folder's mode.
    public static IDisposable HoldFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(Directory.EnumerateFiles(folder).First(), FileMode.Open, FileAccess.Read, FileShare.None);
        }

        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new HeldFolder(folder);
    }

    // A folder of synthetic files below Documents/Import.
    public string InImport(string name, string kind) => Write(Path.Combine(Importer.ImportFolder, name), kind);

    // A folder of synthetic files outside the container, as the document picker gives one.
    public string Outside(string name, string kind) => Write(Path.Combine(_folder.Path, "outside", name), kind);

    // A program that the user added under the check program's name to an app without it, which gave it that identity.
    public async Task<TitleId> AddUnderTheCheckProgramsNameAsync()
    {
        StartAgain(bringsGameCheck: false);
        var id = await ImportAsync("Paneport check", "clean");
        StartAgain();
        Assert.Equal(GameCheck.Id, id);
        return id;
    }

    // What a copy leaves when the app ends in the middle of it: its staging folder with some files.
    public string LeaveInterruptedCopy(string slug) =>
        Write(Path.Combine(Storage.PathOf(StorageLayout.Library), ".staging-local-" + slug), "clean");

    public async Task<TitleId> ImportAsync(string name, string kind)
    {
        var candidate = await Importer.InspectAsync(InImport(name, kind), CancellationToken.None);
        return await Importer.ImportAsync(candidate, SyntheticFolder.MainProgram, name, null, CancellationToken.None);
    }

    // Adds a second clean program to an imported title, a 32-bit one, as a game's own launcher can be.
    public string AddProgram(TitleId id, string relative)
    {
        var file = Path.Combine(Importer.InstallFolderOf(id), relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new SyntheticImage { Machine = 0x014C }.Build());
        return file;
    }

    public async Task<LaunchDecision> DecisionAsync(TitleId id) =>
        (await Compat.LoadAsync(id, CancellationToken.None)).Effective.Launch;

    public void Review(string id, string json) =>
        File.WriteAllText(Path.Combine(_bundledFolder, id + ".json"), json);

    // Writes a build of the check program, as the app ships it, and returns its hash. Each build number gives another file.
    public string BringGameCheck(int build = 1)
    {
        var image = new SyntheticImage();
        for (var section = 1; section < build; section++)
        {
            image.ExtraSections.Add($".build{section}");
        }

        var bytes = image.Build();
        Directory.CreateDirectory(GameCheckFolder);
        File.WriteAllBytes(Path.Combine(GameCheckFolder, GameCheck.Program), bytes);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    // The reviewed entry of the check program with that hash, without which the program does not start.
    public void ReviewGameCheck(string hash)
    {
        var entry = new TitleEntry
        {
            Id = new TitleEntryId { Slug = GameCheck.Id.Slug!, ExeSha256 = [hash] },
            Name = "Game check",
            Executable = new ExecutableSpec { Path = GameCheck.Program },
            Drm = new DrmClassification { Ceg = CegStatus.No },
            Rating = CompatRating.Untested,
        };
        Review(GameCheck.Id.ToString(), Encoding.UTF8.GetString(TitleEntryJson.Write(entry, CompatLayer.Bundled)));
    }

    public string[] Staging() => Folders(".staging-*");

    public string[] Installed() => Folders("local-*");

    public void Dispose()
    {
        Importer.Dispose();
        Presets.Dispose();
        Device.Dispose();
        _folder.Dispose();
    }

    private sealed class HeldFolder(string folder) : IDisposable
    {
        public void Dispose()
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }

    // Counts how often a copy took its hold and how many holds are taken now.
    internal sealed class RecordingHold : ICopyHold, IDisposable
    {
        public int Taken { get; private set; }

        public int Held { get; private set; }

        public IDisposable Begin()
        {
            Taken++;
            Held++;
            return this;
        }

        public void Dispose() => Held--;
    }

    private string[] Folders(string pattern) =>
        Directory.GetDirectories(Storage.PathOf(StorageLayout.Library), pattern);

    private static string Write(string folder, string kind)
    {
        SyntheticFolder.Write(folder, kind);
        return folder;
    }
}

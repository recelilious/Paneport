// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using System.Text;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;

namespace Paneport.DeviceTest.NativePages;

// The invented files that the pictures and the walk of the file manager show, in the container of the sample games:
// a Steam title with its app manifest, a drive C, and in Imported a folder, an archive, a picture and a text. And
// iOS's pages in place of the real ones, which give nothing and show nothing, so that no walk waits for a tap.
internal static class SampleFiles
{
    public const string Folder = "Maps";
    public const string Archive = "mod-pack.zip";
    public const string Picture = "harbor map.png";
    public const string Text = "notes.txt";

    // A PNG of one gray point.
    private const string Point =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAACklEQVR4nGNoAAAAggCBd81ytgAAAABJRU5ErkJggg==";

    public static IFilePages Pages() => new SilentPages();

    public static FileManager Create(
        string container,
        ILibraryService added,
        GameImporter importer,
        ISteamLibrary steam,
        SamplePhone phone,
        FileWorkGate gate,
        ILog log)
    {
        Write(container);
        return new FileManager(new FileManagerOptions
        {
            ContainerRoot = container,
            Storage = new StorageBootstrap(container, new PhysicalFileSystem(), new SampleRuntime(), log),
            AddedTitles = added,
            AddedFolderOf = importer.InstallFolderOf,
            SteamLibrary = steam,
            GameRuns = phone.WaitsOrRuns,
            Gate = gate,
            FreeBytes = _ => phone.FreeBytes,
            Log = log,
        });
    }

    private static void Write(string container)
    {
        var library = new LibraryFolders(
            StorageLayout.PathOf(container, StorageLayout.Library),
            StorageLayout.PathOf(container, StorageLayout.Downloads));
        var name = SampleTitles.First;
        var game = library.InstallFolderOf(name);
        foreach (var file in (string[])["Lantern.exe", "data/pack.pak", "saves/slot1.sav", "saves/slot2.sav"])
        {
            Put(game, file, file);
        }

        Put(game, "settings.ini", "volume=7\n");
        Put(
            library.SteamApps,
            Path.GetFileName(library.AppManifestOf(SampleTitles.FirstAppId)),
            $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{SampleTitles.FirstAppId}\"\n\t\"name\"\t\t\"{name}\"\n"
            + $"\t\"StateFlags\"\t\t\"4\"\n\t\"installdir\"\t\t\"{name}\"\n}}\n");

        var prefixes = StorageLayout.PathOf(container, StorageLayout.Prefixes);
        var drive = Path.Combine(prefixes, PrefixNames.Shared, "drive_c");
        Put(drive, "windows/system32/sample.dll", "sample");
        Put(drive, "users/paneport/Documents/slot.sav", "sample");

        var imported = StorageLayout.PathOf(container, StorageLayout.Import);
        Directory.CreateDirectory(Path.Combine(imported, Folder));
        Put(imported, Text, "Copper key: under the third bench.\n");
        File.WriteAllBytes(Path.Combine(imported, Picture), Convert.FromBase64String(Point));
        using (var archive = ZipFile.Open(Path.Combine(imported, Archive), ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("lamps.txt").Open(), Encoding.UTF8);
            writer.Write("sample");
        }

        Directory.CreateDirectory(Path.Combine(StorageLayout.PathOf(container, StorageLayout.Saves), "2026-12-20"));
    }

    private static void Put(string folder, string path, string content)
    {
        var file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private sealed class SilentPages : IFilePages
    {
        public Task<IPickedFiles?> PickAsync() => Task.FromResult<IPickedFiles?>(null);

        public Task ShareAsync(IReadOnlyList<string> paths, Action read)
        {
            read();
            return Task.CompletedTask;
        }

        public Task PreviewAsync(string path) => Task.CompletedTask;
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core;
using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Storage;

namespace Paneport.DeviceTest.NativePages;

// Games over invented files in a folder that is made afresh at each launch: what the pages of a title read, save,
// add and remove there is real, and a start goes to SampleRuntime, where nothing runs.
internal static class SampleGames
{
    private const long FreeBytes = 64_000_000_000;
    private const string RecordsFolderName = "sessions";

    public static GameServices Create(
        AppServices running,
        SamplePhone phone,
        JitFlow jit,
        string folder,
        ISettingsStore settings,
        IUserDefaultsStore userDefaults,
        IUiDispatcher dispatcher)
    {
        var games = running.Games ?? throw new InvalidOperationException("The app has no games.");
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        var container = Path.Combine(folder, "container");
        var reviewed = Path.Combine(folder, "reviewed");
        Directory.CreateDirectory(container);
        Directory.CreateDirectory(reviewed);
        var runtime = new SampleRuntime();
        var storage = new StorageBootstrap(container, new PhysicalFileSystem(), runtime, running.Log);
        storage.Run();
        var own = storage.PathOf(StorageLayout.Compat);
        var compat = new CompatDatabase(new BundledSnapshot(reviewed), new DeviceLayerStore(own), userDefaults);
        var importer = new GameImporter(container, storage, compat, _ => FreeBytes, running.Log);

        SaveTheSteamTitle(reviewed, own);
        SaveTheAddedProgram(importer, own);
        AddWaitingFolders(importer.ImportFolder);
        var controller = new GameSessionController(
            compat,
            importer,
            phone,
            jit,
            runtime,
            runtime,
            runtime,
            settings,
            Path.Combine(folder, "shaders"),
            dispatcher,
            phone,
            running.Log);
        var records = new SessionRecordStore(Path.Combine(folder, RecordsFolderName), running.Log);
        return new GameServices
        {
            Compat = compat,
            Importer = importer,
            Controller = controller,
            Monitor = new SessionMonitor(
                controller,
                new SampleFrames(),
                new MemoryWatch(phone, running.Log),
                phone,
                running.Diagnostics.Device,
                running.Diagnostics.Build,
                [],
                records,
                dispatcher,
                phone,
                running.Log,
                Timeout.InfiniteTimeSpan),
            Records = records,
            Input = games.Input,
            Exit = phone,
            Picker = games.Picker,
            CreateRedactor = games.CreateRedactor,
        };
    }

    // The record of a game that iOS ended, most likely because the memory ran out: it stops while the app was in
    // front, and nothing in it says how the game ended.
    public static void LeaveACutRecord(string folder, DateTimeOffset now)
    {
        var records = Path.Combine(folder, RecordsFolderName);
        Directory.CreateDirectory(records);
        File.WriteAllLines(
            Path.Combine(records, $"{now.AddDays(-1).UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{SampleTitles.AddedId}.jsonl"),
            [
                """{"type":"session","format":1}""",
                """{"type":"app","s":0,"state":"active"}""",
                """{"type":"memory","s":900,"footprintMiB":5900,"limitMiB":6144}""",
            ]);
    }

    // It starts directly, with a resolution from its review and a limit that the player set. It has been started, so
    // that the Windows files that it used are noted.
    private static void SaveTheSteamTitle(string reviewed, string own)
    {
        var id = new TitleEntryId { SteamAppId = SampleTitles.FirstAppId, Slug = "paper-lantern-bay" };
        Save(reviewed, CompatLayer.Bundled, new TitleEntry
        {
            Id = id,
            Name = SampleTitles.First,
            Executable = new ExecutableSpec { Path = "Lantern.exe" },
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { Ceg = CegStatus.No },
            Rating = CompatRating.Perfect,
            Graphics = new GraphicsSettings { RenderScale = 0.8 },
        });
        Save(own, CompatLayer.Device, new TitleEntry
        {
            Id = id,
            Drm = new DrmClassification { SteamApi = false, SteamStub = false, Ceg = CegStatus.Unknown },
            Graphics = new GraphicsSettings { FrameRateCap = 60 },
            Prefix = PrefixMode.Shared,
        });
    }

    // Its folder holds two programs, and the player has not said yet that it has no copy protection.
    private static void SaveTheAddedProgram(GameImporter importer, string own)
    {
        // Long, as some engines name their programs, so that the picture shows how it wraps.
        const string Program = "TinKettleWorkshop-Win64-Shipping.exe";
        var folder = importer.InstallFolderOf(SampleTitles.AddedId);
        var bytes = AddProgram(folder, Program);
        AddProgram(folder, "Tools/PatternEditor.exe");
        Save(own, CompatLayer.Device, new TitleEntry
        {
            Id = new TitleEntryId
            {
                Slug = SampleTitles.AddedId.Slug!,
                ExeSha256 = [Convert.ToHexStringLower(SHA256.HashData(bytes))],
            },
            Name = SampleTitles.AddedName,
            Executable = new ExecutableSpec { Path = Program },
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { SteamApi = false, SteamStub = false, Ceg = CegStatus.Unknown },
        });
    }

    private static void AddWaitingFolders(string importFolder)
    {
        var first = Path.Combine(importFolder, SampleTitles.WaitingFolder);
        AddProgram(first, "Harbor Editor.exe");
        AddProgram(first, $"{SampleTitles.WaitingFolder}.exe");
        AddProgram(first, "unins000.exe");

        // A file without contents takes no room on the disk, whatever its size.
        using (var data = File.Create(Path.Combine(first, "harbor.pak")))
        {
            data.SetLength(1_240_000_000);
        }

        AddProgram(Path.Combine(importFolder, "Plum Engine"), "Plum.exe");
    }

    private static byte[] AddProgram(string folder, string path)
    {
        var file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var bytes = new SyntheticImage().Build();
        File.WriteAllBytes(file, bytes);
        return bytes;
    }

    private static void Save(string folder, CompatLayer layer, TitleEntry entry) =>
        File.WriteAllBytes(Path.Combine(folder, $"{entry.Id.ToTitleId()}.json"), TitleEntryJson.Write(entry, layer));
}

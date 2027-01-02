// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Files;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Receiving;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.IOS;

namespace Paneport.DeviceTest.NativePages;

// Games over invented files in a folder that is made afresh at each launch: what the pages of a
// title read, save, add and remove there is real, and a start goes to SampleRuntime, where nothing
// runs. With a screen, a started game shows on it as the app shows one, with the menu, the
// on-screen controls and the input. With Steam titles of its own, those pages offer a start without
// Steam, and that start goes the same way. On a browser engine, no started game shows a picture.
internal static class SampleGames
{
    private const string RecordsFolderName = "sessions";

    public static GameServices Create(
        AppServices running,
        SamplePhone phone,
        JitFlow jit,
        string folder,
        ISettingsStore settings,
        IUserDefaultsStore userDefaults,
        IUiDispatcher dispatcher,
        FileWorkGate gate,
        Func<RootViewController?>? screen,
        SampleSteamGames? steamGames,
        bool onAnEngine)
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
        var runtime = new SampleRuntime(phone);
        var storage = new StorageBootstrap(container, new PhysicalFileSystem(), runtime, running.Log);
        storage.Run();
        var own = storage.PathOf(StorageLayout.Compat);
        var compat = new CompatDatabase(new BundledSnapshot(reviewed), new DeviceLayerStore(own), userDefaults);
        var presets = new ControlPresetStore(
            storage.PathOf(StorageLayout.Controls), new PhysicalFileSystem(), running.Log);
        phone.Presets = presets;
        var importer = new GameImporter(
            container, storage, compat, _ => phone.FreeBytes, running.Log, presets: presets,
            gameCheckFolder: Path.Combine(folder, GameCheck.FolderName));

        SaveTheGameCheck(reviewed, Path.Combine(folder, GameCheck.FolderName));
        _ = importer.PlaceGameCheckAsync();
        SaveTheSteamTitle(reviewed, own);
        steamGames?.Save(compat, reviewed, own, Path.Combine(folder, "steam"));
        SaveTheAddedProgram(importer, own);
        if (onAnEngine)
        {
            // An empty file with the name of NW.js's own.
            File.WriteAllBytes(Path.Combine(importer.InstallFolderOf(SampleTitles.AddedId), "nw.dll"), []);
        }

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
            running.Log,
            frames: onAnEngine ? new NoPicture() : null,
            steam: steamGames,
            ownPresets: presets);
        var records = new SessionRecordStore(Path.Combine(folder, RecordsFolderName), running.Log);
        var monitor = new SessionMonitor(
            controller,
            new SampleFrames(phone),
            new MemoryWatch(phone, running.Log),
            phone,
            running.Diagnostics.Device,
            running.Diagnostics.Build,
            [],
            records,
            dispatcher,
            phone,
            running.Log,
            Timeout.InfiniteTimeSpan);
        var input = games.Input;
        if (screen is not null)
        {
            phone.Input = new SampleInput();
            var router = new GameInputRouter(phone.Input, phone, DeviceGameInput.RunLater);
            var keyboard = new GameKeyboard(router, TimeProvider.System, DeviceGameInput.RunLater);
            var kept = new TitlePlaySettings(compat, running.Log, presets, settings);
            input = router;

            // What is plugged into the Mac goes to a router of its own, because it must not change a picture. The
            // simulated iPhone of GitHub's Mac has a controller, which would take the on-screen controls away.
            var capture = new GameInputCapture(
                new GameInputRouter(new Nowhere(), phone, DeviceGameInput.RunLater), running.Log);

            // A Mac under load can take long to answer the first questions about controllers (input.md section 11).
            runtime.Ready = Task.Run(capture.Prepare);
            runtime.Screen = new DeviceGameScreen(
                screen,
                () => new GameOverlayViewModel(
                    controller, monitor, router, keyboard, kept, clipboard: new DeviceClipboard()),
                () => monitor,
                new DeviceGameInput(router, capture, new AppLifecycle()),
                running.Log);
        }

        return new GameServices
        {
            Compat = compat,
            Importer = importer,
            Controller = controller,
            Monitor = monitor,
            Records = records,
            Input = input,
            Exit = phone,
            Picker = games.Picker,
            CreateRedactor = games.CreateRedactor,
            FileReceiver = new FileReceiver(new FileReceiverOptions
            {
                ContainerRoot = container,
                Storage = storage,
                Gate = gate,
                GameRuns = static () => false,
                FreeBytes = _ => phone.FreeBytes,
                Address = phone,
                Dispatcher = dispatcher,
                Time = TimeProvider.System,
                Log = running.Log,
                Presence = new DevicePresence(phone.Lifecycle),
                Awake = ScreenAwake.Shared,
            }),
        };
    }

    // The folder that a start of a title in Windows files of its own leaves.
    public static void AddOwnWindowsFiles(GameImporter importer, TitleId id)
    {
        var container = Path.GetDirectoryName(Path.GetDirectoryName(importer.ImportFolder))!;
        Directory.CreateDirectory(
            Path.Combine(StorageLayout.PathOf(container, StorageLayout.Prefixes), id.ToString(), "drive_c"));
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

    // The title that the app brings. The simulator has no Windows program, so an invented file is in its place. It is
    // not the file of the other programs: an import knows a reviewed program by its hash, and refuses this one.
    private static void SaveTheGameCheck(string reviewed, string folder)
    {
        var bytes = AddProgram(folder, GameCheck.Program, behind: 1);
        Save(reviewed, CompatLayer.Bundled, new TitleEntry
        {
            Id = new TitleEntryId
            {
                Slug = GameCheck.Id.Slug!,
                ExeSha256 = [Convert.ToHexStringLower(SHA256.HashData(bytes))],
            },
            Name = "Game check",
            Executable = new ExecutableSpec { Path = GameCheck.Program },
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { Ceg = CegStatus.No },
            Rating = CompatRating.Untested,
        });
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

    // Its folder holds two programs.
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

    internal static byte[] AddProgram(string folder, string path, params byte[] behind)
    {
        var file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        byte[] bytes = [.. new SyntheticImage().Build(), .. behind];
        File.WriteAllBytes(file, bytes);
        return bytes;
    }

    internal static void Save(string folder, CompatLayer layer, TitleEntry entry) =>
        File.WriteAllBytes(Path.Combine(folder, $"{entry.Id.ToTitleId()}.json"), TitleEntryJson.Write(entry, layer));

    // No picture ever comes.
    private sealed class NoPicture : IFrameSource
    {
        public FrameRead Read(ulong from, ulong[] timesNs) => new(0, 0, 0);

        public FrameLimit ReadLimit() => default;

        public void SetHeatCaps(HeatCaps caps)
        {
        }
    }

    // No game takes the input.
    private sealed class Nowhere : IInputSink
    {
        public void Submit(ReadOnlySpan<InputEvent> events)
        {
        }
    }
}

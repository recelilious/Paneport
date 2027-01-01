// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Library;

// A temporary container with the folders of the Steam library and everything that a SteamLibrary
// needs, made of fakes: a clock that the test moves, a content server, a library source, a Steam
// service, the user's defaults, a log and free space that the test sets. Not a test itself. A test starts
// libraries over it; starting a second one after dropping the first plays the next start of an app
// that was ended.
internal sealed class LibraryWorkspace : IAsyncDisposable
{
    public const uint AppId = 4_100_000_100;
    public const uint OtherAppId = 4_100_000_200;

    private readonly TemporaryFolder _folder = new();
    private readonly List<SteamLibrary> _libraries = [];
    private long _free = long.MaxValue / 2;
    private bool _hasFree = true;
    private int _marks;
    private readonly DeviceLayerStore _device;

    public LibraryWorkspace()
    {
        Root = _folder.Path;
        Folders = new LibraryFolders(System.IO.Path.Combine(Root, "library"), System.IO.Path.Combine(Root, "downloads"));
        CacheFolder = System.IO.Path.Combine(Root, "cache");
        Directory.CreateDirectory(Root);
        _device = new DeviceLayerStore(System.IO.Path.Combine(Root, "compat"));
        Compat = new CompatDatabase(new BundledSnapshot(System.IO.Path.Combine(Root, "bundled")), _device, UserDefaults);
    }

    public string Root { get; }

    public LibraryFolders Folders { get; }

    public string CacheFolder { get; }

    public ManualClock Clock { get; } = new();

    public FakeContentServer Server { get; } = new();

    public FakeLibrarySource Source { get; } = new();

    public FakeSteamService Steam { get; } = new();

    // What the user chose for all titles.
    public FakeUserDefaultsStore UserDefaults { get; } = new();

    // The database that gives an install its language, over entries of which there are none.
    public CompatDatabase Compat { get; private set; }

    // The next library is one of an app on a phone of that language.
    public void SetPhoneLanguage(string language) => Compat = new CompatDatabase(
        new BundledSnapshot(System.IO.Path.Combine(Root, "bundled")), _device, UserDefaults, phoneLanguage: language);

    public RecordingLog Log { get; } = new();

    // The file system of the small files. A test replaces it to make one of them fail.
    public IFileSystem Files { get; set; } = new PhysicalFileSystem();

    public FakeBackgroundTask Background { get; } = new();

    // How often the backup marks were renewed.
    public int Marks => Volatile.Read(ref _marks);

    // The free space that the library sees, or null for a system that gives none.
    public long? Free
    {
        get => Volatile.Read(ref _hasFree) ? Volatile.Read(ref _free) : null;
        set
        {
            Volatile.Write(ref _free, value ?? 0);
            Volatile.Write(ref _hasFree, value is not null);
        }
    }

    // A depot of two files: five chunks and three chunks, and an empty folder.
    public static SyntheticDepot Game(ulong manifestId = 1, int seed = 1) =>
        new SyntheticDepot(SyntheticDepot.DefaultDepotId, manifestId)
            .AddFile("bin\\game.exe", 4500, seed)
            .AddFile("data\\a.pak", 2500, seed + 1)
            .AddFolder("empty");

    // A depot of two files whose seven chunks all have 1000 bytes, so that the bytes written say how
    // many chunks are written.
    public static SyntheticDepot Even(ulong manifestId = 1) =>
        new SyntheticDepot(SyntheticDepot.DefaultDepotId, manifestId)
            .AddFile("bin\\game.exe", 4000, seed: 1)
            .AddFile("data\\a.pak", 3000, seed: 2);

    public static SteamOwnedApp AppOf(uint appId, string name, string folder, uint build, params SyntheticDepot[] depots) =>
        FakeLibrarySource.App(appId, name, folder, build, depots);

    // Offers a depot on the content server and makes the app of a test known to the source.
    public SteamOwnedApp Offer(SyntheticDepot depot, uint appId = AppId, string name = "Lantern Test App", string folder = "Lantern Test App", uint build = 100)
    {
        Server.Add(depot);
        var app = AppOf(appId, name, folder, build, depot);
        Source.Apps = [.. Source.Apps.Where(other => other.AppId != appId), app];
        return app;
    }

    // A reviewed entry of an app that names its language.
    public void Review(uint appId, string locale)
    {
        var folder = System.IO.Path.Combine(Root, "bundled");
        Directory.CreateDirectory(folder);
        var entry = new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = appId, Slug = "lantern" },
            Name = "Lantern Test App",
            Play = new() { Locale = locale },
        };
        File.WriteAllBytes(
            System.IO.Path.Combine(folder, $"steam-{appId}.json"), TitleEntryJson.Write(entry, CompatLayer.Bundled));
    }

    public void LogOn() =>
        Steam.Status = new SteamSessionStatus(SteamSessionState.LoggedOn, true, SteamTransport.WebSocket, null);

    public void SetSession(SteamSessionState state) =>
        Steam.Status = new SteamSessionStatus(state, true, SteamTransport.WebSocket, null);

    public SteamLibrary Create(Func<CommitStep, CancellationToken, Task>? commitHook = null, bool withBackground = false)
    {
        var library = new SteamLibrary(new SteamLibraryOptions
        {
            Folders = Folders,
            Files = Files,
            CacheFolder = CacheFolder,
            Source = Source,
            Content = Server,
            Steam = Steam,
            Compat = Compat,
            FreeBytes = _ => Free,
            MarkBackups = () => Interlocked.Increment(ref _marks),
            Time = Clock,
            Log = Log,
            Background = withBackground ? Background : null,
            CommitHook = commitHook,
        });
        _libraries.Add(library);
        return library;
    }

    // Creates a library, says that the app is open and starts it.
    public async Task<SteamLibrary> StartAsync(Func<CommitStep, CancellationToken, Task>? commitHook = null, bool withBackground = false, bool foreground = true)
    {
        var library = Create(commitHook, withBackground);
        library.SetForeground(foreground);
        await library.StartAsync(CancellationToken.None);
        return library;
    }

    public string InstallFolder(string name = "Lantern Test App") => Folders.InstallFolderOf(name);

    public string DownloadFolder(uint appId = AppId) => Folders.DownloadOf(appId);

    public async ValueTask DisposeAsync()
    {
        foreach (var library in _libraries)
        {
            await library.DisposeAsync();
        }

        _device.Dispose();
        _folder.Dispose();
    }
}

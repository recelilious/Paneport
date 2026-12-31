// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Launch;

// The path of a Steam title from the sync to the launch request with the real parts, joined as the
// iOS head joins them (src/Paneport.iOS/CompositionRoot.cs): one container on the disk, and over it
// the runs of the app, one after the other. Only Steam, its content servers, the host and the
// session are fakes. It uses public members of Paneport.Core alone, because the UI tests link it.
// Not a test itself.
internal sealed class SteamFlow : IAsyncDisposable
{
    public const uint AppId = 4_100_000_100;
    public const string Name = "Lantern Test App";

    // The main program as a depot manifest names it and as a compatibility entry does.
    public const string DepotProgram = "bin\\game.exe";
    public const string EntryProgram = "bin/game.exe";

    // The bytes of every chunk, and of a made-up program file.
    public const int ChunkSize = 2048;

    private readonly List<SteamFlowRun> _runs = [];

    // A UI test gives the services that its shell shows, so that the pages and the parts share them.
    public SteamFlow(FakeServices? services = null)
    {
        services ??= new FakeServices();
        Steam = services.Steam;
        Settings = services.Settings;
        Dispatcher = services.Dispatcher;
        Folders = new LibraryFolders(
            Workspace.Storage.PathOf(StorageLayout.Library), Workspace.Storage.PathOf(StorageLayout.Downloads));
    }

    // The container with the compatibility database.
    public ImportWorkspace Workspace { get; } = new();

    public LibraryFolders Folders { get; }

    public FakeContentServer Server { get; } = new();

    public FakeLibrarySource Source { get; } = new();

    public FakeSteamService Steam { get; }

    public FakeSettingsStore Settings { get; }

    public ManualClock Clock { get; } = new();

    public FakeUiDispatcher Dispatcher { get; }

    public string InstallFolder => Folders.InstallFolderOf(Name);

    // The files of the title: the main program, a library and an archive, none with a Steam marker.
    // Every chunk is as large as the others and belongs to one file. So the written bytes tell how many
    // chunks are written, whichever the workers fetch first.
    public static SyntheticDepot Clean(ulong manifestId = 1) =>
        new SyntheticDepot(SyntheticDepot.DefaultDepotId, manifestId)
            .AddFile(DepotProgram, Image(isDll: false), ChunkSize)
            .AddFile("bin\\engine.dll", Image(isDll: true), ChunkSize)
            .AddFile("data\\a.pak", 3 * ChunkSize, seed: (int)manifestId, chunkSize: ChunkSize);

    // The next version of the title, which ships the Steam API library.
    public static SyntheticDepot WithSteamApi(ulong manifestId = 2) =>
        Clean(manifestId).AddFile("bin\\plugins\\steam_api64.dll", Image(isDll: true), ChunkSize);

    // Offers a version of the title: its content on the servers and its app in the account's library.
    public void Offer(
        SyntheticDepot depot, uint build, uint appId = AppId, string name = Name, SteamAppFacts? facts = null)
    {
        Server.Add(depot);
        var offered = FakeLibrarySource.App(appId, name, name, build, depot) with { Facts = facts };
        Source.Apps = [.. Source.Apps.Where(app => app.AppId != appId), offered];
    }

    // The reviewed record of the title, without which no Steam title starts directly.
    public void Review(string program = EntryProgram)
    {
        var entry = new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "lantern-test-app" },
            Name = Name,
            Executable = new ExecutableSpec { Path = program, Arguments = ["-windowed"] },
            Drm = new DrmClassification { Ceg = CegStatus.No },
        };
        Workspace.Review($"steam-{AppId}", System.Text.Encoding.UTF8.GetString(TitleEntryJson.Write(entry, CompatLayer.Bundled)));
    }

    public void LogOn()
    {
        Steam.SignInState = SteamSignInState.SignedIn;
        Steam.Status = new SteamSessionStatus(SteamSessionState.LoggedOn, true, SteamTransport.WebSocket, null);
    }

    // Starts the app over the container. The caller has ended the run before it.
    public async Task<SteamFlowRun> StartAsync()
    {
        var run = new SteamFlowRun(this);
        _runs.Add(run);
        run.Library.SetForeground(true);
        await run.Library.StartAsync(CancellationToken.None);
        return run;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var run in _runs)
        {
            await run.DisposeAsync();
        }

        Workspace.Dispose();
    }

    internal static byte[] Image(bool isDll)
    {
        var image = new SyntheticImage { IsDll = isDll };
        image.Imports.Add("KERNEL32.dll");
        return image.Build();
    }
}

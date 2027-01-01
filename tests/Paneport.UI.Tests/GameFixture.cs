// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;

namespace Paneport.UI.Tests;

// The game services as a head composes them, over a temporary container, synthetic game files and
// fakes for the host, the session and the input.
internal sealed class GameFixture : IDisposable
{
    // A steamSource gives the launch flow the Steam side that Steam titles start through; without it a
    // Steam title is refused as the build of a head with no Steam library would.
    // With dock, the flow also has the Dock path of docs/design/dock-host.md section 4.
    // With closer, Quit asks the game to close first.
    // With workspace, the flow is that of an app over a container that a test has prepared.
    public GameFixture(
        bool steamSource = false, bool dock = false, FakeCloseRequest? closer = null, ImportWorkspace? workspace = null)
    {
        Workspace = workspace ?? new();
        Fakes = new FakeServices { UserDefaults = Workspace.UserDefaults };
        Dock = dock ? new FakeDock(Workspace.Root, Dispatcher, Fakes.Log) : null;
        Fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        Controller = new GameSessionController(
            Workspace.Compat,
            Workspace.Importer,
            Fakes.Host,
            Fakes.Jit,
            Prefixes,
            Session,
            Session,
            Fakes.Settings,
            Path.Combine(Workspace.Root, "shader-caches"),
            Dispatcher,
            TimeProvider.System,
            Fakes.Log,
            steamSource ? Steam : null,
            dock: Dock?.Services,
            closer: closer,
            ownPresets: Workspace.Presets);
        var records = new SessionRecordStore(Path.Combine(Workspace.Root, "sessions"), Fakes.Log);
        Monitor = new SessionMonitor(
            Controller,
            Frames,
            new MemoryWatch(Fakes.Host, Fakes.Log),
            Fakes.Host,
            Fakes.Device,
            Fakes.Build,
            Fakes.Entitlements,
            records,
            Dispatcher,
            Fakes.Time,
            Fakes.Log,
            Timeout.InfiniteTimeSpan);
        Games = ServicesOver(records);
        Fakes.Games = Games;
        Fakes.ImportedTitles = Workspace.Library;
    }

    public ImportWorkspace Workspace { get; }

    public FakeServices Fakes { get; }

    public FakeGameSession Session { get; } = new();

    public FakeUiDispatcher Dispatcher { get; } = new();

    public FakePrefixInstaller Prefixes { get; } = new();

    public FakeSteamLaunchSource Steam { get; } = new();

    public FakeDock? Dock { get; }

    public FakeFrameSource Frames { get; } = new();

    public FakeGameInput Input { get; } = new();

    public FakeFolderPicker Picker { get; } = new();

    public FakeFileShare Share { get; } = new();

    public GameSessionController Controller { get; }

    public SessionMonitor Monitor { get; }

    public GameServices Games { get; }

    // A title that the user imported, which starts.
    public async Task<TitleId> PlayableAsync(string name = "Orchard")
    {
        var id = await Workspace.ImportAsync(name, "clean");
        return id;
    }

    // The game that runs presents its first frame, and the monitor reads it.
    public void ShowPicture()
    {
        Frames.Present(10);
        Monitor.Tick();
    }

    // Makes the Steam side answer Direct for the title, whose entries the test wrote.
    public Task PrepareSteamDirectAsync(uint appId) => Steam.SetDirectAsync(appId, Workspace.Compat, InstallFolderOf(appId));

    // Makes the Steam side answer with a decision, which the launch flow refuses unless it is Direct.
    public Task PrepareSteamAsync(uint appId, Paneport.Core.Launch.SteamLaunchDecision decision) =>
        Steam.SetAsync(appId, decision, Workspace.Compat, InstallFolderOf(appId));

    // Gives the next shell a store that has not looked at the records yet, as after a start of the app.
    public void ForgetTheLookAtTheRecords() =>
        Fakes.Games = ServicesOver(new SessionRecordStore(Path.Combine(Workspace.Root, "sessions"), Fakes.Log));

    private GameServices ServicesOver(SessionRecordStore records) => new()
    {
        Compat = Workspace.Compat,
        Importer = Workspace.Importer,
        Controller = Controller,
        Monitor = Monitor,
        Records = records,
        Input = Input,
        Exit = Session,
        Picker = Picker,
        Share = Share,
        CreateRedactor = () => new PersonalDataRedactor([]),
    };

    private string InstallFolderOf(uint appId) => Path.Combine(Workspace.Root, "steam-installs", $"app-{appId}");

    public void Dispose()
    {
        Monitor.Dispose();
        Workspace.Dispose();
    }
}

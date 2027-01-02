// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Files;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Receiving;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.SteamLibraryPages;

// The game services as a head composes them for Steam titles: a real launch flow over a temporary
// container, a fake host and session, and a fake Steam side that a test gives a decision. Not a test.
internal sealed class SteamGameFixture : IDisposable
{
    private readonly TemporaryFolder _steamFolder = new();

    // With dock, the launch flow has the Dock path; without a pinned build it is as the app ships today.
    // With workspace, the flow is that of an app over a container that a test has prepared. With
    // receiver, the app can receive from a computer; whoever gives it disposes it.
    public SteamGameFixture(
        bool dock = false,
        bool pinned = true,
        ImportWorkspace? workspace = null,
        Func<ImportWorkspace, FileWorkGate, FileReceiver>? receiver = null)
    {
        Workspace = workspace ?? new();
        Fakes = new FakeServices { UserDefaults = Workspace.UserDefaults };
        Dock = dock ? new FakeDock(_steamFolder.Path, Dispatcher, Fakes.Log, pinned) : null;
        Prefixes.Files = Remover();
        Fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        Files = new SteamCompatFiles(Workspace);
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
            Source,
            dock: Dock?.Services,
            files: FileGate);
        var records = new SessionRecordStore(Path.Combine(Workspace.Root, "sessions"), Fakes.Log);
        Monitor = new SessionMonitor(
            Controller,
            new FakeFrameSource(),
            new Paneport.Core.Memory.MemoryWatch(Fakes.Host, Fakes.Log),
            Fakes.Host,
            Fakes.Device,
            Fakes.Build,
            Fakes.Entitlements,
            records,
            Dispatcher,
            Fakes.Time,
            Fakes.Log,
            Timeout.InfiniteTimeSpan);
        Games = new GameServices
        {
            Compat = Workspace.Compat,
            Importer = Workspace.Importer,
            Controller = Controller,
            Monitor = Monitor,
            Records = records,
            Input = new FakeGameInput(),
            Exit = Session,
            CreateRedactor = () => new PersonalDataRedactor([]),
            FileReceiver = receiver?.Invoke(Workspace, FileGate),
        };
    }

    public ImportWorkspace Workspace { get; }

    public FakeServices Fakes { get; }

    public SteamCompatFiles Files { get; }

    public FakeGameSession Session { get; } = new();

    public FakePrefixInstaller Prefixes { get; } = new();

    public FileWorkGate FileGate { get; } = new();

    // Deletes the titles' own Windows files in the container, as the app's installer does.
    public PrefixInstaller Remover(IPrefixFiles? files = null) => new(
        Workspace.Root,
        Path.Combine(Workspace.Root, "no-template"),
        files ?? new PhysicalPrefixFiles(),
        Workspace.Marks,
        Fakes.Log);

    // Writes a save into Windows files of a title's own, as a start in them leaves one, and returns
    // its path.
    public string AddOwnFiles(TitleId id)
    {
        var folder = Path.Combine(Workspace.Storage.PathOf(StorageLayout.Prefixes), id.ToString(), "drive_c");
        Directory.CreateDirectory(folder);
        var save = Path.Combine(folder, "slot.sav");
        File.WriteAllText(save, "a save");
        return save;
    }

    public FakeUiDispatcher Dispatcher { get; } = new();

    public FakeSteamLaunchSource Source { get; } = new();

    public FakeDock? Dock { get; }

    public GameSessionController Controller { get; }

    public SessionMonitor Monitor { get; }

    public GameServices Games { get; }

    // Makes the Steam side of a launch answer Direct for the title, whose entries the test wrote.
    public Task PrepareDirectAsync(uint appId) => Source.SetDirectAsync(appId, Workspace.Compat, InstallFolderOf(appId));

    // Makes the Steam side of a launch answer with the decision, which the flow refuses unless it is Direct.
    public Task PrepareAsync(uint appId, SteamLaunchDecision decision) =>
        Source.SetAsync(appId, decision, Workspace.Compat, InstallFolderOf(appId));

    // The same for a start without Steam whose checks passed.
    public Task<FakeDownloadsHold> PrepareWithoutSteamAsync(uint appId) =>
        Source.SetWithoutSteamAsync(appId, Workspace.Compat, InstallFolderOf(appId));

    private string InstallFolderOf(uint appId) => Path.Combine(_steamFolder.Path, "common", $"app-{appId}");

    // Makes the JIT status say that JIT is off, so that a launch waits for it.
    public void JitOff() => Fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };

    // As the return from the setup finds it.
    public void JitOn()
    {
        Fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        Fakes.Jit.Refresh();
    }

    public void Dispose()
    {
        Monitor.Dispose();
        Workspace.Dispose();
        _steamFolder.Dispose();
    }
}

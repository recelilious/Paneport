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
    public GameFixture()
    {
        Fakes = new FakeServices();
        Fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        Controller = new GameSessionController(
            Workspace.Compat,
            Workspace.Importer,
            Fakes.Host,
            Fakes.Jit,
            new FakePrefixInstaller(),
            Session,
            Session,
            Fakes.Settings,
            Path.Combine(Workspace.Root, "shader-caches"),
            Dispatcher,
            TimeProvider.System,
            Fakes.Log);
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
        Games = new GameServices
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
        Fakes.Games = Games;
        Fakes.ImportedTitles = Workspace.Library;
    }

    public ImportWorkspace Workspace { get; } = new();

    public FakeServices Fakes { get; }

    public FakeGameSession Session { get; } = new();

    public FakeUiDispatcher Dispatcher { get; } = new();

    public FakeFrameSource Frames { get; } = new();

    public FakeGameInput Input { get; } = new();

    public FakeFolderPicker Picker { get; } = new();

    public FakeFileShare Share { get; } = new();

    public GameSessionController Controller { get; }

    public SessionMonitor Monitor { get; }

    public GameServices Games { get; }

    // A title that the user imported and declared free of CEG, so that it starts.
    public async Task<TitleId> PlayableAsync(string name = "Orchard")
    {
        var id = await Workspace.ImportAsync(name, "clean");
        await Workspace.Importer.DeclareNoCegAsync(id, true, CancellationToken.None);
        return id;
    }

    public void Dispose()
    {
        Monitor.Dispose();
        Workspace.Dispose();
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Diagnostics;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Launch;

// One run of the app over the container of a SteamFlow, from the start of the process to its end.
// Not a test itself.
internal sealed class SteamFlowRun : IAsyncDisposable
{
    private readonly SessionMonitor _monitor;

    public SteamFlowRun(SteamFlow flow)
    {
        var workspace = flow.Workspace;
        var log = workspace.Log;
        Host = new FakeRuntimeHost { JitStatus = new JitStatus { State = JitState.Ready } };
        Library = new SteamLibrary(new SteamLibraryOptions
        {
            Folders = flow.Folders,
            Files = new PhysicalFileSystem(),
            CacheFolder = workspace.Storage.PathOf(StorageLayout.Caches),
            Source = flow.Source,
            Content = flow.Server,
            Steam = flow.Steam,
            Compat = workspace.Compat,
            FreeBytes = _ => long.MaxValue / 2,
            MarkBackups = () => { },
            Time = flow.Clock,
            Log = log,
        });
        var installs = new AppManifestInstalls(flow.Folders, new PhysicalFileSystem(), log);
        Classifier = new SteamTitleClassifier(workspace.Compat, installs, log, flow.Clock);
        var programFiles = new ProgramFilesCheck(flow.Folders, new PhysicalFileSystem(), log);
        Source = new SteamLaunchSource(Library, Classifier, workspace.Compat, installs, programFiles);
        Classifier.Follow(Library);
        var jit = new JitFlow(Host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, log);
        Controller = new GameSessionController(
            workspace.Compat,
            workspace.Importer,
            Host,
            jit,
            new FakePrefixInstaller(),
            Session,
            Session,
            flow.Settings,
            Path.Combine(workspace.Root, "shader-caches"),
            flow.Dispatcher,
            TimeProvider.System,
            log,
            Source);
        Hold = new GameDownloadHold(Controller, Library, log);
        var records = new SessionRecordStore(Path.Combine(workspace.Root, "sessions"), log);
        var fakes = new FakeServices();
        _monitor = new SessionMonitor(
            Controller,
            new FakeFrameSource(),
            new MemoryWatch(Host, log),
            Host,
            fakes.Device,
            fakes.Build,
            fakes.Entitlements,
            records,
            flow.Dispatcher,
            TimeProvider.System,
            log,
            Timeout.InfiniteTimeSpan);
        Services = new SteamLibraryServices(Library, flow.Dispatcher, workspace.Compat, flow.Clock)
        {
            Classification = Classifier,
            Games = new GameServices
            {
                Compat = workspace.Compat,
                Importer = workspace.Importer,
                Controller = Controller,
                Monitor = _monitor,
                Records = records,
                Input = new FakeGameInput(),
                Exit = Session,
                CreateRedactor = () => new PersonalDataRedactor([]),
            },
        };
    }

    public SteamLibrary Library { get; }

    public SteamTitleClassifier Classifier { get; }

    public SteamLaunchSource Source { get; }

    public FakeRuntimeHost Host { get; }

    public FakeGameSession Session { get; } = new();

    public GameSessionController Controller { get; }

    public GameDownloadHold Hold { get; }

    // What the pages get.
    public SteamLibraryServices Services { get; }

    // The library disposes itself only once, so a run that a test dropped is disposed again safely.
    public async ValueTask DisposeAsync()
    {
        _monitor.Dispose();
        await Hold.DisposeAsync();
        Classifier.Dispose();
        await Library.DisposeAsync();
    }
}

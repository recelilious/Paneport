// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Tests.Files;
using Paneport.Core.Tests.Library;
using Paneport.Core.Tests.Receiving;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// The start of the run, once per process: a scene that iOS connects again gets a new root view
// controller, which must not start a second memory timer or load the shell again.
public sealed class AppStartTests
{
    [Fact]
    public void TheFirstStartSamplesStartsTheTimerAndLoadsTheShell()
    {
        var fakes = new FakeServices();
        var shell = new ShellViewModel(fakes.ToAppServices());
        var timers = new List<FakeTimer>();
        var start = Start(shell, fakes, timers);

        Assert.False(start.Started);
        Assert.True(start.TryStart());

        Assert.True(start.Started);
        Assert.Equal(1, fakes.Memory.SampleCount);
        var timer = Assert.Single(timers);
        Assert.Equal(TimeSpan.FromSeconds(1), timer.Interval);
        Assert.NotNull(shell.StartCommand.ExecutionTask);

        // Each tick samples the timeline and keeps the timer running.
        Assert.True(timer.Tick());
        Assert.Equal(2, fakes.Memory.SampleCount);
    }

    [Fact]
    public void ALaterStartDoesNothing()
    {
        var fakes = new FakeServices();
        var shell = new ShellViewModel(fakes.ToAppServices());
        var timers = new List<FakeTimer>();
        var start = Start(shell, fakes, timers);
        start.TryStart();
        var firstLoad = shell.StartCommand.ExecutionTask;

        Assert.False(start.TryStart());

        Assert.True(start.Started);
        var timer = Assert.Single(timers);
        Assert.False(timer.Stopped);
        Assert.Equal(1, fakes.Memory.SampleCount);
        Assert.Same(firstLoad, shell.StartCommand.ExecutionTask);
    }

    // C-0007 section 3: Valve's cached login state goes at launch, before any session can start.
    [Fact]
    public void TheLaunchCleansEveryPrefixBeforeTheTimerAndTheShellStart()
    {
        var fakes = new FakeServices();
        var shell = new ShellViewModel(fakes.ToAppServices());
        var cleaner = new FakeValveClientCacheCleaner();
        var timers = new List<FakeTimer>();
        var timersWhenCleaned = -1;
        var shellStartedWhenCleaned = true;
        cleaner.OnCall = () =>
        {
            timersWhenCleaned = timers.Count;
            shellStartedWhenCleaned = shell.StartCommand.ExecutionTask is not null;
        };
        var start = Start(shell, fakes, timers, cleaner);

        start.TryStart();
        start.TryStart();

        Assert.Equal(["all"], cleaner.Calls);
        Assert.Equal(0, timersWhenCleaned);
        Assert.False(shellStartedWhenCleaned);
    }

    [Fact]
    public void ACleanupThatFailsIsLoggedByTypeAndDoesNotStopTheLaunch()
    {
        var fakes = new FakeServices();
        var shell = new ShellViewModel(fakes.ToAppServices());
        var cleaner = new FakeValveClientCacheCleaner { Failure = new InvalidOperationException("C:/private/path") };
        var log = new RecordingLog();
        var timers = new List<FakeTimer>();
        var start = Start(shell, fakes, timers, cleaner, log);

        Assert.True(start.TryStart());

        Assert.True(start.Started);
        Assert.Single(timers);
        Assert.NotNull(shell.StartCommand.ExecutionTask);
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains(nameof(InvalidOperationException), line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private", line.Message, StringComparison.Ordinal);
    }

    // docs/design/dock-host.md section 4.4: the drive that a killed Dock session left goes before the shell,
    // after Valve's cached state.
    [Fact]
    public void TheLibraryDriveOfAKilledSessionGoesOnceBeforeTheShellStarts()
    {
        using var folder = new Compat.TemporaryFolder();
        var fakes = new FakeServices();
        var shell = new ShellViewModel(fakes.ToAppServices());
        var cleaner = new FakeValveClientCacheCleaner();
        var dock = new FakeDock(folder.Path, new FakeUiDispatcher(), new RecordingLog());
        var timers = new List<FakeTimer>();
        var ready = false;
        dock.During["RemoveAll"] = () => ready = cleaner.Calls.Count == 1 && timers.Count == 0 && shell.StartCommand.ExecutionTask is null;
        var start = Start(shell, fakes, timers, cleaner, drive: dock);

        start.TryStart();
        start.TryStart();

        Assert.Equal(["RemoveAll"], dock.Calls);
        Assert.True(ready);
    }

    [Fact]
    public async Task TheStartDeletesWhatAnInterruptedImportLeft()
    {
        using var workspace = new ImportWorkspace();
        workspace.LeaveInterruptedCopy("lantern");
        var fakes = new FakeServices();
        // Its pages load by themselves, as the native ones do.
        var start = new AppStart(
            fakes.Memory, (tick, interval) => new FakeTimer(tick, interval), importer: workspace.Importer);

        Assert.True(start.TryStart());

        // The sweep runs on a worker thread, and the start does not wait for it.
        var until = DateTime.UtcNow.AddSeconds(10);
        while (workspace.Staging().Length > 0)
        {
            Assert.True(DateTime.UtcNow < until, "The leftover was not deleted in time.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    // S8.5.23: the check program has its place before the pages list the library for the first time.
    [Fact]
    public async Task TheFirstListOfTheLibraryHasTheCheckProgram()
    {
        using var workspace = new ImportWorkspace();
        workspace.BringGameCheck();
        var fakes = new FakeServices();
        Task<IReadOnlyList<Title>>? listed = null;
        var start = new AppStart(
            fakes.Memory,
            (tick, interval) => new FakeTimer(tick, interval),
            firstLoad: () => listed = workspace.Library.GetTitlesAsync(TestContext.Current.CancellationToken),
            importer: workspace.Importer);

        Assert.True(start.TryStart());

        Assert.Equal(GameCheck.Id, Assert.Single(await listed!).Id);
    }

    // docs/design/file-manager.md section 4: what a work on files left goes back at the start, whoever asks for it.
    [Fact]
    public async Task TheStartPutsRightWhatAWorkOnFilesLeft()
    {
        using var workspace = new FileWorkspace();
        FileWorkspace.Write(workspace.Runs, "00000001/new/0");
        var left = FileWorkspace.At(workspace.Runs, "00000001");
        using var files = workspace.Manager();
        var fakes = new FakeServices();
        var start = new AppStart(fakes.Memory, (tick, interval) => new FakeTimer(tick, interval), files: files);

        Assert.True(start.TryStart());

        // Nobody else has asked for it yet, so the leftover goes only when the start did.
        var until = DateTime.UtcNow.AddSeconds(10);
        while (Directory.Exists(left))
        {
            Assert.True(DateTime.UtcNow < until, "The leftover was not deleted in time.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await files.RecoverAsync();
        await files.Cleared;
        Assert.Empty(workspace.StagingEntries());
    }

    // docs/design/receiving.md section 5: what was whole as the app ended comes to the Import folder at the start.
    [Fact]
    public async Task TheStartBringsAnArrivedFolderToItsPlace()
    {
        await using var rig = new ReceiverRig();
        rig.Workspace.LeaveWhole();
        var fakes = new FakeServices();
        var start = new AppStart(
            fakes.Memory, (tick, interval) => new FakeTimer(tick, interval), receiver: rig.Create());

        Assert.True(start.TryStart());

        await ReceiverRig.UntilAsync(() => File.Exists(Path.Combine(rig.Workspace.Imported, "Orchard", "game.exe")));
    }

    private static AppStart Start(
        ShellViewModel shell,
        FakeServices fakes,
        List<FakeTimer> timers,
        FakeValveClientCacheCleaner? cleaner = null,
        ILog? log = null,
        IDockLibraryDrive? drive = null) => new(
            fakes.Memory,
            (tick, interval) =>
            {
                var timer = new FakeTimer(tick, interval);
                timers.Add(timer);
                return timer;
            },
            cleaner,
            log,
            drive,
            firstLoad: () => shell.StartCommand.Execute(null));

    // A timer that a test ticks by hand.
    private sealed class FakeTimer(Func<bool> tick, TimeSpan interval) : IDisposable
    {
        public Func<bool> Tick { get; } = tick;

        public TimeSpan Interval { get; } = interval;

        public bool Stopped { get; private set; }

        public void Dispose() => Stopped = true;
    }
}

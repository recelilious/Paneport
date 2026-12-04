// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.4 and the order of S6.5.6's quit: the launch flow against a fake host and session, over a
// real importer and compatibility database in a temporary container.
public sealed class GameSessionControllerTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly FakePrefixInstaller _prefixes = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly GameSessionController _controller;
    private readonly JitFlow _jit;

    public GameSessionControllerTests()
    {
        _jit = new JitFlow(
            _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        _controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            _jit,
            _prefixes,
            _session,
            _session,
            _settings,
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task ADeclaredTitleRunsThroughToTheEndOfItsSession()
    {
        var id = await PlayableAsync();
        var finished = 0;
        _controller.Finished += (_, _) => finished++;

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        Assert.Equal(["shared"], _prefixes.Installed);
        Assert.Equal(_workspace.Importer.InstallFolderOf(id), _session.Config!.ProgramFolder);
        Assert.Equal("game.exe", _session.Config.Program);
        Assert.True(_controller.SessionUsed);
        Assert.False(_controller.CanLaunch);

        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
        Assert.Equal(GameLaunchPhase.Stopping, _controller.Phase);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended with exit code 3.", _controller.Message);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal(1, finished);

        // No game starts in this run any more.
        await _controller.LaunchAsync(id, Token);
        Assert.Equal(5, _session.Calls.Count);
    }

    [Fact]
    public async Task QuitTerminatesTheProcessBeforeItStopsTheSession()
    {
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);

        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], _session.Calls);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
    }

    [Fact]
    public async Task AnExitBeforeTheLaunchReturnsStillEndsTheSession()
    {
        var id = await PlayableAsync();
        _session.DuringLaunch = () => _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, -1073741819, 7, 0));

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game stopped with exit code 0xC0000005.", _controller.Message);
    }

    [Fact]
    public async Task ARefusedTitleStartsNothingAndNamesTheValue()
    {
        var id = await _workspace.ImportAsync("Marked", "steam-api-file");

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Contains("steamApi is true", _controller.Message, StringComparison.Ordinal);
        Assert.Contains("ceg is unknown", _controller.Message, StringComparison.Ordinal);
        Assert.Empty(_session.Calls);
        Assert.True(_controller.CanLaunch);
    }

    [Theory]
    [InlineData(JitState.NotDebugged)]
    [InlineData(JitState.DebuggerAttached)]
    [InlineData(JitState.Failed)]
    public async Task AJitThatIsNotReadyLeadsToItsSetupWithTheDefaultPoolSize(JitState state)
    {
        var id = await PlayableAsync();
        _host.JitStatus = new JitStatus { State = state };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);
        Assert.Equal(JitPool.DefaultMiB, _jit.PoolMiB);
        Assert.Empty(_session.Calls);
        Assert.Empty(_prefixes.Installed);
    }

    [Fact]
    public async Task TheTitlesJitPoolSizeIsAskedForBeforeJitIs()
    {
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(id, entry => entry! with { JitPoolMiB = 640 }, Token);
        _host.JitStatus = new JitStatus { State = JitState.NotDebugged };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);
        Assert.Equal(640u, _jit.PoolMiB);
    }

    [Fact]
    public async Task ARefusalByTheMemoryCheckStopsTheLaunch()
    {
        var id = await PlayableAsync();
        _host.Budget = new MemoryBudget(
            limitBytes: 900 * FakeRuntimeHost.BytesPerMegabyte,
            availableBytes: 100 * FakeRuntimeHost.BytesPerMegabyte,
            footprintBytes: 800 * FakeRuntimeHost.BytesPerMegabyte,
            gameModeLevelReached: true);
        await _workspace.Device.UpdateAsync(id, entry => entry! with { MemoryEstimateMiB = 4000 }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Contains("does not fit in memory", _controller.Message, StringComparison.Ordinal);
        Assert.Empty(_session.Calls);
    }

    [Theory]
    [InlineData("JitNotReady", GameLaunchPhase.NeedsJit, "JIT is not ready", false)]
    [InlineData("SessionExists", GameLaunchPhase.Ended, "already run", true)]
    [InlineData("InvalidArgument", GameLaunchPhase.Failed, "InvalidArgument", false)]
    [InlineData("Unsupported", GameLaunchPhase.Failed, "Unsupported", false)]
    [InlineData("SystemFailure", GameLaunchPhase.Ended, "SystemFailure", true)]
    [InlineData("InputOutput", GameLaunchPhase.Ended, "InputOutput", true)]
    public async Task AFailedStartSaysWhatTheHostAnswered(
        string status, GameLaunchPhase phase, string text, bool used)
    {
        var id = await PlayableAsync();
        _session.StartFailure = status;

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(phase, _controller.Phase);
        Assert.Contains(text, _controller.Message, StringComparison.Ordinal);
        Assert.Equal(used, _controller.SessionUsed);
        Assert.Equal(["Show", "Start", "Hide"], _session.Calls);
    }

    [Fact]
    public async Task AProgramThatCannotStartEndsItsSession()
    {
        var id = await PlayableAsync();
        _session.LaunchFailure = "SystemFailure";

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Contains("SystemFailure", _controller.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABuildWithoutAPrefixTemplateStartsNothing()
    {
        var id = await PlayableAsync();
        _prefixes.Outcome = Core.Prefixes.PrefixInstallOutcome.NoTemplate;

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Empty(_session.Calls);
    }

    private async Task<TitleId> PlayableAsync()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        return id;
    }
}

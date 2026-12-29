// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S7.1.4 and the hold of library-and-downloads.md section 12: the downloads wait from the
// preparation of a launch on, driven by a real controller over the fakes of its own tests.
public sealed class GameDownloadHoldTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly GatedPrefixInstaller _prefixes = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeSteamLibrary _library = new();
    private readonly GameSessionController _controller;
    private readonly List<HoldRecord> _holds = [];
    private TaskCompletionSource? _holdGate;

    public GameDownloadHoldTests()
    {
        var jit = new JitFlow(_host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        _controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            jit,
            _prefixes,
            _session,
            _session,
            new FakeSettingsStore(),
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log);
        _library.OnHold = async (reason, token) =>
        {
            var record = new HoldRecord(reason);
            lock (_holds)
            {
                _holds.Add(record);
            }

            if (_holdGate is { } gate)
            {
                await gate.Task.WaitAsync(token);
            }

            return record;
        };
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task APlayingGameHoldsTheDownloadsAndTheEndOfItsSessionKeepsTheHold()
    {
        await using var hold = new GameDownloadHold(_controller, _library, _workspace.Log);
        var id = await PlayableAsync();

        await _controller.LaunchAsync(id, Token);
        await WhenHeldAsync(1);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal("Downloads wait while a game runs.", Snapshot()[0].Reason);
        Assert.False(Snapshot()[0].Released);

        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        // A release would run on the thread pool, so the test waits until nothing is left to do.
        await hold.Idle.WaitAsync(Token);
        Assert.Single(Snapshot());
        Assert.False(Snapshot()[0].Released);
    }

    [Fact]
    public async Task ARefusedLaunchHoldsNothing()
    {
        await using var hold = new GameDownloadHold(_controller, _library, _workspace.Log);
        var id = await _workspace.ImportAsync("Marked", "steam-api-file");

        await _controller.LaunchAsync(id, Token);
        await hold.DisposeAsync();

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Empty(Snapshot());
    }

    [Fact]
    public async Task ALaunchThatFailsAfterThePreparationReleasesTheHold()
    {
        await using var hold = new GameDownloadHold(_controller, _library, _workspace.Log);
        var id = await PlayableAsync();
        _prefixes.Gate();
        var launch = _controller.LaunchAsync(id, Token);
        await WhenHeldAsync(1);
        _prefixes.Finish(PrefixInstallOutcome.NoTemplate);
        await launch;
        await WhenReleasedAsync(1);

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Single(Snapshot());
    }

    [Fact]
    public async Task PhasesThatComeFasterThanTheHoldEndInTheStateOfTheLastOne()
    {
        _holdGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var hold = new GameDownloadHold(_controller, _library, _workspace.Log);
        var id = await PlayableAsync();
        _prefixes.Gate();
        var launch = _controller.LaunchAsync(id, Token);
        await WhenHeldAsync(1);

        // Failed comes while the first HoldAsync has not returned.
        _prefixes.Finish(PrefixInstallOutcome.NoTemplate);
        await launch;
        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        _holdGate.SetResult();
        await WhenReleasedAsync(1);

        Assert.Single(Snapshot());
        Assert.True(Snapshot()[0].Released);
    }

    [Fact]
    public async Task AFailingHoldIsLoggedByTypeAndTheNextLaunchTriesAgain()
    {
        await using var hold = new GameDownloadHold(_controller, _library, _workspace.Log);
        var id = await PlayableAsync();
        var fail = true;
        var inner = _library.OnHold!;
        _library.OnHold = (reason, token) => fail ? throw new InvalidOperationException("secret path") : inner(reason, token);
        _prefixes.Gate();
        var failing = _controller.LaunchAsync(id, Token);
        await WhenAsync(() => _workspace.Log.Lines.Any(line => line.Message.Contains("InvalidOperationException", StringComparison.Ordinal)));

        Assert.DoesNotContain(_workspace.Log.Lines, line => line.Message.Contains("secret", StringComparison.Ordinal));
        _prefixes.Finish(PrefixInstallOutcome.NoTemplate);
        await failing;

        fail = false;
        await _controller.LaunchAsync(id, Token);
        await WhenHeldAsync(1);
    }

    [Fact]
    public async Task DisposingReleasesTheHoldAndStopsFollowing()
    {
        var hold = new GameDownloadHold(_controller, _library, _workspace.Log);
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);
        await WhenHeldAsync(1);

        await hold.DisposeAsync();

        Assert.True(Snapshot()[0].Released);
    }

    private HoldRecord[] Snapshot()
    {
        lock (_holds)
        {
            return [.. _holds];
        }
    }

    private async Task WhenHeldAsync(int count) => await WhenAsync(() => Snapshot().Length >= count);

    private async Task WhenReleasedAsync(int count) => await WhenAsync(() => Snapshot().Count(static h => h.Released) >= count);

    // The hold works on the thread pool, so a test waits for its effect; the bound only ends a hang.
    private static async Task WhenAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < until, "The hold did not reach the expected state.");
            await Task.Yield();
        }
    }

    // A prefix installer that completes at once, or waits for the test once it is gated.
    private sealed class GatedPrefixInstaller : IPrefixInstaller
    {
        private TaskCompletionSource<PrefixInstallOutcome>? _gate;

        public void Gate() => _gate = new TaskCompletionSource<PrefixInstallOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Finish(PrefixInstallOutcome outcome) => _gate!.SetResult(outcome);

        public async Task<PrefixInstallResult> InstallAsync(string prefixName, CancellationToken cancellationToken)
        {
            var outcome = _gate is { } gate ? await gate.Task.WaitAsync(cancellationToken) : PrefixInstallOutcome.AlreadyCurrent;
            _gate = null;
            return new PrefixInstallResult(outcome, "prefixes/" + prefixName, 1, 1, null);
        }

        public string PathOf(string prefixName) => Path.Combine("/prefixes", prefixName);

        public Task<bool> DeleteOwnAsync(TitleId id, Func<bool> isSessionThere, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private async Task<TitleId> PlayableAsync()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        return id;
    }

    // One hold that the fake library gave out.
    private sealed class HoldRecord(string reason) : IAsyncDisposable
    {
        private int _released;

        public string Reason { get; } = reason;

        public bool Released => Volatile.Read(ref _released) != 0;

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref _released);
            return ValueTask.CompletedTask;
        }
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// What Metal has allocated, in the `memory` lines of a session's record
// (docs/design/session-flow.md section 8). The session is the real launch flow over fakes.
public sealed class SessionGraphicsMemoryTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFrameSource _frames = new();
    private readonly FakeGraphicsMemory _graphics = new();
    private readonly GameSessionController _controller;
    private readonly SessionRecordStore _records;
    private SessionMonitor _monitor;

    public SessionGraphicsMemoryTests()
    {
        var jit = new JitFlow(
            _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        _controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            jit,
            new FakePrefixInstaller(),
            _session,
            _session,
            new FakeSettingsStore(),
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log);
        _records = new SessionRecordStore(Path.Combine(_workspace.Root, "sessions"), _workspace.Log);
        _monitor = Monitor(_graphics);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _monitor.Dispose();
        _workspace.Dispose();
    }

    [Fact]
    public async Task AMemoryLineHoldsItAfterTheFootprint()
    {
        _graphics.Bytes = (700 * FakeRuntimeHost.BytesPerMegabyte) + 1;
        await RunAsync();
        Ticks(2);

        Assert.StartsWith(
            """{"type":"memory","s":1,"footprintMiB":1024,"peakFootprintMiB":1024,"graphicsMiB":700,"availableMiB":5120,""",
            Assert.Single(await MemoryLinesAsync()),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAGraphicsDeviceTheLineHasNoSuchMember()
    {
        _graphics.Bytes = null;
        await RunAsync();
        Ticks(4);

        var lines = await MemoryLinesAsync();
        Assert.Equal(2, lines.Length);
        Assert.Equal(2, _graphics.Reads);
        Assert.DoesNotContain(lines, line => line.Contains("graphicsMiB", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutASourceTheLineHasNoSuchMember()
    {
        _monitor.Dispose();
        _monitor = Monitor(graphics: null);
        await RunAsync();
        Ticks(2);

        Assert.DoesNotContain("graphicsMiB", Assert.Single(await MemoryLinesAsync()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASourceThatThrowsIsSaidOnceAndReadNoMore()
    {
        _graphics.Failure = new InvalidOperationException("The test fails the call.");
        await RunAsync();
        Ticks(12);

        Assert.True(_monitor.IsRunning);
        Assert.Equal(1, _graphics.Reads);
        var lines = await MemoryLinesAsync();
        Assert.Equal(6, lines.Length);
        Assert.DoesNotContain(lines, line => line.Contains("graphicsMiB", StringComparison.Ordinal));
        var said = Assert.Single(_workspace.Log.Lines, line => line.Message.Contains("graphics memory", StringComparison.Ordinal));
        Assert.Equal("Reading the graphics memory failed with InvalidOperationException.", said.Message);
    }

    private SessionMonitor Monitor(IGraphicsMemory? graphics) => new(
        _controller,
        _frames,
        new MemoryWatch(_host, _workspace.Log),
        _host,
        new FakeDeviceInfo(),
        new BuildStamp("0123456789abcdef0123456789abcdef01234567", "0.1.0", "Release", "Mono", "AOT", "off", "framework"),
        [],
        _records,
        _dispatcher,
        _time,
        _workspace.Log,
        Timeout.InfiniteTimeSpan,
        graphicsMemory: graphics);

    private async Task RunAsync()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        await _controller.LaunchAsync(id, Token);
        Assert.True(_monitor.IsRunning);
    }

    private void Ticks(int count)
    {
        for (var index = 0; index < count; index++)
        {
            _time.Advance(SessionMonitor.TickPeriod);
            _monitor.Tick();
        }
    }

    private async Task<string[]> MemoryLinesAsync()
    {
        var export = await _records.ExportAsync(Assert.Single(_records.List()), new PersonalDataRedactor([]), Token);
        return
        [
            .. (await File.ReadAllLinesAsync(export, Token))
                .Where(line => line.StartsWith("{\"type\":\"memory\"", StringComparison.Ordinal)),
        ];
    }

    private sealed class FakeGraphicsMemory : IGraphicsMemory
    {
        public ulong? Bytes { get; set; }

        public Exception? Failure { get; set; }

        public int Reads { get; private set; }

        public ulong? Read()
        {
            Reads++;
            return Failure is null ? Bytes : throw Failure;
        }
    }
}

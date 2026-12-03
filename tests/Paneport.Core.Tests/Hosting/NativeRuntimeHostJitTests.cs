// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Hosting;

// The adapter passes the JIT group on to the host's calls, and a host older than interface 1.3
// fails each call as an unsupported one, which the flow handles.
public sealed class NativeRuntimeHostJitTests
{
    private readonly FakeNativeHost _native = new() { Version = new HostAbiVersion(1, 3) };

    [Fact]
    public void TheCallsReachTheHostInOrder()
    {
        _native.JitStatus = new JitStatus { State = JitState.Requesting, RegionsPlanned = 4 };
        var host = Create();

        var status = host.GetJitStatus();
        host.SetJitEnablerOpened(true);
        host.NoteJitForeground();
        host.RequestJitPool(512);

        Assert.Equal(JitState.Requesting, status.State);
        Assert.Equal(
            ["GetJitStatus", "SetJitEnablerOpened(True)", "NoteJitForeground", "RequestJitPool(512)"],
            _native.Calls);
    }

    [Fact]
    public void AHostBeforeInterface13FailsEachCallAsUnsupported()
    {
        _native.Version = new HostAbiVersion(1, 2);
        var host = Create();

        Assert.All(
            new Action[] { () => host.GetJitStatus(), () => host.SetJitEnablerOpened(true), host.NoteJitForeground, () => host.RequestJitPool(512) },
            call => Assert.Equal(HostExports.UnsupportedStatus, Assert.Throws<NativeHostException>(call).Status));
    }

    [Fact]
    public async Task TheFlowOverAHostBeforeInterface13HasNoStatusAndFailsEnableQuietly()
    {
        _native.Version = new HostAbiVersion(1, 2);
        var opener = new FakeUrlOpener();
        var flow = new JitFlow(Create(), opener, VerifiedIosBuilds.Empty, "com.example.test", 4242, new FakeTimeProvider(), new RecordingLog());

        await flow.EnableAsync();

        Assert.Null(flow.Status);
        Assert.Empty(opener.Opened);
        Assert.False(flow.OpenFailed);
    }

    private NativeRuntimeHost Create() =>
        new(_native, _native.Version, new FakeUiDispatcher(), new RecordingLog());
}

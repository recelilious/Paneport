// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The audio group of version 1.13 against the host test library: pausing and resuming cross the
// interface on the stand-in main thread, and another thread is refused. The CTest suite
// (tests/native/test_audio.c) checks what a fork's handler hears.
public sealed class AudioBindingTests(HostFixture host)
{
    [Fact]
    public void PausingAndResumingCross()
    {
        host.Main.Run(() =>
        {
            HostAudio.SetActive(false);
            HostAudio.SetActive(false);
            HostAudio.SetActive(true);
        });
    }

    [Fact]
    public void AnotherThreadIsRefused()
    {
        var refused = Assert.Throws<HostException>(() => HostAudio.SetActive(false));
        Assert.Equal(HostStatus.WrongThread, refused.Status);
        Assert.Contains("main thread", refused.Message, StringComparison.Ordinal);
    }
}

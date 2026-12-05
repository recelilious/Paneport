// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Xunit;

namespace Paneport.Interop.Tests;

// The audio group of version 1.13 against the host test library: pausing and resuming cross the
// interface on the stand-in main thread, and another thread is refused. The CTest suite
// (tests/native/test_audio.c) checks what a fork's handler hears.
public sealed class AudioBindingTests(HostFixture host)
{
    private const int WaitMilliseconds = 10000;

    // The host logs a line for each change, so an inverted value or a repeat that counted would
    // show in the lines.
    [Fact]
    public void PausingAndResumingCross()
    {
        const string Active = "Audio is active again.";
        using var lines = new BlockingCollection<string>();
        host.Main.Run(() => NativeHost.SetLogHandler(line => lines.Add(line.Text)));
        try
        {
            host.Main.Run(() =>
            {
                HostAudio.SetActive(false);
                HostAudio.SetActive(false);
                HostAudio.SetActive(true);
            });

            // Lines of the other tests may come between.
            var heard = new List<string>();
            while (heard.LastOrDefault() != Active)
            {
                Assert.True(lines.TryTake(out var text, WaitMilliseconds, TestContext.Current.CancellationToken));
                if (text.StartsWith("Audio is ", StringComparison.Ordinal))
                {
                    heard.Add(text);
                }
            }

            Assert.Equal(["Audio is paused.", Active], heard);
        }
        finally
        {
            host.Main.Run(() => NativeHost.SetLogHandler(null));
        }
    }

    [Fact]
    public void AnotherThreadIsRefused()
    {
        var refused = Assert.Throws<HostException>(() => HostAudio.SetActive(false));
        Assert.Equal(HostStatus.WrongThread, refused.Status);
        Assert.Contains("main thread", refused.Message, StringComparison.Ordinal);
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The frame group of version 1.11 against the host test library. The ring belongs to the process,
// so each test reads from the total it found.
public sealed class FrameBindingTests(HostFixture host)
{
    [Fact]
    public void RecordedPresentsAreReadFromACursor()
    {
        Assert.NotNull(host);
        Span<ulong> times = stackalloc ulong[8];
        var start = NativeHost.ReadFrames(ulong.MaxValue, times).Total;
        for (ulong time = 1; time <= 3; time++)
        {
            HostTestExports.RecordPresent(1000 + time);
        }

        var read = NativeHost.ReadFrames(start, times);

        Assert.Equal(3, read.Count);
        Assert.Equal(start, read.First);
        Assert.Equal(start + 3, read.Total);
        Assert.Equal([1001UL, 1002UL, 1003UL], times[..3].ToArray());
        Assert.Equal(0, NativeHost.ReadFrames(read.Next, times).Count);
    }
}

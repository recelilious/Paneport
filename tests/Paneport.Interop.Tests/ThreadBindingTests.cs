// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The thread group of version 1.24 against the host test library, over the threads of the test
// process.
public sealed class ThreadBindingTests(HostFixture host)
{
    [Fact]
    public void EveryThreadIsReadOnce()
    {
        Assert.NotNull(host);
        var first = NativeHost.ReadThreadTimes();
        var second = NativeHost.ReadThreadTimes();

        Assert.NotEmpty(first);
        Assert.Equal(first.Count, first.Select(time => time.Thread).Distinct().Count());
        Assert.Single(first, time => time.Group == HostThreadGroup.Main);
        // The host event thread, which the fixture's pp_init started, is one of the host's own.
        Assert.Contains(first, time => time.Group == HostThreadGroup.Host);
        var earlier = first.ToDictionary(time => time.Thread, time => time.CpuNs);
        Assert.All(second, time => Assert.True(!earlier.TryGetValue(time.Thread, out var before) || time.CpuNs >= before));
    }

    [Theory]
    [InlineData(0U, HostThreadGroup.Other)]
    [InlineData(1U, HostThreadGroup.Wineserver)]
    [InlineData(7U, HostThreadGroup.Host)]
    [InlineData(8U, HostThreadGroup.Other)]
    [InlineData(uint.MaxValue, HostThreadGroup.Other)]
    public void AnUnknownGroupCountsAsOther(uint native, HostThreadGroup group)
    {
        Assert.Equal(group, NativeHost.ThreadGroupOf(native));
    }
}

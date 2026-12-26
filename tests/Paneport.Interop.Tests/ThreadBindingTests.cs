// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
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
        // No thread of the test process is a marked one, so none has a name to show.
        Assert.All(first, time => Assert.Empty(time.Name));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("wine_dsound_mixer\0left over", "wine_dsound_mixer")]
    [InlineData("0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef")]
    public void ANameEndsAtItsFirstNul(string bytes, string name)
    {
        Assert.Equal(name, NativeHost.ThreadNameOf(Encoding.UTF8.GetBytes(bytes)));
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

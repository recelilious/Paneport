// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;
using Xunit;

namespace Paneport.Core.Tests;

public sealed class NoDockSteamHandoffTests
{
    [Fact]
    public async Task TheLeaseDoesNothingAndMayBeDisposedAnyOftenAndAtOnce()
    {
        var handoff = new NoDockSteamHandoff();

        var first = await handoff.SignOffForDockAsync(TestContext.Current.CancellationToken);
        var second = await handoff.SignOffForDockAsync(TestContext.Current.CancellationToken);

        await first.DisposeAsync();
        await first.DisposeAsync();
        await second.DisposeAsync();
    }

    [Fact]
    public async Task NoTokenIsHandedOver()
    {
        var handoff = new NoDockSteamHandoff();

        Assert.Equal(DockTokenHandover.NothingSaved, await handoff.HandTokenOverAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheChannelOfABuildWithoutADockHostKeepsNothing()
    {
        var channel = new NoDockTokenChannel();

        Assert.False(channel.SetToken(new byte[] { 1, 2, 3 }));
        channel.Clear();
        channel.Clear();
    }
}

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
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// The speed that the pages show: what came in the last five seconds.
public sealed class RateWindowTests
{
    [Fact]
    public void TheFirstSecondIsNotStretchedAndOldBytesLeaveTheWindow()
    {
        var clock = new ManualClock();
        var rate = new RateWindow(clock);
        Assert.Equal(0, rate.PerSecond());

        rate.Add(1000);
        Assert.Equal(1000, rate.PerSecond());
        clock.Advance(TimeSpan.FromSeconds(2));
        rate.Add(3000);
        Assert.Equal(2000, rate.PerSecond());
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(750, rate.PerSecond());
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(0, rate.PerSecond());
    }

    [Fact]
    public void AResetForgetsWhatCame()
    {
        var rate = new RateWindow(new ManualClock());
        rate.Add(1000);

        rate.Reset();

        Assert.Equal(0, rate.PerSecond());
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Jit;

// S5.0.1: the time since the debugger detached, which the phase 1 gate counts from (C-0012
// section 3), over the fake host's JIT status and a clock that moves only when a test moves it.
public sealed class DetachClockTests
{
    private readonly FakeServices _fakes = new();

    private void ReachReady(ulong inStateMilliseconds, ulong verifyingMilliseconds)
    {
        _fakes.Host.JitStatus = new JitStatus
        {
            State = JitState.Ready,
            InStateMilliseconds = inStateMilliseconds,
            VerifyingMilliseconds = verifyingMilliseconds,
        };
        _fakes.Host.Raise(new HostEventInfo(JitPool.StateChangedEvent, (long)JitState.Ready, 0, 0));
    }

    [Fact]
    public void BeforeTheDetachNothingIsKnown()
    {
        _fakes.Host.JitStatus = new JitStatus { State = JitState.Requesting };
        var clock = new DetachClock(_fakes.Jit, _fakes.Time);

        Assert.Null(clock.DetachedAt);
        Assert.Null(clock.SinceDetach);
    }

    [Fact]
    public void ReadyPutsTheDetachTheVerificationAndTheTimeInTheStateBack()
    {
        var clock = new DetachClock(_fakes.Jit, _fakes.Time);
        var now = _fakes.Time.GetUtcNow();

        ReachReady(inStateMilliseconds: 5_000, verifyingMilliseconds: 20_000);

        Assert.Equal(now - TimeSpan.FromSeconds(25), clock.DetachedAt);
        Assert.Equal(TimeSpan.FromSeconds(25), clock.SinceDetach);
    }

    [Fact]
    public void ThePoolThatIsReadyAtTheStartCountsFromTheFirstReading()
    {
        _fakes.Host.JitStatus = new JitStatus { State = JitState.Ready, InStateMilliseconds = 1_000, VerifyingMilliseconds = 2_000 };
        var now = _fakes.Time.GetUtcNow();

        var clock = new DetachClock(_fakes.Jit, _fakes.Time);

        Assert.Equal(now - TimeSpan.FromSeconds(3), clock.DetachedAt);
    }

    [Fact]
    public void TheMomentIsFixedAtTheFirstReadingAndTheWallClockMovesItOn()
    {
        var clock = new DetachClock(_fakes.Jit, _fakes.Time);
        ReachReady(0, 10_000);
        var detached = clock.DetachedAt;

        _fakes.Time.Advance(TimeSpan.FromMinutes(3));
        ReachReady(180_000, 10_000);

        Assert.Equal(detached, clock.DetachedAt);
        Assert.Equal(TimeSpan.FromSeconds(190), clock.SinceDetach);
    }

    [Theory]
    [InlineData(0, "00:00.0")]
    [InlineData(59_999, "00:59.9")]
    [InlineData(192_500, "03:12.5")]
    [InlineData(720_000, "12:00.0")]
    [InlineData(11_100_000, "185:00.0")]
    public void TheTextIsMinutesSecondsAndATenthOfASecond(long milliseconds, string expected) =>
        Assert.Equal(expected, DetachClock.Text(TimeSpan.FromMilliseconds(milliseconds)));
}

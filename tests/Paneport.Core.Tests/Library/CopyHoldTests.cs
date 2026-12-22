// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

// The hold of a copy: the screen stays on beside a running game's own hold, and the background time is
// asked for, given back when it is used up, and asked for again.
public sealed class CopyHoldTests
{
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeBackgroundTime _time = new();
    private readonly KeepAwake _awake;
    private readonly CopyHold _hold;
    private bool _screenOn;

    public CopyHoldTests()
    {
        _awake = new KeepAwake(_dispatcher, on => _screenOn = on);
        _hold = new CopyHold(_dispatcher, _awake, _time, new RecordingLog());
    }

    [Fact]
    public void ACopyKeepsTheScreenOnAndHoldsBackgroundTimeUntilItEnds()
    {
        var copy = _hold.Begin();
        _dispatcher.RunPending();
        Assert.True(_screenOn);
        Assert.Equal(["ask 1"], _time.Calls);

        copy.Dispose();
        copy.Dispose();
        _dispatcher.RunPending();
        Assert.False(_screenOn);
        Assert.Equal(["ask 1", "give back 1"], _time.Calls);

        // Nothing is asked for while no copy runs.
        _hold.EnteredForeground();
        Assert.Equal(2, _time.Calls.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NeitherACopyNorAGameEndsTheOthersHoldOfTheScreen(bool theCopyEndsFirst)
    {
        var copy = _hold.Begin();
        var game = _awake.Hold();
        _dispatcher.RunPending();

        (theCopyEndsFirst ? copy : game).Dispose();
        _dispatcher.RunPending();
        Assert.True(_screenOn);

        (theCopyEndsFirst ? game : copy).Dispose();
        _dispatcher.RunPending();
        Assert.False(_screenOn);
    }

    // iOS ends an app that keeps its background task past the expiration handler.
    [Fact]
    public void TimeThatIsUsedUpIsGivenBackAtOnceAndAskedForAgainInTheForeground()
    {
        var copy = _hold.Begin();
        _dispatcher.RunPending();

        _time.Expire();
        Assert.Equal(["ask 1", "give back 1"], _time.Calls);

        _hold.EnteredForeground();
        _hold.EnteredForeground();
        Assert.Equal(["ask 1", "give back 1", "ask 2"], _time.Calls);

        copy.Dispose();
        _dispatcher.RunPending();
        Assert.Equal(["ask 1", "give back 1", "ask 2", "give back 2"], _time.Calls);
    }

    [Fact]
    public void ARefusalOfBackgroundTimeLeavesTheScreenOnAndGivesNothingBack()
    {
        _time.Refuses = true;
        var copy = _hold.Begin();
        _dispatcher.RunPending();
        Assert.True(_screenOn);

        copy.Dispose();
        _dispatcher.RunPending();
        Assert.False(_screenOn);
        Assert.Empty(_time.Calls);
    }

    private sealed class FakeBackgroundTime : IBackgroundTime
    {
        private Action? _expired;
        private nint _last;

        public bool Refuses { get; set; }

        public List<string> Calls { get; } = [];

        public nint? Ask(Action expired)
        {
            if (Refuses)
            {
                return null;
            }

            _expired = expired;
            _last++;
            Calls.Add($"ask {_last}");
            return _last;
        }

        public void GiveBack(nint time) => Calls.Add($"give back {time}");

        public void Expire() => _expired!();
    }
}

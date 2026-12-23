// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// How a launch turns the app to landscape and how long it waits for the turn, over a screen that turns
// when the test says so.
public sealed class LandscapeHoldTests
{
    private static readonly ScreenPixels s_upright = new(1206, 2622);
    private static readonly ScreenPixels s_landscape = new(2622, 1206);

    private readonly List<bool> _calls = [];
    private readonly FakeTimeProvider _time = new();
    private readonly RecordingLog _log = new();
    private readonly LandscapeHold _hold;
    private ScreenPixels _pixels = s_upright;

    public LandscapeHoldTests() => _hold = new LandscapeHold(_calls.Add, () => _pixels, _time, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AScreenInLandscapeIsHeldWithoutAWait()
    {
        _pixels = s_landscape;

        var wait = _hold.HoldAsync(Token);

        Assert.True(wait.IsCompletedSuccessfully);
        Assert.True(_hold.IsHeld);
        Assert.Equal([true], _calls);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task TheWaitEndsWhenTheScreenHasTurned()
    {
        var wait = _hold.HoldAsync(Token);
        await PassAsync(wait, TimeSpan.FromMilliseconds(400));
        Assert.False(wait.IsCompleted);

        _pixels = s_landscape;
        await PassAsync(wait, TimeSpan.FromMilliseconds(100));

        Assert.True(wait.IsCompletedSuccessfully);
        Assert.True(_hold.IsHeld);
        Assert.Empty(_log.Lines);
        Assert.Equal(0, _time.ActiveTimers);
    }

    // iOS refused, or turns later: the launch goes on, and the hold stays for a turn that still comes.
    [Fact]
    public async Task AScreenThatNeverTurnsEndsTheWaitAtItsBoundWithOneWarning()
    {
        var wait = _hold.HoldAsync(Token);
        await PassAsync(wait, LandscapeHold.Bound - TimeSpan.FromMilliseconds(50));
        Assert.False(wait.IsCompleted);

        await PassAsync(wait, TimeSpan.FromMilliseconds(100));

        Assert.True(wait.IsCompletedSuccessfully);
        Assert.True(_hold.IsHeld);
        Assert.Equal([true], _calls);
        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains("1206x2622", line.Message, StringComparison.Ordinal);
    }

    // The second wait of a launch, right before the game screen shows: iOS refused the first time.
    [Fact]
    public async Task AHeldScreenThatIsUprightIsAskedToTurnAgain()
    {
        var first = _hold.HoldAsync(Token);
        await PassAsync(first, LandscapeHold.Bound + TimeSpan.FromMilliseconds(50));
        Assert.True(first.IsCompletedSuccessfully);

        var second = _hold.HoldAsync(Token);
        await PassAsync(second, TimeSpan.FromMilliseconds(400));
        Assert.False(second.IsCompleted);
        _pixels = s_landscape;
        await PassAsync(second, TimeSpan.FromMilliseconds(100));

        Assert.True(second.IsCompletedSuccessfully);
        Assert.Single(_log.Lines);
        _hold.Release();
        Assert.Equal([true, true, false], _calls);
    }

    [Fact]
    public void AScreenWithoutASizeIsNotWaitedFor()
    {
        _pixels = ScreenPixels.Unknown;

        Assert.True(_hold.HoldAsync(Token).IsCompletedSuccessfully);
        Assert.True(_hold.IsHeld);
    }

    [Fact]
    public async Task ACancelledWaitLeavesTheHoldToItsRelease()
    {
        using var cancellation = new CancellationTokenSource();
        var wait = _hold.HoldAsync(cancellation.Token);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        Assert.True(_hold.IsHeld);

        _hold.Release();
        Assert.False(_hold.IsHeld);
        Assert.Equal([true, false], _calls);
    }

    [Fact]
    public async Task ACancelledLaunchAsksForNothing()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _hold.HoldAsync(new CancellationToken(canceled: true)));

        _hold.Release();
        Assert.Empty(_calls);
    }

    // The game screen is hidden after a run and after a launch that never held anything.
    [Fact]
    public async Task ARunGivesTheOrientationsBackOnceAndTheNextOneHoldsAgain()
    {
        _pixels = s_landscape;
        _hold.Release();
        Assert.Empty(_calls);

        await _hold.HoldAsync(Token);
        _hold.Release();
        _hold.Release();
        await _hold.HoldAsync(Token);

        Assert.Equal([true, false, true], _calls);
    }

    [Fact]
    public void TheLandscapeSizeOfAScreenHasTheLongerSideAcross()
    {
        Assert.Equal(s_landscape, s_upright.ToLandscape());
        Assert.Equal(s_landscape, s_landscape.ToLandscape());
        Assert.Equal(ScreenPixels.Unknown, ScreenPixels.Unknown.ToLandscape());
    }

    // A line of the log or a failed assertion prints a size, and a record prints its properties. One that
    // gave a size of its own would print that one too, without an end.
    [Theory]
    [InlineData(1206, 2622)]
    [InlineData(2622, 1206)]
    public void ASizeCanBePrinted(int width, int height)
    {
        var text = new ScreenPixels(width, height).ToString();

        Assert.Contains($"Width = {width}, Height = {height}", text, StringComparison.Ordinal);
    }

    // Moves the clock in small steps, each once the wait has set its next timer or has ended, since the
    // wait goes on on another thread.
    private async Task PassAsync(Task wait, TimeSpan time)
    {
        var step = TimeSpan.FromMilliseconds(50);
        for (var passed = TimeSpan.Zero; passed < time; passed += step)
        {
            await SettleAsync(wait);
            _time.Advance(step);
        }

        await SettleAsync(wait);
    }

    private async Task SettleAsync(Task wait)
    {
        for (var tries = 0; !wait.IsCompleted && _time.ActiveTimers == 0; tries++)
        {
            Assert.True(tries < 1000, "The wait neither ended nor went on.");
            await Task.Delay(10, Token);
        }
    }
}

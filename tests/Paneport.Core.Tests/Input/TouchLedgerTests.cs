// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/game-view-and-overlay.md section 7: the ledger follows each touch from its
// beginning to its end and counts the ones that went wrong.
public sealed class TouchLedgerTests
{
    public static TheoryData<int[]> LiftOrders() => new()
    {
        { [1, 2, 3, 4, 5] },
        { [5, 4, 3, 2, 1] },
        { [3, 1, 5, 2, 4] },
        { [2, 4, 1, 3, 5] },
    };

    // Touches 1, 3 and 5 belong to the game view and 2 and 4 to the overlay.
    private static TouchOwner OwnerOf(long id) => id % 2 == 1 ? TouchOwner.GameView : TouchOwner.Overlay;

    private static void Report(TouchLedger ledger, long id, TouchPhase phase, TouchOwner? owner = null, bool belongsToGameView = false) =>
        ledger.OnTouch(new TouchSample(id, owner ?? OwnerOf(id), phase, 1, 2, 3, belongsToGameView));

    [Theory]
    [MemberData(nameof(LiftOrders))]
    public void FiveTouchesKeepTheirOwnersWhateverTheLiftOrder(int[] liftOrder)
    {
        var ledger = new TouchLedger();
        for (var id = 1; id <= 5; id++)
        {
            Report(ledger, id, TouchPhase.Began, belongsToGameView: OwnerOf(id) == TouchOwner.GameView);
            Report(ledger, id, TouchPhase.Moved);
        }

        Assert.Equal(5, ledger.Open);
        var down = new List<long> { 1, 2, 3, 4, 5 };
        foreach (var id in liftOrder)
        {
            for (var other = 1; other <= 5; other++)
            {
                Report(ledger, other, TouchPhase.Moved);
            }

            Report(ledger, id, TouchPhase.Ended);
            ledger.OnOpenTouches(down);
            down.Remove(id);
            Assert.Equal(down.Count, ledger.Open);
        }

        Assert.Equal(5, ledger.Began);
        Assert.Equal(5, ledger.Ended);
        Assert.Equal(0, ledger.Cancelled);
        Assert.Equal(0, ledger.Swallowed);
        Assert.Equal(0, ledger.Lost);
        Assert.Equal(0, ledger.Open);
    }

    [Theory]
    [InlineData(TouchOwner.Overlay, true, 1)]
    [InlineData(TouchOwner.Overlay, false, 0)]
    [InlineData(TouchOwner.GameView, true, 0)]
    [InlineData(TouchOwner.GameView, false, 0)]
    public void OnlyTheOverlayCanSwallowABeginningThatBelongedToTheGameView(TouchOwner owner, bool belongsToGameView, long swallowed)
    {
        var ledger = new TouchLedger();

        Report(ledger, 1, TouchPhase.Began, owner, belongsToGameView);

        Assert.Equal(swallowed, ledger.Swallowed);
        Assert.Equal(1, ledger.Began);
        Assert.Equal(1, ledger.Open);
    }

    [Fact]
    public void ATouchThatAnEventNoLongerListsIsLostOnce()
    {
        var ledger = new TouchLedger();
        Report(ledger, 1, TouchPhase.Began);
        Report(ledger, 2, TouchPhase.Began);

        ledger.OnOpenTouches([1]);
        ledger.OnOpenTouches([1]);
        Report(ledger, 2, TouchPhase.Ended);

        Assert.Equal(1, ledger.Lost);
        Assert.Equal(0, ledger.Ended);
        Assert.Equal(1, ledger.Open);
    }

    [Fact]
    public void ATouchThatChangedItsOwnerIsLostOnce()
    {
        var ledger = new TouchLedger();
        Report(ledger, 2, TouchPhase.Began);

        Report(ledger, 2, TouchPhase.Moved, TouchOwner.GameView);
        Report(ledger, 2, TouchPhase.Moved, TouchOwner.GameView);
        Report(ledger, 2, TouchPhase.Ended, TouchOwner.GameView);
        ledger.OnOpenTouches([]);

        Assert.Equal(1, ledger.Lost);
        Assert.Equal(0, ledger.Ended);
        Assert.Equal(0, ledger.Open);
    }

    [Fact]
    public void ACancelledTouchHasEndedAndIsNotLost()
    {
        var ledger = new TouchLedger();
        Report(ledger, 1, TouchPhase.Began);

        Report(ledger, 1, TouchPhase.Cancelled);
        ledger.OnOpenTouches([]);

        Assert.Equal(1, ledger.Cancelled);
        Assert.Equal(0, ledger.Lost);
        Assert.Equal(0, ledger.Open);
    }

    [Fact]
    public void ATouchThatEndedIsNeverLost()
    {
        var ledger = new TouchLedger();
        Report(ledger, 1, TouchPhase.Began);
        Report(ledger, 1, TouchPhase.Ended);

        ledger.OnOpenTouches([]);
        Report(ledger, 1, TouchPhase.Moved, TouchOwner.Overlay);

        Assert.Equal(1, ledger.Ended);
        Assert.Equal(0, ledger.Lost);
    }

    [Fact]
    public void ATouchWhoseBeginningWasNotSeenIsIgnored()
    {
        var ledger = new TouchLedger();

        Report(ledger, 9, TouchPhase.Moved);
        Report(ledger, 9, TouchPhase.Ended);
        Report(ledger, 8, TouchPhase.Cancelled, TouchOwner.Overlay);
        ledger.OnOpenTouches([9]);

        Assert.Equal(0, ledger.Began);
        Assert.Equal(0, ledger.Ended);
        Assert.Equal(0, ledger.Cancelled);
        Assert.Equal(0, ledger.Lost);
        Assert.Equal(0, ledger.Open);
    }

    [Fact]
    public void ResetForgetsOpenTouchesAndIgnoresTheirLaterPhases()
    {
        var ledger = new TouchLedger();
        Report(ledger, 1, TouchPhase.Began);
        Report(ledger, 2, TouchPhase.Began, belongsToGameView: true, owner: TouchOwner.Overlay);

        ledger.Reset();
        Report(ledger, 1, TouchPhase.Ended);
        Report(ledger, 2, TouchPhase.Moved, TouchOwner.GameView);
        ledger.OnOpenTouches([]);

        Assert.Equal(0, ledger.Began);
        Assert.Equal(0, ledger.Ended);
        Assert.Equal(0, ledger.Swallowed);
        Assert.Equal(0, ledger.Lost);
        Assert.Equal(0, ledger.Open);
    }
}

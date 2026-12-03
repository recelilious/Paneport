// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests.OverlayGate;

// docs/design/game-view-and-overlay.md section 8: the touch log has one line for each touch with
// its number, owner and phase, the newest first, and is bounded.
public sealed class TouchLogTests
{
    [Fact]
    public void ALineFollowsItsTouchAndTheNewestComesFirst()
    {
        var log = new TouchLog(8);

        Assert.True(log.Update(1, TouchOwner.GameView, TouchPhase.Began));
        Assert.True(log.Update(2, TouchOwner.Overlay, TouchPhase.Began));
        Assert.True(log.Update(1, TouchOwner.GameView, TouchPhase.Moved));

        Assert.Equal(["#2 overlay Began", "#1 game view Moved"], log.Lines);
    }

    [Fact]
    public void ManyMovedReportsChangeNothingAfterTheFirst()
    {
        var log = new TouchLog(8);
        log.Update(1, TouchOwner.GameView, TouchPhase.Began);

        Assert.True(log.Update(1, TouchOwner.GameView, TouchPhase.Moved));
        for (var i = 0; i < 100; i++)
        {
            Assert.False(log.Update(1, TouchOwner.GameView, TouchPhase.Moved));
        }

        Assert.True(log.Update(1, TouchOwner.GameView, TouchPhase.Ended));
        Assert.Equal(["#1 game view Ended"], log.Lines);
    }

    [Fact]
    public void TheLogIsBoundedAndKeepsTheNewest()
    {
        var log = new TouchLog(3);
        for (var id = 1; id <= 10; id++)
        {
            log.Update(id, TouchOwner.Overlay, TouchPhase.Began);
        }

        Assert.Equal(["#10 overlay Began", "#9 overlay Began", "#8 overlay Began"], log.Lines);

        log.Capacity = 2;
        Assert.Equal(["#10 overlay Began", "#9 overlay Began"], log.Lines);

        log.Clear();
        Assert.Empty(log.Lines);
    }
}

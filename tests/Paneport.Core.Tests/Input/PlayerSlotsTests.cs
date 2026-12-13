// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 7: the lowest free slot, kept until the controller goes.
public sealed class PlayerSlotsTests
{
    private readonly PlayerSlots _slots = new();

    [Fact]
    public void ControllersTakeTheLowestFreeSlotsInOrder()
    {
        Assert.Equal(0, _slots.Connect(new object()));
        Assert.Equal(1, _slots.Connect(new object()));
        Assert.Equal(2, _slots.Connect(new object()));
        Assert.Equal(3, _slots.Connect(new object()));
        Assert.Equal(4, _slots.Connected);
    }

    [Fact]
    public void AFifthControllerGetsNoSlot()
    {
        for (var index = 0; index < PlayerSlots.Count; index++)
        {
            _slots.Connect(new object());
        }

        var fifth = new object();

        Assert.Equal(-1, _slots.Connect(fifth));
        Assert.Equal(-1, _slots.SlotOf(fifth));
        Assert.Equal(4, _slots.Connected);
    }

    [Fact]
    public void AControllerKeepsItsSlotWhenAnotherOneGoes()
    {
        var first = new object();
        var second = new object();
        _slots.Connect(first);
        _slots.Connect(second);

        Assert.Equal(0, _slots.Disconnect(first));

        Assert.Equal(1, _slots.SlotOf(second));
        Assert.Equal(1, _slots.Connected);
    }

    [Fact]
    public void AFreedSlotGoesToTheNextController()
    {
        var first = new object();
        _slots.Connect(first);
        _slots.Connect(new object());
        _slots.Connect(new object());
        _slots.Disconnect(first);

        Assert.Equal(0, _slots.Connect(new object()));
    }

    [Fact]
    public void ConnectingTwiceKeepsTheSlot()
    {
        var controller = new object();
        _slots.Connect(new object());
        Assert.Equal(1, _slots.Connect(controller));

        Assert.Equal(1, _slots.Connect(controller));
        Assert.Equal(2, _slots.Connected);
    }

    [Fact]
    public void DisconnectingAnUnknownControllerChangesNothing()
    {
        _slots.Connect(new object());

        Assert.Equal(-1, _slots.Disconnect(new object()));
        Assert.Equal(1, _slots.Connected);
    }

    [Fact]
    public void ASlotKnowsItsController()
    {
        var controller = new object();
        _slots.Connect(controller);

        Assert.Same(controller, _slots.KeyOf(0));
        Assert.Null(_slots.KeyOf(1));
        Assert.Null(_slots.KeyOf(-1));
        Assert.Null(_slots.KeyOf(9));
    }
}

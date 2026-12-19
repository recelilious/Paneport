// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests;

// What the device test flavor's Input page shows (tests/device/InputText.cs and InputEventLog.cs,
// docs/design/input.md section 11): the names of buttons, the line of each slot and of each kind of
// event, the whole page, and the log of the last twelve events with its count of dropped ones.
public sealed class InputTextTests
{
    [Fact]
    public void ButtonsAreNamedInOneOrderAndUnknownBitsAreShownInHex()
    {
        Assert.Equal("none", InputText.ButtonNames(0));
        Assert.Equal("A+B", InputText.ButtonNames((uint)(PadButtons.B | PadButtons.A)));
        Assert.Equal("DPadUp+Menu+LB+Y", InputText.ButtonNames((uint)(PadButtons.Y | PadButtons.LeftShoulder | PadButtons.Menu | PadButtons.DPadUp)));
        Assert.Equal("A+0x400", InputText.ButtonNames(0x1400));
    }

    [Fact]
    public void ASlotShowsItsPacketAndStateOrThatItIsEmpty()
    {
        var state = InputEvent.Gamepad(1, new PadState(PadButtons.A | PadButtons.B, 12, 255, -32768, 32767, 0, -5));

        Assert.Equal("Slot 1: packet 7, buttons A+B, LT 12, RT 255, L (-32768, 32767), R (0, -5)", InputText.Slot(1, 7, state));
        Assert.Equal("Slot 2: empty (packet 9)", InputText.Slot(2, 9, InputEvent.GamepadGone(2)));
    }

    [Fact]
    public void EachKindOfEventHasItsLine()
    {
        Assert.Equal("key A (usage 4) down", InputText.Event(InputEvent.Key(4, true)));
        Assert.Equal("key Z (usage 29) up", InputText.Event(InputEvent.Key(29, false)));
        Assert.Equal("key 1 (usage 30) down", InputText.Event(InputEvent.Key(30, true)));
        Assert.Equal("key 0 (usage 39) down", InputText.Event(InputEvent.Key(39, true)));
        Assert.Equal("key LeftControl (usage 224) up", InputText.Event(InputEvent.Key(224, false)));
        Assert.Equal("key usage 100 down", InputText.Event(InputEvent.Key(100, true)));
        Assert.Equal("mouse moved +5, -3", InputText.Event(InputEvent.MouseMove(5, -3)));
        Assert.Equal("mouse moved 0, +1", InputText.Event(InputEvent.MouseMove(0, 1)));
        Assert.Equal("mouse at 32768, 100", InputText.Event(InputEvent.MousePosition(32768, 100)));
        Assert.Equal("mouse right up", InputText.Event(InputEvent.MouseButton(MouseButton.Right, false)));
        Assert.Equal("mouse extra 1 down", InputText.Event(InputEvent.MouseButton(MouseButton.Extra1, true)));
        Assert.Equal("wheel 0, +120", InputText.Event(InputEvent.MouseWheel(0, 120)));
        Assert.Equal("pad 2 gone", InputText.Event(InputEvent.GamepadGone(2)));
        Assert.Equal("pad 0 A", InputText.Event(InputEvent.Gamepad(0, new PadState(PadButtons.A))));
        Assert.Equal(
            "touch 2 ended at 10, 20",
            InputText.Event(new InputEvent { Kind = InputEventKind.Touch, Id = 2, State = 3, X = 10, Y = 20 }));
        Assert.Equal("event of kind 99", InputText.Event(new InputEvent { Kind = (InputEventKind)99 }));
    }

    [Fact]
    public void ThePageListsTheSourcesTheFourSlotsAndTheNewestEventsFirst()
    {
        var events = new InputEventLog();
        events.Add(InputEvent.Key(4, true));
        events.Add(InputEvent.Key(4, false));
        events.AddDropped(3);
        events.AddDropped(2);
        (uint Packet, InputEvent State)[] slots =
        [
            (0, default),
            (5, InputEvent.Gamepad(1, new PadState(PadButtons.View))),
            (0, default),
            (1, default),
        ];

        var text = InputText.Page(InputText.Sources(1, true, 0), slots, events).ReplaceLineEndings("\n");

        Assert.Equal(
            "Found: controllers 1, keyboard yes, mice 0.\n"
            + "\n"
            + "Gamepad slots, as the host holds them\n"
            + "Slot 0: empty (packet 0)\n"
            + "Slot 1: packet 5, buttons View, LT 0, RT 0, L (0, 0), R (0, 0)\n"
            + "Slot 2: empty (packet 0)\n"
            + "Slot 3: empty (packet 1)\n"
            + "\n"
            + "Last events, newest first. Dropped by the host's full queue: 5.\n"
            + "key A (usage 4) up\n"
            + "key A (usage 4) down",
            text);
    }

    [Fact]
    public void ThePageSaysWhenNoEventCameYet()
    {
        var text = InputText.Page(InputText.Sources(0, false, 2), [], new InputEventLog());

        Assert.Contains("Found: controllers 0, keyboard no, mice 2.", text, StringComparison.Ordinal);
        Assert.EndsWith("none yet", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLogKeepsTheNewestTwelveAndCountsWhatTheHostDropped()
    {
        var events = new InputEventLog();
        for (var usage = 1; usage <= 15; usage++)
        {
            events.Add(InputEvent.Key(usage, true));
        }

        events.AddDropped(4);
        events.AddDropped(0);
        events.AddDropped(1);

        var newest = events.Newest();
        Assert.Equal(InputEventLog.Capacity, events.Count);
        Assert.Equal(12, newest.Count);
        Assert.Equal(15u, newest[0].Code);
        Assert.Equal(4u, newest[^1].Code);
        Assert.Equal(5, events.Dropped);

        events.Clear();

        Assert.Empty(events.Newest());
        Assert.Equal(0, events.Dropped);
        Assert.Equal(0, events.Count);
    }

    [Fact]
    public void TheStartTextsAreOneLineEach()
    {
        Assert.DoesNotContain('\n', InputText.Starting);
        Assert.DoesNotContain('\n', InputText.Slow);
        Assert.Contains("5 seconds", InputText.Slow, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLogGivesEventsBackInOrderBeforeItIsFull()
    {
        var events = new InputEventLog();
        events.Add(InputEvent.Key(1, true));
        events.Add(InputEvent.Key(2, true));

        Assert.Equal(new uint[] { 2, 1 }, events.Newest().Select(item => item.Code));
    }
}

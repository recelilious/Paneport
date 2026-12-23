// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// What the events of the router add up to, for the pages that show input.
public sealed class InputStateTests
{
    [Fact]
    public void AGamepadShowsItsWholeStateUntilItIsGone()
    {
        var pad = new PadState(PadButtons.A | PadButtons.Y, 12, 255, -32768, 32767, -1, 5);
        var state = new InputState();

        state.Apply(InputEvent.Gamepad(3, pad));

        Assert.Equal(pad, state.Pad(3));
        Assert.Null(state.Pad(0));
        state.Apply(InputEvent.GamepadGone(3));
        Assert.Null(state.Pad(3));
    }

    [Fact]
    public void AKeyAndAMouseButtonAreHeldUntilTheyAreReleased()
    {
        var state = new InputState();

        state.Apply(InputEvent.Key(26, true));
        state.Apply(InputEvent.Key(26, true));
        state.Apply(InputEvent.Key(4, true));
        state.Apply(InputEvent.MouseButton(MouseButton.Right, true));

        Assert.Equal(new uint[] { 26, 4 }, state.Keys);
        Assert.Equal(new uint[] { 2 }, state.MouseButtons);
        state.Apply(InputEvent.Key(26, false));
        state.Apply(InputEvent.Key(5, false));
        state.Apply(InputEvent.MouseButton(MouseButton.Right, false));
        Assert.Equal(new uint[] { 4 }, state.Keys);
        Assert.Empty(state.MouseButtons);
    }

    [Fact]
    public void MotionAndWheelAreSummed()
    {
        var state = new InputState();

        state.Apply(InputEvent.MouseMove(5, -3));
        state.Apply(InputEvent.MouseMove(-15, -4));
        state.Apply(InputEvent.MouseWheel(0, 120));
        state.Apply(InputEvent.MouseWheel(30, 120));

        Assert.Equal((-10, -7, 30, 240), (state.MovedX, state.MovedY, state.WheelX, state.WheelY));
    }

    [Theory]
    [InlineData(TouchPhase.Ended)]
    [InlineData(TouchPhase.Cancelled)]
    public void AFingerIsWhereItMovedUntilItLiftsOrIsCancelled(TouchPhase end)
    {
        var state = new InputState();

        state.Apply(InputEvent.Touch(7, TouchPhase.Began, 10, 20));
        state.Apply(InputEvent.Touch(8, TouchPhase.Began, 1, 2));
        state.Apply(InputEvent.Touch(7, TouchPhase.Moved, 30, 40));

        Assert.Equal([new InputTouch(7, 30, 40), new InputTouch(8, 1, 2)], state.Touches);
        state.Apply(InputEvent.Touch(7, end, 0, 0));
        Assert.Equal([new InputTouch(8, 1, 2)], state.Touches);

        // A move without a beginning is a finger that began elsewhere.
        state.Apply(InputEvent.Touch(9, TouchPhase.Moved, 1, 1));
        Assert.Single(state.Touches);
    }

    [Fact]
    public void AReaderThatLostEventsLetsGoOfWhatIsHeldAndKeepsTheGamepads()
    {
        var state = Full();

        state.ReleaseHeld();

        Assert.Empty(state.Keys);
        Assert.Empty(state.MouseButtons);
        Assert.Empty(state.Touches);
        Assert.NotNull(state.Pad(0));
        Assert.Equal(5, state.MovedX);
    }

    [Fact]
    public void ClearForgetsEverything()
    {
        var state = Full();

        state.Clear();

        Assert.Empty(state.Keys);
        Assert.Empty(state.MouseButtons);
        Assert.Empty(state.Touches);
        Assert.Null(state.Pad(0));
        Assert.Equal((0, 0, 0, 0), (state.MovedX, state.MovedY, state.WheelX, state.WheelY));
    }

    [Fact]
    public void AnEventOfAnUnknownKindOrSlotChangesNothing()
    {
        var state = new InputState();

        state.Apply(new InputEvent { Kind = (InputEventKind)99, Code = 4, State = 1 });
        state.Apply(new InputEvent { Kind = InputEventKind.Gamepad, Id = PlayerSlots.Count, State = 1 });

        Assert.Empty(state.Keys);
        Assert.All(Enumerable.Range(0, PlayerSlots.Count), slot => Assert.Null(state.Pad(slot)));
    }

    [Fact]
    public void ATouchEventHasThePhasesOfTheHostInterface()
    {
        Assert.Equal(1u, InputEvent.Touch(1, TouchPhase.Began, 0, 0).State);
        Assert.Equal(2u, InputEvent.Touch(1, TouchPhase.Moved, 0, 0).State);
        Assert.Equal(3u, InputEvent.Touch(1, TouchPhase.Ended, 0, 0).State);
        Assert.Equal(4u, InputEvent.Touch(1, TouchPhase.Cancelled, 0, 0).State);
    }

    private static InputState Full()
    {
        var state = new InputState();
        state.Apply(InputEvent.Gamepad(0, new PadState(PadButtons.B)));
        state.Apply(InputEvent.Key(4, true));
        state.Apply(InputEvent.MouseButton(MouseButton.Left, true));
        state.Apply(InputEvent.MouseMove(5, 6));
        state.Apply(InputEvent.MouseWheel(7, 8));
        state.Apply(InputEvent.Touch(1, TouchPhase.Began, 1, 1));
        return state;
    }
}

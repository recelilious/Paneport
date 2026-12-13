// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// The factories fill the members that input.h names for each kind and leave the others 0, because
// the host rejects a batch with a stray member.
public sealed class InputEventTests
{
    [Fact]
    public void AGamepadCarriesItsWholeState()
    {
        var state = new PadState(PadButtons.A | PadButtons.DPadUp, 7, 250, -32767, 32767, -5, 6);

        var inputEvent = InputEvent.Gamepad(2, state);

        Assert.Equal(
            new InputEvent
            {
                Kind = InputEventKind.Gamepad,
                Id = 2,
                Code = 0x1001,
                State = 1,
                X = -32767,
                Y = 32767,
                RightX = -5,
                RightY = 6,
                LeftTrigger = 7,
                RightTrigger = 250,
            },
            inputEvent);
    }

    [Fact]
    public void AGoneGamepadCarriesZeroes() =>
        Assert.Equal(new InputEvent { Kind = InputEventKind.Gamepad, Id = 3 }, InputEvent.GamepadGone(3));

    [Fact]
    public void KeysAndButtonsUseCodeAndStateOnly()
    {
        Assert.Equal(new InputEvent { Kind = InputEventKind.Key, Code = 0x04, State = 1 }, InputEvent.Key(4, true));
        Assert.Equal(new InputEvent { Kind = InputEventKind.Key, Code = 0xE0, State = 0 }, InputEvent.Key(0xE0, false));
        Assert.Equal(
            new InputEvent { Kind = InputEventKind.MouseButton, Code = 2, State = 1 },
            InputEvent.MouseButton(MouseButton.Right, true));
    }

    [Fact]
    public void MotionPositionAndWheelUseXAndYOnly()
    {
        Assert.Equal(new InputEvent { Kind = InputEventKind.MouseMove, X = -3, Y = 4 }, InputEvent.MouseMove(-3, 4));
        Assert.Equal(new InputEvent { Kind = InputEventKind.MousePosition, X = 65535, Y = 0 }, InputEvent.MousePosition(65535, 0));
        Assert.Equal(new InputEvent { Kind = InputEventKind.MouseWheel, X = 120, Y = -240 }, InputEvent.MouseWheel(120, -240));
    }

    [Fact]
    public void TheKindsAndButtonsHaveTheValuesOfTheHeader()
    {
        Assert.Equal([1u, 2u, 3u, 4u, 5u, 6u, 7u], Enum.GetValues<InputEventKind>().Select(kind => (uint)kind).Order());
        Assert.Equal([1u, 2u, 3u, 4u, 5u], Enum.GetValues<MouseButton>().Select(button => (uint)button).Order());
    }

    [Fact]
    public void TheNullSinkTakesEverything() => NullInputSink.Instance.Submit([InputEvent.Key(4, true)]);
}

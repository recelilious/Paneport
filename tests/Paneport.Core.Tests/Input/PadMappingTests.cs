// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 2: a reading becomes XInput's units, clamped, with NaN as 0 and
// halves rounded away from zero.
public sealed class PadMappingTests
{
    public static TheoryData<string, PadButtons> Buttons() => new()
    {
        { nameof(PadReading.DPadUp), PadButtons.DPadUp },
        { nameof(PadReading.DPadDown), PadButtons.DPadDown },
        { nameof(PadReading.DPadLeft), PadButtons.DPadLeft },
        { nameof(PadReading.DPadRight), PadButtons.DPadRight },
        { nameof(PadReading.Menu), PadButtons.Menu },
        { nameof(PadReading.View), PadButtons.View },
        { nameof(PadReading.LeftThumb), PadButtons.LeftThumb },
        { nameof(PadReading.RightThumb), PadButtons.RightThumb },
        { nameof(PadReading.LeftShoulder), PadButtons.LeftShoulder },
        { nameof(PadReading.RightShoulder), PadButtons.RightShoulder },
        { nameof(PadReading.A), PadButtons.A },
        { nameof(PadReading.B), PadButtons.B },
        { nameof(PadReading.X), PadButtons.X },
        { nameof(PadReading.Y), PadButtons.Y },
    };

    [Fact]
    public void TheButtonsHaveXInputsMasks()
    {
        Assert.Equal(0x0001, (int)PadButtons.DPadUp);
        Assert.Equal(0x0002, (int)PadButtons.DPadDown);
        Assert.Equal(0x0004, (int)PadButtons.DPadLeft);
        Assert.Equal(0x0008, (int)PadButtons.DPadRight);
        Assert.Equal(0x0010, (int)PadButtons.Menu);
        Assert.Equal(0x0020, (int)PadButtons.View);
        Assert.Equal(0x0040, (int)PadButtons.LeftThumb);
        Assert.Equal(0x0080, (int)PadButtons.RightThumb);
        Assert.Equal(0x0100, (int)PadButtons.LeftShoulder);
        Assert.Equal(0x0200, (int)PadButtons.RightShoulder);
        Assert.Equal(0x1000, (int)PadButtons.A);
        Assert.Equal(0x2000, (int)PadButtons.B);
        Assert.Equal(0x4000, (int)PadButtons.X);
        Assert.Equal(0x8000, (int)PadButtons.Y);
    }

    [Theory]
    [MemberData(nameof(Buttons))]
    public void EachButtonMapsToItsOwnBit(string name, PadButtons expected)
    {
        var state = PadMapping.ToState(With(name));

        Assert.Equal(expected, state.Buttons);
        Assert.Equal(new PadState(expected), state);
    }

    [Fact]
    public void EveryButtonTogetherFillsTheMaskOfTheHost()
    {
        var all = new PadReading
        {
            DPadUp = true,
            DPadDown = true,
            DPadLeft = true,
            DPadRight = true,
            Menu = true,
            View = true,
            LeftThumb = true,
            RightThumb = true,
            LeftShoulder = true,
            RightShoulder = true,
            A = true,
            B = true,
            X = true,
            Y = true,
        };

        Assert.Equal(0xF3FF, (int)PadMapping.ToState(all).Buttons);
    }

    [Fact]
    public void NoButtonGivesNoBits() => Assert.Equal(PadState.Neutral, PadMapping.ToState(default));

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(1f, 255)]
    [InlineData(0.5f, 128)]
    [InlineData(0.001f, 0)]
    [InlineData(0.998f, 254)]
    [InlineData(-1f, 0)]
    [InlineData(7f, 255)]
    [InlineData(float.PositiveInfinity, 255)]
    [InlineData(float.NegativeInfinity, 0)]
    [InlineData(float.NaN, 0)]
    public void TriggersGoFromZeroTo255(float value, int expected)
    {
        var state = PadMapping.ToState(new PadReading { LeftTrigger = value, RightTrigger = value });

        Assert.Equal(expected, state.LeftTrigger);
        Assert.Equal(expected, state.RightTrigger);
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(1f, 32767)]
    [InlineData(-1f, -32767)]
    [InlineData(0.5f, 16384)]
    [InlineData(-0.5f, -16384)]
    [InlineData(2.5f, 32767)]
    [InlineData(-9f, -32767)]
    [InlineData(float.PositiveInfinity, 32767)]
    [InlineData(float.NegativeInfinity, -32767)]
    [InlineData(float.NaN, 0)]
    [InlineData(0.00001f, 0)]
    public void SticksGoToPlusOrMinus32767(float value, int expected)
    {
        var state = PadMapping.ToState(new PadReading { LeftX = value, LeftY = value, RightX = value, RightY = value });

        Assert.Equal(expected, state.LeftX);
        Assert.Equal(expected, state.LeftY);
        Assert.Equal(expected, state.RightX);
        Assert.Equal(expected, state.RightY);
    }

    [Fact]
    public void EachAxisAndTriggerKeepsItsOwnPlace()
    {
        var state = PadMapping.ToState(new PadReading
        {
            LeftTrigger = 0.2f,
            RightTrigger = 0.4f,
            LeftX = -0.1f,
            LeftY = 0.3f,
            RightX = 0.6f,
            RightY = -0.8f,
        });

        Assert.Equal(new PadState(PadButtons.None, 51, 102, -3277, 9830, 19660, -26214), state);
    }

    private static PadReading With(string button) => button switch
    {
        nameof(PadReading.DPadUp) => new PadReading { DPadUp = true },
        nameof(PadReading.DPadDown) => new PadReading { DPadDown = true },
        nameof(PadReading.DPadLeft) => new PadReading { DPadLeft = true },
        nameof(PadReading.DPadRight) => new PadReading { DPadRight = true },
        nameof(PadReading.Menu) => new PadReading { Menu = true },
        nameof(PadReading.View) => new PadReading { View = true },
        nameof(PadReading.LeftThumb) => new PadReading { LeftThumb = true },
        nameof(PadReading.RightThumb) => new PadReading { RightThumb = true },
        nameof(PadReading.LeftShoulder) => new PadReading { LeftShoulder = true },
        nameof(PadReading.RightShoulder) => new PadReading { RightShoulder = true },
        nameof(PadReading.A) => new PadReading { A = true },
        nameof(PadReading.B) => new PadReading { B = true },
        nameof(PadReading.X) => new PadReading { X = true },
        nameof(PadReading.Y) => new PadReading { Y = true },
        _ => throw new ArgumentOutOfRangeException(nameof(button)),
    };
}

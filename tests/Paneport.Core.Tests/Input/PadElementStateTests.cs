// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// What a drawn control shows of a real controller's state, for the drawing of the Input check page.
public sealed class PadElementStateTests
{
    [Fact]
    public void ADrawnControlShowsItsPartOfTheState()
    {
        var pad = new PadState(PadButtons.A | PadButtons.DPadUp | PadButtons.DPadLeft, 51, 255, 32767, 32767, -16384, 0);

        PadElementState shown(string id) => PadElementState.Of(PadLayout.Standard.Elements.Single(element => element.Id == id), pad);

        Assert.Equal(new PadElementState(true, PadButtons.A), shown("a"));
        Assert.Equal(new PadElementState(), shown("b"));
        Assert.Equal(new PadElementState(true, PadButtons.DPadUp | PadButtons.DPadLeft), shown("dpad"));
        Assert.Equal(new PadElementState(Fill: 0.2), shown("lt"));
        Assert.Equal(new PadElementState(true, Fill: 1), shown("rt"));
        Assert.Equal(-0.5, shown("right-stick").DeflectionX, 3);

        // The corner of a square stick lies on the circle.
        Assert.Equal(Math.Sqrt(0.5), shown("left-stick").DeflectionX, 6);
        Assert.Equal(Math.Sqrt(0.5), shown("left-stick").DeflectionY, 6);
    }
}

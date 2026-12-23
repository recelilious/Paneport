// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// The names on the pages that show input.
public sealed class InputNamesTests
{
    [Fact]
    public void ButtonsAreNamedInOneOrderAndUnknownBitsAreShownInHex()
    {
        Assert.Equal("none", InputNames.OfPadButtons(0));
        Assert.Equal("A+B", InputNames.OfPadButtons((uint)(PadButtons.B | PadButtons.A)));
        Assert.Equal(
            "DPadUp+Menu+LB+Y",
            InputNames.OfPadButtons((uint)(PadButtons.Y | PadButtons.LeftShoulder | PadButtons.Menu | PadButtons.DPadUp)));
        Assert.Equal("A+0x400", InputNames.OfPadButtons(0x1400));
    }

    [Fact]
    public void KeysKeepTheOrderInWhichTheyWentDownAndOneWithoutANameShowsItsUsage()
    {
        Assert.Equal("none", InputNames.OfKeys([]));
        Assert.Equal("LeftShift+W+usage 100", InputNames.OfKeys([225, 26, 100]));
        Assert.Equal("F1", InputNames.OfKey(58));
        Assert.Equal("F12", InputNames.OfKey(69));
        Assert.Null(InputNames.OfKey(70));
    }

    [Fact]
    public void MouseButtonsAreNamed()
    {
        Assert.Equal("none", InputNames.OfMouseButtons([]));
        Assert.Equal("right+extra 2+button 9", InputNames.OfMouseButtons([2, 5, 9]));
    }
}

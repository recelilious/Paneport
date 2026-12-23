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
        Assert.Equal("LeftShift+W+usage 104", InputNames.OfKeys([225, 26, 104]));
        Assert.Equal("F1", InputNames.OfKey(58));
        Assert.Equal("F12", InputNames.OfKey(69));
    }

    [Theory]
    [InlineData(45, "Minus Equals LeftBracket RightBracket Backslash NonUSHash Semicolon Quote Backquote Comma Period Slash CapsLock F1")]
    [InlineData(69, "F12 PrintScreen ScrollLock Pause Insert")]
    [InlineData(82, "Up NumLock NumpadSlash NumpadAsterisk NumpadMinus NumpadPlus NumpadEnter Numpad1")]
    [InlineData(97, "Numpad9 Numpad0 NumpadPeriod NonUSBackslash Application")]
    public void TheKeysOfAFullKeyboardHaveNamesInTheOrderOfTheirUsages(uint first, string names) =>
        Assert.Equal(names.Split(' '), Enumerable.Range((int)first, names.Split(' ').Length).Select(usage => InputNames.OfKey((uint)usage)));

    [Fact]
    public void NoKeyFromAToTheKeypadLacksAName() =>
        Assert.DoesNotContain(null, Enumerable.Range(4, 98).Select(usage => InputNames.OfKey((uint)usage)));

    [Fact]
    public void MouseButtonsAreNamed()
    {
        Assert.Equal("none", InputNames.OfMouseButtons([]));
        Assert.Equal("right+extra 2+button 9", InputNames.OfMouseButtons([2, 5, 9]));
    }
}

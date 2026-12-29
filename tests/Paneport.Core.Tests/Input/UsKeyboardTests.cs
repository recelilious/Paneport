// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;
using Paneport.Core.Input;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 7.1: the key of every character that can be typed.
public sealed partial class UsKeyboardTests
{
    // The key caps of a US keyboard, by usage, without and with Shift, written apart from the table.
    private static readonly Dictionary<int, string> s_caps = new()
    {
        [0x04] = "aA",
        [0x05] = "bB",
        [0x06] = "cC",
        [0x07] = "dD",
        [0x08] = "eE",
        [0x09] = "fF",
        [0x0a] = "gG",
        [0x0b] = "hH",
        [0x0c] = "iI",
        [0x0d] = "jJ",
        [0x0e] = "kK",
        [0x0f] = "lL",
        [0x10] = "mM",
        [0x11] = "nN",
        [0x12] = "oO",
        [0x13] = "pP",
        [0x14] = "qQ",
        [0x15] = "rR",
        [0x16] = "sS",
        [0x17] = "tT",
        [0x18] = "uU",
        [0x19] = "vV",
        [0x1a] = "wW",
        [0x1b] = "xX",
        [0x1c] = "yY",
        [0x1d] = "zZ",
        [0x1e] = "1!",
        [0x1f] = "2@",
        [0x20] = "3#",
        [0x21] = "4$",
        [0x22] = "5%",
        [0x23] = "6^",
        [0x24] = "7&",
        [0x25] = "8*",
        [0x26] = "9(",
        [0x27] = "0)",
        [0x2c] = " ",
        [0x2d] = "-_",
        [0x2e] = "=+",
        [0x2f] = "[{",
        [0x30] = "]}",
        [0x31] = "\\|",
        [0x33] = ";:",
        [0x34] = "'\"",
        [0x35] = "`~",
        [0x36] = ",<",
        [0x37] = ".>",
        [0x38] = "/?",
    };

    [Fact]
    public void EveryPrintableAsciiCharacterHasItsKey()
    {
        for (var character = ' '; character <= '~'; character++)
        {
            var (usage, cap) = s_caps.Single(entry => entry.Value.Contains(character, StringComparison.Ordinal));

            Assert.True(UsKeyboard.TryFind(character, out var key), $"U+{(int)character:X4}");
            Assert.Equal(Key(usage, cap.IndexOf(character, StringComparison.Ordinal) == 1), key);
        }
    }

    [Theory]
    [InlineData('\n', 0x28)]
    [InlineData('\r', 0x28)]
    [InlineData('\t', 0x2b)]
    public void ReturnAndTabHaveTheirKeys(char character, int usage)
    {
        Assert.True(UsKeyboard.TryFind(character, out var key));
        Assert.Equal(new UsKey(usage), key);
        Assert.Equal(new UsKey(0x2a), UsKeyboard.Backspace);
    }

    // An accent, a Chinese character, a curly quote, a no-break space, half of an emoji, and the
    // control characters around the printable ones.
    [Theory]
    [InlineData(0x00e9)]
    [InlineData(0x4e2d)]
    [InlineData(0x201c)]
    [InlineData(0x00a0)]
    [InlineData(0xd83d)]
    [InlineData(0x0000)]
    [InlineData(0x0008)]
    [InlineData(0x001b)]
    [InlineData(0x007f)]
    public void ACharacterWithoutAKeyIsNotFound(int character) =>
        Assert.False(UsKeyboard.TryFind((char)character, out _));

    // The harness's case input_text presses keys and compares the characters that a Windows program gets.
    // The harness cannot run .NET, so this test holds its keys to the ones that the app presses.
    [Fact]
    public void TheHarnessPressesTheKeysOfTheTable()
    {
        var typed = new List<char>();
        foreach (Match row in Row().Matches(File.ReadAllText(CompatTestFiles.Repository("tests", "runtime", "harness", "input_script.c"))))
        {
            var character = (char)Hex(row.Groups["character"].Value);
            typed.Add(character);
            var key = UsKeyboard.Backspace;
            Assert.True(character == '\b' || UsKeyboard.TryFind(character, out key), $"U+{(int)character:X4}");
            Assert.Equal(Key(Hex(row.Groups["usage"].Value), row.Groups["shifted"].Success), key);
        }

        Assert.Equal(['\b', '\t', '\r', .. Enumerable.Range(' ', '~' - ' ' + 1).Select(value => (char)value)], typed.Order());
    }

    private static UsKey Key(int usage, bool shifted) => new(usage, shifted ? KeyModifiers.Shift : KeyModifiers.None);

    private static int Hex(string digits) => int.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    [GeneratedRegex("""TYPE(?<shifted>_SHIFTED)?_STEP\(0x(?<usage>[0-9a-f]{2}), "[0-9a-f]{2}", "[0-9a-f]{3}", "(?<character>[0-9a-f]{4})"\),""")]
    private static partial Regex Row();
}

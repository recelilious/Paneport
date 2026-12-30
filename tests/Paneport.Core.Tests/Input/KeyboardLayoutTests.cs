// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Input;

// The keys of the app's own keyboard (input.md section 7.1).
public sealed class KeyboardLayoutTests
{
    public static TheoryData<KeyboardPage> Pages() => [KeyboardPage.Main, KeyboardPage.More];

    [Theory]
    [MemberData(nameof(Pages))]
    public void EveryKeyFitsThePageNoneLiesOnAnotherAndEveryUsageHasAName(KeyboardPage page)
    {
        var keys = KeyboardLayout.KeysOf(page);
        var rows = KeyboardLayout.RowsOf(page);

        Assert.All(keys, key =>
        {
            Assert.True(key.X >= 0 && key.X + key.Width <= KeyboardLayout.Columns, key.Name);
            Assert.True(key.Y >= 0 && key.Y + key.Height <= rows, key.Name);
            Assert.All(key.Usages, usage => Assert.NotNull(InputNames.OfKey((uint)usage)));
            Assert.NotEmpty(key.Word);
            Assert.NotEmpty(key.Name);
        });
        for (var one = 0; one < keys.Count; one++)
        {
            for (var other = one + 1; other < keys.Count; other++)
            {
                var (first, second) = (keys[one], keys[other]);
                Assert.False(
                    first.X < second.X + second.Width && second.X < first.X + first.Width
                        && first.Y < second.Y + second.Height && second.Y < first.Y + first.Height,
                    $"{first.Name} and {second.Name}");
            }
        }

        // The same list, so that a view draws it once.
        Assert.Same(keys, KeyboardLayout.KeysOf(page));
    }

    [Fact]
    public void EachRowOfTheMainPageIsSixteenWide()
    {
        var rows = KeyboardLayout.KeysOf(KeyboardPage.Main).GroupBy(key => key.Y).ToList();

        Assert.Equal(6, rows.Count);
        Assert.All(rows, row => Assert.Equal(16, row.Sum(key => key.Width)));
    }

    [Fact]
    public void TheMainPageHasNoKeyTwiceAndEveryCharacterOfAUsKeyboardWithTheSignThatShiftMakes()
    {
        var keys = KeyboardLayout.KeysOf(KeyboardPage.Main);
        var usages = keys.SelectMany(key => key.Usages).ToList();
        Assert.Equal(usages.Count, usages.Distinct().Count());

        foreach (var character in "\t\n".Concat(Enumerable.Range(' ', '~' - ' ' + 1).Select(value => (char)value)))
        {
            Assert.True(UsKeyboard.TryFind(character, out var typed));
            var key = keys.Single(one => one.Usages[0] == typed.Usage);
            if (typed.Modifiers == KeyModifiers.Shift && !char.IsLetter(character))
            {
                Assert.Equal(character.ToString(), key.Above);
            }
            else if (!char.IsLetter(character) && !char.IsWhiteSpace(character))
            {
                Assert.Equal(character.ToString(), key.Word);
            }
        }
    }

    [Fact]
    public void TheSecondPageHasTheKeysAroundTheLettersTheCombinationsAndTheNumberPad()
    {
        var keys = KeyboardLayout.KeysOf(KeyboardPage.More);

        Assert.Equal(
            [
                "Alt+Enter", "Alt+Tab", "Alt+F4", "Ctrl+C", "Ctrl+V", "Ctrl+Z", "Ctrl+A", "Shift+Tab", "Win+D",
            ],
            keys.Where(key => key.IsCombination).Select(key => key.Word));
        Assert.All(keys.Where(key => key.IsCombination), key => Assert.InRange(key.Usages[0], 0xe0, 0xe7));
        var pad = keys.Where(key => key.X >= 10).ToList();
        Assert.Equal(
            ["Num", "/", "*", "-", "7", "8", "9", "+", "4", "5", "6", "1", "2", "3", "↵", "0", "."],
            pad.Select(key => key.Word));
        Assert.Equal(["Num Lock", "Number pad 7", "Number pad Enter"], [pad[0].Name, pad[4].Name, pad[14].Name]);
        Assert.Equal((2, 2, 3), (pad[7].Height, pad[14].Height, pad[15].Width));
        Assert.Equal(["↑", "←", "↓", "→"], keys.Where(key => key.X < 5 && key.Y >= 3 && key.Usages[0] is >= 0x4f and <= 0x52).Select(key => key.Word));
        Assert.Equal(
            ["↑", "←", "↓", "→"],
            KeyboardLayout.KeysOf(KeyboardPage.Main).Where(key => key.Usages[0] is >= 0x4f and <= 0x52).Select(key => key.Word));
        Assert.Equal(keys.Where(key => !key.IsCombination), KeyboardLayout.KeysToChoose(KeyboardPage.More));
    }

    [Fact]
    public void TheNamesSayWhatAWordDoesNotAndFollowTheLanguage()
    {
        BoardKey of(int usage) => KeyboardLayout.KeysOf(KeyboardPage.Main).Single(key => key.Usages[0] == usage);

        Assert.Equal(("Shift", "Left Shift", "Right Shift"), (of(0xe1).Word, of(0xe1).Name, of(0xe5).Name));
        Assert.Equal(("PgUp", "Page Up"), (of(0x4b).Word, of(0x4b).Name));
        Assert.True(of(0xe1).IsModifier);
        Assert.False(of(0x04).IsModifier);
        using (EnglishTexts.Chinese())
        {
            Assert.Equal(("空格", "左 Shift"), (of(0x2c).Word, of(0xe1).Name));
        }
    }

    [Theory]
    [InlineData(0.5, 0.5, "Esc")]
    [InlineData(-0.4, 0.5, "Esc")]
    [InlineData(16.3, 5.5, "→")]
    [InlineData(2.3, 4.9, "Z")]
    [InlineData(-0.6, 0.5, null)]
    [InlineData(3, 6.6, null)]
    public void AFingerPressesTheKeyUnderItOrTheNearestOne(double x, double y, string? word) =>
        Assert.Equal(word, KeyboardLayout.KeyAt(KeyboardLayout.KeysOf(KeyboardPage.Main), x, y)?.Word);
}

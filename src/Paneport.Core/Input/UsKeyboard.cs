// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// The keys that make the printable ASCII characters, Return and Tab on a US keyboard, which is the
/// layout that the fork's driver has (docs/design/input.md section 6).
/// </summary>
public static class UsKeyboard
{
    /// <summary>The usage of the left Shift key.</summary>
    public const int LeftShift = 0xe1;

    /// <summary>The Backspace key.</summary>
    public static readonly UsKey Backspace = new(0x2a, false);

    private const int FirstLetter = 0x04;
    private const int Return = 0x28;
    private const int Tab = 0x2b;
    private const int Space = 0x2c;

    // The keys whose usages follow one another, by the characters without and with Shift.
    private static readonly (int First, string Plain, string Shifted)[] s_rows =
    [
        (0x1e, "1234567890", "!@#$%^&*()"),
        (0x2d, @"-=[]\", "_+{}|"),
        (0x33, ";'`,./", ":\"~<>?"),
    ];

    /// <summary>Finds the key of a character.</summary>
    /// <param name="character">The character; a line feed or a carriage return is Return.</param>
    /// <param name="key">The key, when there is one.</param>
    /// <returns>Whether a US keyboard has the character on a key.</returns>
    public static bool TryFind(char character, out UsKey key)
    {
        switch (character)
        {
            case >= 'a' and <= 'z':
                key = new UsKey(FirstLetter + character - 'a', false);
                return true;
            case >= 'A' and <= 'Z':
                key = new UsKey(FirstLetter + character - 'A', true);
                return true;
            case ' ':
                key = new UsKey(Space, false);
                return true;
            case '\t':
                key = new UsKey(Tab, false);
                return true;
            case '\r' or '\n':
                key = new UsKey(Return, false);
                return true;
        }

        foreach (var (first, plain, shifted) in s_rows)
        {
            if (plain.IndexOf(character) is >= 0 and var at)
            {
                key = new UsKey(first + at, false);
                return true;
            }

            if (shifted.IndexOf(character) is >= 0 and var above)
            {
                key = new UsKey(first + above, true);
                return true;
            }
        }

        key = default;
        return false;
    }
}

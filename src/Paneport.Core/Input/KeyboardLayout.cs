// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Input;

/// <summary>
/// The keys of the app's own keyboard (docs/design/input.md section 7.1). All places count in units, in which a letter
/// key is one wide and one high.
/// </summary>
public static class KeyboardLayout
{
    /// <summary>How wide each page is.</summary>
    public const double Columns = 16;

    // How far from a key a finger may be and still press it.
    private const double Reach = 0.5;

    private static readonly Dictionary<(KeyboardPage, bool), (BoardKey[] All, BoardKey[] Single)> s_pages = [];

    /// <summary>Gets the keys of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The same list for the same language.</returns>
    public static IReadOnlyList<BoardKey> KeysOf(KeyboardPage page) => Of(page).All;

    /// <summary>Gets the keys of a page without the combinations, to choose what a control sends.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The same list for the same language.</returns>
    public static IReadOnlyList<BoardKey> KeysToChoose(KeyboardPage page) => Of(page).Single;

    /// <summary>Gives how many rows a page has.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The number.</returns>
    public static int RowsOf(KeyboardPage page) => page == KeyboardPage.Main ? 6 : 5;

    /// <summary>Finds the key at a place; in a gap it is the nearest one.</summary>
    /// <param name="keys">The keys.</param>
    /// <param name="x">The place from the left edge.</param>
    /// <param name="y">The place from the upper edge.</param>
    /// <returns>The key, or null where every key is more than half a unit away.</returns>
    public static BoardKey? KeyAt(IReadOnlyList<BoardKey> keys, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(keys);
        BoardKey? nearest = null;
        var least = Reach * Reach;
        foreach (var key in keys)
        {
            if (x >= key.X && x < key.X + key.Width && y >= key.Y && y < key.Y + key.Height)
            {
                return key;
            }

            var across = Math.Max(0, Math.Max(key.X - x, x - key.X - key.Width));
            var down = Math.Max(0, Math.Max(key.Y - y, y - key.Y - key.Height));
            var away = (across * across) + (down * down);
            if (away <= least)
            {
                (nearest, least) = (key, away);
            }
        }

        return nearest;
    }

    // Made once for each language, so that a view can tell by the list whether to draw anew.
    private static (BoardKey[] All, BoardKey[] Single) Of(KeyboardPage page)
    {
        lock (s_pages)
        {
            var asked = (page, UiLanguage.IsChinese);
            if (!s_pages.TryGetValue(asked, out var made))
            {
                BoardKey[] all = [.. page == KeyboardPage.Main ? Main() : More()];
                s_pages.Add(asked, made = (all, [.. all.Where(key => !key.IsCombination)]));
            }

            return made;
        }
    }

    private static IEnumerable<BoardKey> Main()
    {
        (int Usage, double Width)[][] rows =
        [
            [(0x29, 1), .. Run(0x3a, 12), (0x46, 1), (0x49, 1), (0x4c, 1)],
            [(0x35, 1), .. Run(0x1e, 10), (0x2d, 1), (0x2e, 1), (0x2a, 2), (0x4a, 1)],
            [(0x2b, 1.5), .. Letters("qwertyuiop"), (0x2f, 1), (0x30, 1), (0x31, 1.5), (0x4b, 1)],
            [(0x39, 1.75), .. Letters("asdfghjkl"), (0x33, 1), (0x34, 1), (0x28, 2.25), (0x4e, 1)],
            [
                (0xe1, 2.25), .. Letters("zxcvbnm"), (0x36, 1), (0x37, 1), (0x38, 1), (0xe5, 1.75), (0x52, 1),
                (0x4d, 1),
            ],
            [
                (0xe0, 1.25), (0xe3, 1.25), (0xe2, 1.25), (0x2c, 6.25), (0xe6, 1), (0x65, 1), (0xe4, 1), (0x50, 1),
                (0x51, 1), (0x4f, 1),
            ],
        ];
        for (var row = 0; row < rows.Length; row++)
        {
            var x = 0.0;
            foreach (var (usage, width) in rows[row])
            {
                yield return Key(usage, x, row, width, 1) with { Above = UsKeyboard.Above(usage) };
                x += width;
            }
        }
    }

    private static IEnumerable<BoardKey> More()
    {
        const double Wide = 1.5;

        // The keys around the letters, with a block of arrows below them.
        int[][] left =
            [[0x46, 0x47, 0x48], [0x49, 0x4a, 0x4b], [0x4c, 0x4d, 0x4e], [0x29, 0x52, 0x2b], [0x50, 0x51, 0x4f]];
        for (var row = 0; row < left.Length; row++)
        {
            for (var column = 0; column < left[row].Length; column++)
            {
                yield return Key(left[row][column], column * Wide, row, Wide, 1);
            }
        }

        (string Word, int First, int Second)[][] middle =
        [
            [("Alt+Enter", 0xe2, 0x28), ("Alt+Tab", 0xe2, 0x2b), ("Alt+F4", 0xe2, 0x3d)],
            [("Ctrl+C", 0xe0, 0x06), ("Ctrl+V", 0xe0, 0x19), ("Ctrl+Z", 0xe0, 0x1d)],
            [("Ctrl+A", 0xe0, 0x04), ("Shift+Tab", 0xe1, 0x2b), ("Win+D", 0xe3, 0x07)],
        ];
        for (var row = 0; row < middle.Length; row++)
        {
            for (var column = 0; column < middle[row].Length; column++)
            {
                var (word, first, second) = middle[row][column];
                yield return new BoardKey(word, 5 + (column * Wide), row, Wide, 1) { Usages = [first, second] };
            }
        }

        // The number pad.
        (int Usage, int Column, int Row, int Columns, int Rows)[] pad =
        [
            (0x53, 0, 0, 1, 1), (0x54, 1, 0, 1, 1), (0x55, 2, 0, 1, 1), (0x56, 3, 0, 1, 1),
            (0x5f, 0, 1, 1, 1), (0x60, 1, 1, 1, 1), (0x61, 2, 1, 1, 1), (0x57, 3, 1, 1, 2),
            (0x5c, 0, 2, 1, 1), (0x5d, 1, 2, 1, 1), (0x5e, 2, 2, 1, 1),
            (0x59, 0, 3, 1, 1), (0x5a, 1, 3, 1, 1), (0x5b, 2, 3, 1, 1), (0x58, 3, 3, 1, 2),
            (0x62, 0, 4, 2, 1), (0x63, 2, 4, 1, 1),
        ];
        foreach (var (usage, column, row, columns, rows) in pad)
        {
            yield return Key(usage, 10 + (column * Wide), row, columns * Wide, rows);
        }
    }

    private static IEnumerable<(int Usage, double Width)> Run(int first, int count) =>
        Enumerable.Range(first, count).Select(usage => (usage, 1.0));

    private static IEnumerable<(int Usage, double Width)> Letters(string letters) =>
        letters.Select(letter => (0x04 + letter - 'a', 1.0));

    private static BoardKey Key(int usage, double x, double y, double width, double height)
    {
        // On the number pad the sign alone says enough; its block says that it is the number pad.
        var word = ControlLook.WordOfKey(usage);
        if (usage is >= 0x54 and <= 0x63)
        {
            word = word["Num ".Length..];
        }

        return new BoardKey(word, x, y, width, height) { Name = KeyboardTexts.NameOfKey(usage, word), Usages = [usage] };
    }
}

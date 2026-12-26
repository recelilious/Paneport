// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The plain cover of a title without a picture: the first character of its name in a pale tone on a
/// dark one (<c>docs/design/native-pages.md</c> section 6).
/// </summary>
/// <param name="Background">The dark colour, as <c>0xRRGGBB</c>.</param>
/// <param name="Foreground">The pale colour of the character, as <c>0xRRGGBB</c>.</param>
public sealed record CoverColors(uint Background, uint Foreground)
{
    /// <summary>Gets the pairs that a cover takes its colours from.</summary>
    public static IReadOnlyList<CoverColors> All { get; } =
    [
        new(0x1E2A44, 0xDCE6FF), new(0x2B1E44, 0xE9DCFF), new(0x441E3A, 0xFFDCF0), new(0x441E1E, 0xFFDEDA),
        new(0x44301E, 0xFFE8D2), new(0x3A3618, 0xF6F0C4), new(0x1F3A1F, 0xD9F5D6), new(0x14382F, 0xCFF3E6),
        new(0x12363D, 0xCDEFF7), new(0x1B3149, 0xD3E9FF), new(0x2E2E34, 0xEDEDF2), new(0x3D2A33, 0xF7E1EA),
    ];

    /// <summary>Picks a title's pair, which is the same in every run.</summary>
    /// <param name="id">The title.</param>
    /// <returns>The pair.</returns>
    public static CoverColors For(TitleId id)
    {
        ArgumentNullException.ThrowIfNull(id);

        // FNV-1a: string.GetHashCode differs from one run to the next.
        var hash = 2166136261u;
        foreach (var character in id.ToString())
        {
            hash = unchecked((hash ^ character) * 16777619u);
        }

        return All[(int)(hash % (uint)All.Count)];
    }

    /// <summary>The character of a cover.</summary>
    /// <param name="name">The title's name.</param>
    /// <returns>
    /// The name's first letter or digit in upper case. A name without one gives its first symbol, such as
    /// an emoji, or else <c>#</c>.
    /// </returns>
    public static string InitialOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string? symbol = null;
        var elements = StringInfo.GetTextElementEnumerator(name);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            _ = Rune.TryGetRuneAt(element, 0, out var rune);
            if (Rune.IsLetterOrDigit(rune))
            {
                return element.ToUpperInvariant();
            }

            if (symbol is null && Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherSymbol)
            {
                symbol = element;
            }
        }

        return symbol ?? "#";
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;

namespace Paneport.Core.ViewModels.Shelf;

// What the player looks for. Names and words are compared by their letters and digits, without capitals and accents,
// so that "glass tides harbor" finds "GLASS TIDES™ Harbor", and "half light" and "half-light" find each other. Every
// word has to be in the name, in any order.
internal sealed class SearchWords
{
    private readonly string[] _words;

    // Whether a sign may stand where the name has a space.
    private readonly bool _hasSigns;

    public SearchWords(string text)
    {
        Text = text.Trim();
        _words = Fold(Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _hasSigns = Text.EnumerateRunes().Any(static rune => !Rune.IsLetterOrDigit(rune) && !Rune.IsWhiteSpace(rune));
    }

    public string Text { get; }

    // A text without a letter or a digit is looked for as it is, and an empty one is in every name.
    public bool AreIn(ShelfRowViewModel row) => _words.Length == 0
        ? row.Name.Contains(Text, StringComparison.OrdinalIgnoreCase)
        : AllIn(row.SearchName)
            || (_hasSigns && AllIn(row.SearchName.Replace(" ", string.Empty, StringComparison.Ordinal)));

    private bool AllIn(string name) =>
        Array.TrueForAll(_words, word => name.Contains(word, StringComparison.Ordinal));

    public static string Fold(string text)
    {
        // The trade mark sign would become the letters TM.
        var plain = text.Replace("™", string.Empty, StringComparison.Ordinal);
        try
        {
            plain = plain.Normalize(NormalizationForm.FormKD);
        }
        catch (ArgumentException)
        {
            // Half of a character, as an input method can leave it for a moment.
        }

        var folded = new StringBuilder(plain.Length);
        foreach (var rune in plain.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                folded.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else if (Rune.IsWhiteSpace(rune))
            {
                folded.Append(' ');
            }
        }

        return folded.ToString();
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// Steam's name for a language, by the locale tag of the app settings. An install remembers the
// name, so that an update does not change the language of the files.
internal static class SteamLanguages
{
    /// <summary>The name that Steam uses when no other fits.</summary>
    public const string Fallback = "english";

    /// <summary>Gets Steam's name for a locale tag.</summary>
    /// <param name="localeTag">A BCP 47 tag such as <c>zh-CN</c>; case does not matter.</param>
    /// <returns>The name, such as <c>schinese</c>; <c>english</c> for a tag that has none.</returns>
    public static string NameFor(string? localeTag)
    {
        if (string.IsNullOrWhiteSpace(localeTag))
        {
            return Fallback;
        }

        var tag = localeTag.Trim().Replace('_', '-');
        var parts = tag.Split('-');
        var language = parts[0].ToUpperInvariant();

        // The two Chinese scripts have a name of their own; the other languages follow the language
        // part alone, so that every Portuguese tag takes the only Portuguese name of the table.
        if (language == "ZH")
        {
            return IsTraditional(parts) ? "tchinese" : "schinese";
        }

        return language switch
        {
            "PT" => "brazilian",
            "FR" => "french",
            "DE" => "german",
            "IT" => "italian",
            "JA" => "japanese",
            "KO" => "koreana",
            "PL" => "polish",
            "RU" => "russian",
            "ES" => "spanish",
            _ => Fallback,
        };
    }

    // Traditional script by region (TW, HK, MO) or by the script part (Hant).
    private static bool IsTraditional(string[] parts)
    {
        for (var i = 1; i < parts.Length; i++)
        {
            if (parts[i].Equals("TW", StringComparison.OrdinalIgnoreCase)
                || parts[i].Equals("HK", StringComparison.OrdinalIgnoreCase)
                || parts[i].Equals("MO", StringComparison.OrdinalIgnoreCase)
                || parts[i].Equals("Hant", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

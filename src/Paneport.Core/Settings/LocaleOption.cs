// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Settings;

/// <summary>
/// A locale that the Settings page offers: a BCP 47 language tag and its display name.
/// </summary>
/// <remarks>
/// The names are written out in the table of texts instead of coming from <see cref="System.Globalization.CultureInfo"/>,
/// because the iOS build may run in globalization-invariant mode, where most cultures are missing.
/// </remarks>
public sealed record LocaleOption
{
    /// <summary>Creates a locale option.</summary>
    /// <param name="tag">The BCP 47 language tag, such as <c>en-US</c>.</param>
    /// <param name="displayName">The display name, such as <c>English (United States)</c>.</param>
    public LocaleOption(string tag, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        Tag = tag;
        DisplayName = displayName;
    }

    /// <summary>Gets the locales that the Settings page offers, sorted by their English display name.</summary>
    public static IReadOnlyList<LocaleOption> Supported =>
    [
        new("zh-CN", SettingsTexts.ChineseChina),
        new("zh-TW", SettingsTexts.ChineseTaiwan),
        new("en-GB", SettingsTexts.EnglishUnitedKingdom),
        new("en-US", SettingsTexts.EnglishUnitedStates),
        new("fr-FR", SettingsTexts.FrenchFrance),
        new("de-DE", SettingsTexts.GermanGermany),
        new("it-IT", SettingsTexts.ItalianItaly),
        new("ja-JP", SettingsTexts.JapaneseJapan),
        new("ko-KR", SettingsTexts.KoreanKorea),
        new("pl-PL", SettingsTexts.PolishPoland),
        new("pt-BR", SettingsTexts.PortugueseBrazil),
        new("ru-RU", SettingsTexts.RussianRussia),
        new("es-ES", SettingsTexts.SpanishSpain),
    ];

    /// <summary>Gets the BCP 47 language tag.</summary>
    public string Tag { get; }

    /// <summary>Gets the display name, in the language of the texts.</summary>
    public string DisplayName { get; }

    /// <summary>Finds a supported locale by its tag.</summary>
    /// <param name="tag">The BCP 47 language tag; case does not matter.</param>
    /// <returns>The supported locale with that tag, or null when there is none.</returns>
    public static LocaleOption? Find(string? tag) =>
        Supported.FirstOrDefault(option => string.Equals(option.Tag, tag, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Finds the supported locale that stands for a language tag of the phone, such as <c>zh-Hans-AU</c> or
    /// <c>es-419</c>.
    /// </summary>
    /// <param name="phoneTag">The tag as iOS writes it; case does not matter.</param>
    /// <returns>The supported locale, or null where the app offers none in that language.</returns>
    public static LocaleOption? ForPhone(string? phoneTag)
    {
        if (string.IsNullOrWhiteSpace(phoneTag))
        {
            return null;
        }

        var parts = phoneTag.Trim().Replace('_', '-').Split('-');
        var language = parts[0].ToUpperInvariant();
        bool has(string wanted) => parts.Skip(1).Contains(wanted, StringComparer.OrdinalIgnoreCase);

        // The script says which Chinese it is before the region does: an iPhone in Hong Kong can have
        // simplified Chinese. Cantonese is not in the list, but is written as Chinese is, and a zip archive's
        // names are read that way too.
        if (language is "ZH" or "YUE")
        {
            var traditional = has("Hant") || (!has("Hans") && (has("TW") || has("HK") || has("MO")));
            return Find(traditional ? "zh-TW" : "zh-CN");
        }

        // The month before the day is the habit of the United States. An English of another region, such as
        // en-AU or en-IN, is nearer to en-GB, which writes the day first. A region has two letters or three
        // digits.
        if (language == "EN")
        {
            var region = parts.Skip(1).FirstOrDefault(
                part => part.Length == 2 || (part.Length == 3 && part.All(char.IsAsciiDigit)));
            return Find(region is null || region.Equals("US", StringComparison.OrdinalIgnoreCase) ? "en-US" : "en-GB");
        }

        // Of every other language the list has one region at most, which stands for all of them.
        return Supported.FirstOrDefault(
            option => option.Tag.StartsWith(parts[0] + "-", StringComparison.OrdinalIgnoreCase));
    }
}

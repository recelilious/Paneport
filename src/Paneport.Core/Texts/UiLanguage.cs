// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>
/// The language of the texts that a player reads: Simplified Chinese when the user interface's
/// culture is a Chinese one, English otherwise (<c>docs/design/app-shell.md</c> section 5.1). Every
/// text is picked when it is read, so none is kept.
/// </summary>
public static class UiLanguage
{
    /// <summary>Gets a value indicating whether the texts are Chinese now.</summary>
    public static bool IsChinese => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";

    /// <summary>
    /// Makes a text in English whatever the language is, for a log line, a record or another file,
    /// which stay English.
    /// </summary>
    /// <param name="text">Makes the text. It runs on the calling thread and must not wait.</param>
    /// <returns>The text in English.</returns>
    public static string InEnglish(Func<string> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsChinese)
        {
            return text();
        }

        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            return text();
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    internal static string Pick(string english, string chinese) => IsChinese ? chinese : english;

    // Joins whole sentences, which Chinese writes without a space between them. Empty ones are left out.
    internal static string Sentences(params ReadOnlySpan<string> sentences)
    {
        var text = string.Empty;
        foreach (var sentence in sentences)
        {
            text = text.Length == 0 ? sentence
                : sentence.Length == 0 ? text
                : IsChinese ? text + sentence
                : text + " " + sentence;
        }

        return text;
    }
}

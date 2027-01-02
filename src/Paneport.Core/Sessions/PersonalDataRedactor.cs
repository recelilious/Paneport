// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.RegularExpressions;

namespace Paneport.Core.Sessions;

/// <summary>
/// Removes the personal data that C-0012 section 4 lists from a text before it leaves the device
/// (C-0004 section 4; docs/design/session-flow.md section 8). It errs toward removing too much.
/// </summary>
public sealed partial class PersonalDataRedactor
{
    // The names that name no one: those that iOS gives every device of a kind to an app without the
    // entitlement for the name that its user chose, and "localhost", which the host name of an
    // iPhone can be. Taking them out would cut the name in "Alex's iPhone" before the pattern for it
    // saw it, and the model identifier with it, and would cut the word from every text.
    private static readonly string[] s_genericDeviceNames = ["iPhone", "iPad", "iPod", "iPod touch", "localhost"];

    private readonly string[] _known;

    /// <summary>Creates the redactor.</summary>
    /// <param name="knownValues">
    /// Values that only the app can name, such as the device's name, the user's name and the
    /// re-signed bundle identifier. Values shorter than three characters are ignored, and so are
    /// the names that name no one, such as "iPhone", which iOS gives every device of a kind, and
    /// "localhost".
    /// </param>
    public PersonalDataRedactor(IEnumerable<string> knownValues)
    {
        ArgumentNullException.ThrowIfNull(knownValues);

        // The longest first, so that a value inside another does not leave the rest of that one.
        _known = [.. knownValues
            .Where(value => !string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 3)
            .Select(value => value.Trim())
            .Where(value => !s_genericDeviceNames.Contains(value, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(value => value.Length)];
    }

    /// <summary>Gives a redactor that takes out one more value.</summary>
    /// <param name="knownValue">The value, such as the name of the signed-in account.</param>
    /// <returns>The redactor.</returns>
    public PersonalDataRedactor With(string knownValue) => new([.. _known, knownValue]);

    /// <summary>Gives a text with its personal data replaced.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without the personal data.</returns>
    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Before the known values: a team prefix in front of a bundle identifier that is a known
        // value would otherwise stand in front of "<redacted>", which the rule does not take for
        // a bundle identifier, and the team identifier would stay.
        text = TeamPrefixed().Replace(text, "<team>.");

        // Before the rest as well: a line that the system's log writes holds the device's local time
        // with its zone, the process's name and its ids, and the rules below would cut parts of them.
        text = SystemLogPrefix().Replace(text, string.Empty);
        foreach (var value in _known)
        {
            text = text.Replace(value, "<redacted>", StringComparison.OrdinalIgnoreCase);
        }

        text = DeviceName().Replace(text, "<device>");
        text = Email().Replace(text, "<email>");
        text = Labeled().Replace(text, "${label}<redacted>");
        text = Jwt().Replace(text, "<token>");
        text = Uuid().Replace(text, "<uuid>");
        text = Udid().Replace(text, "<udid>");
        text = LongHex().Replace(text, "<hex>");
        text = SteamNumbers().Replace(text, "<steamid>");
        text = AccountNumber().Replace(text, "${label}<steamid>");
        text = LongNumber().Replace(text, "<number>");

        // The device's paths first: the profile rule would otherwise cut one at its user folder and
        // leave the rest.
        text = DevicePath().Replace(text, "<path>");
        text = WindowsProfile().Replace(text, "<profile>");
        text = IPv4().Replace(text, "<ip>");
        return IPv6().Replace(text, "<ip>");
    }

    /// <summary>
    /// Gives a report of the app's own lines, such as a gate's summary or a stored record, with
    /// its personal data replaced, line by line. A line that holds nothing but one of these facts
    /// of the app's own is kept as it is, because the rules would take it for personal data: the
    /// commit hash, which looks like a key, and whether Steam granted a depot key or a manifest
    /// request code, which stands after the label of one.
    /// </summary>
    /// <param name="report">The lines, separated by line feeds.</param>
    /// <returns>The lines without the personal data.</returns>
    public string RedactReport(string report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return string.Join('\n', report.Split('\n').Select(line => OwnFact().IsMatch(line) ? line : Redact(line)));
    }

    // The whole line, so that nothing can stand beside the fact.
    [GeneratedRegex(@"^(?:Commit: [0-9a-f]{40}|(?:Depot key|Manifest request code): (?:obtained|not granted))\z")]
    private static partial Regex OwnFact();

    // The prefix that NSLog and the system's log put before a line that reaches a process's
    // descriptor 2: the date, the time with its zone offset, the process's name and its ids, as in
    // "2026-12-18 17:45:12.345678+1100 Paneport[612:34567] ". The time and the zone tell where the
    // device is, and the process's name can be the re-signed app's. The whole prefix goes, and the
    // message stays. It takes the form of that prefix, so that the date and time of the export's
    // own header, which have no process after them, stay. NSLog writes the name and the bracket
    // without a space between them, and a process id has no leading zero, so a time in brackets
    // after a space, such as "[01:30]", is no prefix.
    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}(?:[.,]\d{1,9})?(?:[ ]?(?:Z|[+-]\d{2}:?\d{2}))?[ \t]+[^\[\]\r\n]{0,63}[^\[\]\s]\[[1-9]\d*:[0-9A-Fa-f]+\][ ]?")]
    private static partial Regex SystemLogPrefix();

    // "Alex's iPhone" and the like, as iOS names a device by default.
    [GeneratedRegex(@"[\p{L}\p{N}_.-]+(?:['’]s |的)(?:iPhone|iPad|iPod|Mac)[\p{L}\p{N}]*", RegexOptions.IgnoreCase)]
    private static partial Regex DeviceName();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    // A value that its label names: identifiers, account names, tokens and keys.
    [GeneratedRegex(
        @"(?<label>\b(?:udid|ecid|unique ?(?:device|chip) ?id|serial(?: ?number)?|team ?(?:identifier|id)|app ?id ?prefix|apple ?id|account ?name|user ?name|device ?name|steam ?id|(?:access|refresh)[ _-]?token|token|password|depot ?key|decryption ?key|manifest ?request ?code)\b[""']?\s*[:=]\s*[""']?)[^\s""',;}]+",
        RegexOptions.IgnoreCase)]
    private static partial Regex Labeled();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]{6,}\.[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)?|(?<=\bBearer )[A-Za-z0-9._~+/=-]{12,}")]
    private static partial Regex Jwt();

    // A team identifier in front of a bundle identifier.
    [GeneratedRegex(@"\b(?=[A-Z0-9]{10}\.[a-z])(?=[A-Z0-9]*[0-9])[A-Z0-9]{10}\.")]
    private static partial Regex TeamPrefixed();

    [GeneratedRegex(@"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b")]
    private static partial Regex Uuid();

    [GeneratedRegex(@"\b0000[0-9A-Fa-f]{4}-[0-9A-Fa-f]{16}\b")]
    private static partial Regex Udid();

    // Legacy UDIDs, depot keys and other long keys; a game's own hashes in the log go with them.
    [GeneratedRegex(@"\b[0-9A-Fa-f]{40,}\b")]
    private static partial Regex LongHex();

    // The start of a word, which may stand directly behind a written escape.
    private const string WordStart = @"(?:(?<=\\[nrt]|%[0-9A-Fa-f]{2})|(?<![A-Za-z0-9]))";

    // Only digits bound a number: an underscore is a word character, so \b would let one pass in a file
    // name such as "765..._full.png". The 64-bit ID in hexadecimal starts with 0110000, with or
    // without "0x" and the leading zero; inside a longer word or hash, those digits are no ID. The
    // letter or digits of an escape, such as \n or %5B, are no part of a word.
    [GeneratedRegex(
        @"(?:(?<=%[0-9A-Fa-f]{2})|(?<![0-9]))7656119[0-9]{10}(?![0-9])|\[U:1:[0-9]+(?::[0-9]+)?\]"
        + "|" + WordStart + @"(?:STEAM_[0-5]:[01]:[0-9]+"
        + @"|U(?::|%3[Aa])1(?::|%3[Aa])[0-9]+(?::[0-9]+)?(?![A-Za-z0-9])"
        + @"|(?:0[xX])?0?110000[0-9A-Fa-f]{9,}(?![A-Za-z0-9]))")]
    private static partial Regex SteamNumbers();

    // The short form of a Steam ID, which gives the ID by a fixed sum, where something names it: the
    // folder of an account in Steam's userdata, whose folders of apps below it stay, or a label. The
    // separators may be doubled, escaped or in percent form, as in a written-out string, and brackets
    // may stand between. The number may be hexadecimal or end as one of C does. One with dots, such as
    // a version or an address, is not one.
    [GeneratedRegex(
        "(?<label>(?:" + WordStart + @"userdata(?:[/\\]|%2F|%5C)+"
        + @"|(?:account|steam)[ _-]?id(?:32|3)?(?:[\s:=""'\\()\[\]<>#]|(?<=\\)[nrt]|%[0-9A-F]{2})+))"
        + @"(?:0x[0-9A-F]+|[0-9]+)u?l{0,2}(?![A-Za-z0-9]|\.[0-9])",
        RegexOptions.IgnoreCase)]
    private static partial Regex AccountNumber();

    // Manifest request codes and other long identifiers.
    // A full stop ends the number too, unless a digit follows it.
    [GeneratedRegex(@"(?<![\w.])[0-9]{15,20}(?!\w|\.[0-9])")]
    private static partial Regex LongNumber();

    // The user's folder of a Windows path, except the fixed one of the template prefix. A name may
    // hold spaces, so without a separator after it the rest of the line goes too.
    [GeneratedRegex(
        @"(?:[A-Za-z]:)?[\\/]+users[\\/]+(?!(?:paneport|public)(?:[\\/""'\s]|$))[^\\/""'<>|:*?\r\n]+",
        RegexOptions.IgnoreCase)]
    private static partial Regex WindowsProfile();

    // Absolute paths of the device or of a computer: with forward slashes, with backslashes, and in
    // Wine's \??\unix form. Container paths hold spaces, so a path runs to a double quote, a comma, a
    // semicolon or the end of its line.
    [GeneratedRegex(
        @"(?:(?:file://)?(?<![\w\\.])/+|\\{1,4}\?{1,2}\\{1,2}unix[\\/]+|[A-Za-z]:(?=\\+(?:private|var)\\)\\+|(?<![\w.:\\])\\+)"
        + @"(?:private|var|Users|home|Volumes|tmp|Applications|Library|System[\\/]+Volumes)(?=[\\/])[^"",;\r\n]*")]
    private static partial Regex DevicePath();

    // Dots and underscores may stand beside an address, as at the end of a sentence. A letter, a digit
    // or a dot with a digit beyond it may not: that is a version or a longer number. The letter or
    // digits of an escape, such as a line break written as \n or %3A, are no part of a word.
    [GeneratedRegex(@"(?:(?<=\\[nrt]|%[0-9A-Fa-f]{2})|(?<![A-Za-z0-9]|[0-9]\.))(?:(?:25[0-5]|2[0-4][0-9]|1?[0-9]?[0-9])\.){3}(?:25[0-5]|2[0-4][0-9]|1?[0-9]?[0-9])(?![A-Za-z0-9]|\.[0-9])")]
    private static partial Regex IPv4();

    // Four or more groups with single or double colons; a time of day has three.
    [GeneratedRegex(@"(?<![\w:])(?:[0-9A-Fa-f]{1,4}:){3,7}:?[0-9A-Fa-f]{1,4}(?![\w:])|(?<![\w:])(?:[0-9A-Fa-f]{1,4}:){1,6}:(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4}){0,5})?(?![\w:])")]
    private static partial Regex IPv6();
}

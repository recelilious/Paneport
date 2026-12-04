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
    private readonly string[] _known;

    /// <summary>Creates the redactor.</summary>
    /// <param name="knownValues">
    /// Values that only the app can name, such as the device's name, the user's name and the
    /// re-signed bundle identifier. Values shorter than three characters are ignored.
    /// </param>
    public PersonalDataRedactor(IEnumerable<string> knownValues)
    {
        ArgumentNullException.ThrowIfNull(knownValues);

        // The longest first, so that a value inside another does not leave the rest of that one.
        _known = [.. knownValues
            .Where(value => !string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 3)
            .Select(value => value.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(value => value.Length)];
    }

    /// <summary>Gives a text with its personal data replaced.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without the personal data.</returns>
    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var value in _known)
        {
            text = text.Replace(value, "<redacted>", StringComparison.OrdinalIgnoreCase);
        }

        text = DeviceName().Replace(text, "<device>");
        text = Email().Replace(text, "<email>");
        text = Labeled().Replace(text, "${label}<redacted>");
        text = Jwt().Replace(text, "<token>");
        text = TeamPrefixed().Replace(text, "<team>.");
        text = Uuid().Replace(text, "<uuid>");
        text = Udid().Replace(text, "<udid>");
        text = LongHex().Replace(text, "<hex>");
        text = SteamNumbers().Replace(text, "<steamid>");
        text = LongNumber().Replace(text, "<number>");

        // The device's paths first: the profile rule would otherwise cut one at its user folder and
        // leave the rest.
        text = DevicePath().Replace(text, "<path>");
        text = WindowsProfile().Replace(text, "<profile>");
        text = IPv4().Replace(text, "<ip>");
        return IPv6().Replace(text, "<ip>");
    }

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

    [GeneratedRegex(@"\b7656119[0-9]{10}\b|\bSTEAM_[0-5]:[01]:[0-9]+\b|\[U:1:[0-9]+\]")]
    private static partial Regex SteamNumbers();

    // Manifest request codes and other long identifiers.
    [GeneratedRegex(@"(?<![\w.])[0-9]{15,20}(?![\w.])")]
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

    [GeneratedRegex(@"(?<![\w.])(?:(?:25[0-5]|2[0-4][0-9]|1?[0-9]?[0-9])\.){3}(?:25[0-5]|2[0-4][0-9]|1?[0-9]?[0-9])(?![\w.])")]
    private static partial Regex IPv4();

    // Four or more groups with single or double colons; a time of day has three.
    [GeneratedRegex(@"(?<![\w:])(?:[0-9A-Fa-f]{1,4}:){3,7}:?[0-9A-Fa-f]{1,4}(?![\w:])|(?<![\w:])(?:[0-9A-Fa-f]{1,4}:){1,6}:(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4}){0,5})?(?![\w:])")]
    private static partial Regex IPv6();
}

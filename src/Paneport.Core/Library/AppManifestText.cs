// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Paneport.Core.Library;

// The writer and the reader of the app manifest, a text file in Valve's key-value format
// (docs/design/library-and-downloads.md section 14). The writer is the only place that knows the
// layout, so that a correction after the check with Valve's client (M8.2) stays small. The reader
// takes more than the writer gives and treats anything it cannot read as missing.
internal static class AppManifestText
{
    /// <summary>The most text that the reader looks at, in characters.</summary>
    public const int MaxLength = 4 * 1024 * 1024;

    /// <summary>The deepest nesting of sections that the reader accepts.</summary>
    public const int MaxDepth = 64;

    private const string Root = "AppState";
    private const uint FullyInstalled = 4;
    private const uint UpdateRequired = 2;
    private const string DefaultLanguage = "english";

    /// <summary>Writes the text of an app manifest.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The text, with tabs for indentation and LF line ends.</returns>
    public static string Write(AppManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var text = new StringBuilder();
        text.Append("\"AppState\"\n{\n");
        Pair(text, 1, "appid", Number(manifest.AppId));
        Pair(text, 1, "Universe", "1");
        Pair(text, 1, "name", manifest.Name);
        Pair(text, 1, "StateFlags", Number(manifest.UpdateNeeded ? FullyInstalled | UpdateRequired : FullyInstalled));
        Pair(text, 1, "installdir", manifest.InstallFolder);
        Pair(text, 1, "LastUpdated", Number(manifest.LastUpdated.ToUnixTimeSeconds()));
        Pair(text, 1, "SizeOnDisk", Number(manifest.SizeOnDisk));
        Pair(text, 1, "buildid", Number(manifest.BuildId));
        Open(text, 1, "InstalledDepots");
        foreach (var depot in manifest.Depots)
        {
            Open(text, 2, Number(depot.DepotId));
            Pair(text, 3, "manifest", Number(depot.ManifestId));
            Pair(text, 3, "size", Number(depot.Size));
            Close(text, 2);
        }

        Close(text, 1);
        Language(text, "UserConfig", manifest.Language);
        Language(text, "MountedConfig", manifest.Language);
        text.Append("}\n");
        return text.ToString();
    }

    /// <summary>Reads the text of an app manifest.</summary>
    /// <param name="text">The text.</param>
    /// <param name="manifest">The manifest, when the text could be read.</param>
    /// <returns>
    /// True when the text is well formed and has a valid app ID and an install folder. Never
    /// throws because of what the text holds.
    /// </returns>
    public static bool TryRead(string text, [NotNullWhen(true)] out AppManifest? manifest)
    {
        ArgumentNullException.ThrowIfNull(text);
        manifest = null;
        if (text.Length > MaxLength || !TryParse(text, out var root))
        {
            return false;
        }

        if (Section(root, Root) is not { } state
            || !TryNumber(Value(state, "appid"), out uint appId)
            || appId == 0
            || Value(state, "installdir") is not { Length: > 0 } folder)
        {
            return false;
        }

        _ = TryNumber(Value(state, "StateFlags"), out uint flags);
        _ = TryNumber(Value(state, "buildid"), out uint build);
        _ = TryNumber(Value(state, "SizeOnDisk"), out ulong size);
        _ = TryNumber(Value(state, "LastUpdated"), out long seconds);
        var language = Value(Section(state, "UserConfig"), "language")
            ?? Value(Section(state, "MountedConfig"), "language");

        manifest = new AppManifest(
            appId,
            Value(state, "name") ?? string.Empty,
            folder,
            build,
            string.IsNullOrWhiteSpace(language) ? DefaultLanguage : language,
            (flags & UpdateRequired) != 0,
            ToTime(seconds),
            size,
            ReadDepots(Section(state, "InstalledDepots")));
        return true;
    }

    private static List<AppManifestDepot> ReadDepots(Node? installed)
    {
        var depots = new List<AppManifestDepot>();
        if (installed?.Children is not { } children)
        {
            return depots;
        }

        foreach (var child in children)
        {
            if (child.Children is not null
                && TryNumber(child.Name, out uint depotId)
                && TryNumber(Value(child, "manifest"), out ulong manifestId))
            {
                _ = TryNumber(Value(child, "size"), out ulong depotSize);
                depots.Add(new AppManifestDepot(depotId, manifestId, depotSize));
            }
        }

        return depots;
    }

    // A time outside the range of DateTimeOffset reads as the start of 1970.
    private static DateTimeOffset ToTime(long seconds) =>
        seconds is >= -62_135_596_800 and <= 253_402_300_799
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : DateTimeOffset.UnixEpoch;

    private static bool TryNumber(string? value, out uint number) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private static bool TryNumber(string? value, out ulong number) =>
        ulong.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);

    private static bool TryNumber(string? value, out long number) =>
        long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);

    private static string Number(uint value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    // The first value of that name in a section, compared ignoring case.
    private static string? Value(Node? section, string name)
    {
        if (section?.Children is not { } children)
        {
            return null;
        }

        foreach (var child in children)
        {
            if (child.Value is not null && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return child.Value;
            }
        }

        return null;
    }

    private static Node? Section(Node? parent, string name)
    {
        if (parent?.Children is not { } children)
        {
            return null;
        }

        foreach (var child in children)
        {
            if (child.Children is not null && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }

        return null;
    }

    private static void Language(StringBuilder text, string name, string language)
    {
        Open(text, 1, name);
        Pair(text, 2, "language", language);
        Close(text, 1);
    }

    private static void Open(StringBuilder text, int depth, string name)
    {
        text.Append('\t', depth).Append('"').Append(Escape(name)).Append("\"\n");
        text.Append('\t', depth).Append("{\n");
    }

    private static void Close(StringBuilder text, int depth) => text.Append('\t', depth).Append("}\n");

    private static void Pair(StringBuilder text, int depth, string name, string value) =>
        text.Append('\t', depth)
            .Append('"').Append(Escape(name)).Append("\"\t\t\"").Append(Escape(value)).Append("\"\n");

    // Escapes the four characters of the format and drops the other control characters, which
    // the format has no way to write.
    private static string Escape(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\':
                    text.Append("\\\\");
                    break;
                case '"':
                    text.Append("\\\"");
                    break;
                case '\n':
                    text.Append("\\n");
                    break;
                case '\t':
                    text.Append("\\t");
                    break;
                default:
                    if (!char.IsControl(c))
                    {
                        text.Append(c);
                    }

                    break;
            }
        }

        return text.ToString();
    }

    // Reads the whole text into a tree. The sections are kept on a stack of their own, so that
    // the nesting of the text never reaches the call stack.
    private static bool TryParse(string text, [NotNullWhen(true)] out Node? root)
    {
        root = null;
        var top = new Node(string.Empty, null, []);
        var stack = new List<Node> { top };
        string? key = null;
        var position = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;

        while (true)
        {
            var kind = NextToken(text, ref position, out var token);
            switch (kind)
            {
                case Token.Error:
                    return false;
                case Token.Text:
                    if (key is null)
                    {
                        key = token;
                    }
                    else
                    {
                        stack[^1].Children!.Add(new Node(key, token, null));
                        key = null;
                    }

                    break;
                case Token.Open:
                    if (key is null || stack.Count > MaxDepth)
                    {
                        return false;
                    }

                    var section = new Node(key, null, []);
                    stack[^1].Children!.Add(section);
                    stack.Add(section);
                    key = null;
                    break;
                case Token.Close:
                    if (key is not null || stack.Count == 1)
                    {
                        return false;
                    }

                    stack.RemoveAt(stack.Count - 1);
                    break;
                default:
                    if (key is not null || stack.Count != 1)
                    {
                        return false;
                    }

                    root = top;
                    return true;
            }
        }
    }

    private static Token NextToken(string text, ref int position, out string token)
    {
        token = string.Empty;
        while (position < text.Length)
        {
            var c = text[position];
            if (c is ' ' or '\t' or '\r' or '\n')
            {
                position++;
            }
            else if (c == '/' && position + 1 < text.Length && text[position + 1] == '/')
            {
                while (position < text.Length && text[position] != '\n')
                {
                    position++;
                }
            }
            else
            {
                break;
            }
        }

        if (position >= text.Length)
        {
            return Token.End;
        }

        switch (text[position])
        {
            case '{':
                position++;
                return Token.Open;
            case '}':
                position++;
                return Token.Close;
            case '"':
                return QuotedToken(text, ref position, out token);
            default:
                var start = position;
                while (position < text.Length && text[position] is not (' ' or '\t' or '\r' or '\n' or '{' or '}' or '"'))
                {
                    position++;
                }

                token = text[start..position];
                return Token.Text;
        }
    }

    private static Token QuotedToken(string text, ref int position, out string token)
    {
        token = string.Empty;
        var value = new StringBuilder();
        position++;
        while (position < text.Length)
        {
            var c = text[position++];
            if (c == '"')
            {
                token = value.ToString();
                return Token.Text;
            }

            if (c != '\\')
            {
                value.Append(c);
                continue;
            }

            if (position >= text.Length)
            {
                return Token.Error;
            }

            var escaped = text[position++];
            switch (escaped)
            {
                case 'n':
                    value.Append('\n');
                    break;
                case 't':
                    value.Append('\t');
                    break;
                case '\\' or '"':
                    value.Append(escaped);
                    break;
                default:
                    // An escape that the format does not name stays as it is written.
                    value.Append('\\').Append(escaped);
                    break;
            }
        }

        return Token.Error;
    }

    private enum Token
    {
        Error,
        Text,
        Open,
        Close,
        End,
    }

    // A pair has a value; a section has children.
    private sealed record Node(string Name, string? Value, List<Node>? Children);
}

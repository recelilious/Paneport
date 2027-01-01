// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Paneport.Core.Prefixes;

namespace Paneport.Core.Saves;

// One of the two registry files of a prefix: the root that a .reg file names, what the prefix has, or
// null where that cannot be read or is not there, and what the template has, or null where the
// template's cannot be read.
internal sealed record RegistryPart(string Root, RegistryAdditions? Installed, RegistryAdditions? Template);

// Writes the entries of a prefix's registry that did not come with the prefix as a file that Windows can
// import, UTF-16LE with a byte order mark (docs/design/save-export.md section 9.6).
internal static class RegistryFile
{
    private const string Header = "Windows Registry Editor Version 5.00";

    // A .reg file ends its lines as Windows does, on every system.
    private const string NewLine = "\r\n";

    // The types that have a form of their own: REG_SZ, REG_BINARY and REG_DWORD.
    private const uint TextType = 1;
    private const uint BinaryType = 3;
    private const uint NumberType = 4;

    private const int BytesPerLine = 24;

    // The entries that did not come with the prefix, as the bytes of a .reg file, or null where there are
    // none. unread is how many keys and values could not be read or cannot be written; the others are in
    // the file.
    internal static byte[]? Write(IReadOnlyList<RegistryPart> parts, out int unread)
    {
        var windowsNames = PrefixSaveRules.WindowsNames(parts.Select(part => part.Template));
        var text = new StringBuilder(Header).Append(NewLine);
        var keys = 0;
        unread = 0;
        foreach (var (root, installed, template) in parts)
        {
            if (installed is null)
            {
                continue;
            }

            unread += installed.Unread;
            foreach (var section in installed.Sections)
            {
                // A link is something that Windows and Wine make, and a .reg file has no form for one.
                if (section.IsLink || !PrefixSaveRules.TakesKey(section.Key, windowsNames))
                {
                    continue;
                }

                var came = template?.Find(section.Key);
                var changed = section.Values
                    .Where(value => came is null
                        || !came.Values.TryGetValue(value.Key, out var old)
                        || !string.Equals(old, value.Value, StringComparison.Ordinal))
                    .ToList();

                // A key without a value counts only where the template has neither it nor a key below it.
                if (changed.Count == 0 && (section.Values.Count > 0 || template?.HasKey(section.Key) == true))
                {
                    continue;
                }

                if (HasControl(section.Key))
                {
                    unread++;
                    continue;
                }

                var lines = new List<string>();
                foreach (var (name, raw) in changed)
                {
                    if (!HasControl(name) && Line(name, raw) is { } line)
                    {
                        lines.Add(line);
                    }
                    else
                    {
                        unread++;
                    }
                }

                if (changed.Count > 0 && lines.Count == 0)
                {
                    continue;
                }

                text.Append(NewLine).Append('[').Append(root).Append('\\').Append(section.Key).Append(']').Append(NewLine);
                foreach (var line in lines)
                {
                    text.Append(line).Append(NewLine);
                }

                keys++;
            }
        }

        // The characters go out as they are: Encoding.Unicode would replace a lone surrogate.
        return keys == 0 ? null : [0xFF, 0xFE, .. MemoryMarshal.AsBytes(text.Append(NewLine).ToString().AsSpan())];
    }

    private static bool HasControl(string text) => text.Any(char.IsControl);

    // The line of a value in the new file, or null where its data cannot be read from Wine's line, which
    // is the name, the data and for long bytes the lines that go on.
    private static string? Line(string name, string raw)
    {
        var start = 1;
        if (raw[0] == '"')
        {
            if (RegistryAdditions.Unescaped(raw, '"', out var end) is null)
            {
                return null;
            }

            start = end + 1;
        }

        var rest = raw[start..].Trim();
        if (!rest.StartsWith('=') || Data(rest[1..].TrimStart()) is not (var type, var bytes))
        {
            return null;
        }

        var line = new StringBuilder(name.Length == 0 ? "@" : $"\"{Escaped(name)}\"").Append('=');
        if (type == TextType && AsText(bytes) is { } text)
        {
            return line.Append('"').Append(Escaped(text)).Append('"').ToString();
        }

        if (type == NumberType && bytes.Length == sizeof(uint))
        {
            var number = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            return line.Append("dword:").Append(number.ToString("x8", CultureInfo.InvariantCulture)).ToString();
        }

        line.Append(type == BinaryType ? "hex:" : string.Create(CultureInfo.InvariantCulture, $"hex({type:x}):"));
        for (var index = 0; index < bytes.Length; index++)
        {
            if (index > 0)
            {
                line.Append(index % BytesPerLine == 0 ? ",\\" + NewLine + "  " : ",");
            }

            line.Append(bytes[index].ToString("x2", CultureInfo.InvariantCulture));
        }

        return line.ToString();
    }

    private static string Escaped(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    // The string of a value that a .reg file can give as text: whole characters with one zero at the end,
    // and no control character before it. Anything else goes out as bytes, which loses nothing.
    private static string? AsText(byte[] bytes)
    {
        if (bytes.Length < 2 || bytes.Length % 2 != 0 || bytes[^2] != 0 || bytes[^1] != 0)
        {
            return null;
        }

        var text = new string(MemoryMarshal.Cast<byte, char>(bytes.AsSpan(0, bytes.Length - 2)));
        return HasControl(text) ? null : text;
    }

    // The type and the bytes of a value's data as Wine writes it, or null for anything else.
    private static (uint Type, byte[] Bytes)? Data(string data)
    {
        if (data.StartsWith('"'))
        {
            return Quoted(TextType, data);
        }

        if (data.StartsWith("str:\"", StringComparison.Ordinal))
        {
            return Quoted(TextType, data["str:".Length..]);
        }

        if (data.StartsWith("dword:", StringComparison.Ordinal))
        {
            if (Number(data["dword:".Length..]) is not { } number)
            {
                return null;
            }

            var four = new byte[sizeof(uint)];
            BinaryPrimitives.WriteUInt32LittleEndian(four, number);
            return (NumberType, four);
        }

        if (data.StartsWith("hex:", StringComparison.Ordinal))
        {
            return Bytes(BinaryType, data["hex:".Length..]);
        }

        // What is left names its type: str(<type>):"..." or hex(<type>):...
        var isText = data.StartsWith("str(", StringComparison.Ordinal);
        var close = data.IndexOf("):", StringComparison.Ordinal);
        if ((!isText && !data.StartsWith("hex(", StringComparison.Ordinal))
            || close < 0
            || Number(data["hex(".Length..close]) is not { } type)
        {
            return null;
        }

        var after = data[(close + "):".Length)..];
        if (!isText)
        {
            return Bytes(type, after);
        }

        return after.StartsWith('"') ? Quoted(type, after) : null;
    }

    private static uint? Number(string digits) =>
        uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number) ? number : null;

    // A string between quotes with nothing after them. Wine leaves out the zero at its end.
    private static (uint Type, byte[] Bytes)? Quoted(uint type, string data) =>
        RegistryAdditions.Unescaped(data, '"', out var end) is { } text && end == data.Length - 1
            ? (type, [.. MemoryMarshal.AsBytes(text.AsSpan()), 0, 0])
            : null;

    // Bytes of one or two digits with a comma between them. A comma at the end is what a file that was
    // cut off leaves.
    private static (uint Type, byte[] Bytes)? Bytes(uint type, string data)
    {
        var bytes = new List<byte>();
        var at = Skip(data, 0);
        while (at < data.Length)
        {
            var digits = at + 1 < data.Length && char.IsAsciiHexDigit(data[at + 1]) ? 2 : 1;
            if (!byte.TryParse(data.AsSpan(at, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            {
                return null;
            }

            bytes.Add(value);
            at = Skip(data, at + digits);
            if (at == data.Length)
            {
                break;
            }

            if (data[at] != ',')
            {
                return null;
            }

            at = Skip(data, at + 1);
            if (at == data.Length)
            {
                return null;
            }
        }

        return (type, [.. bytes]);
    }

    // Skips white space, and the backslash at the end of a line that goes on.
    private static int Skip(string data, int at)
    {
        while (at < data.Length
            && (char.IsWhiteSpace(data[at]) || (data[at] == '\\' && at + 1 < data.Length && data[at + 1] == '\n')))
        {
            at++;
        }

        return at;
    }
}

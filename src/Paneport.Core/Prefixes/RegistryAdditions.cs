// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;

namespace Paneport.Core.Prefixes;

/// <summary>
/// Works out what an installed prefix's registry file lacks of the template's, as text to append to
/// it (docs/design/runtime-ios.md section 7).
/// </summary>
/// <remarks>
/// Wine's server reads the file section by section: a section whose key exists opens that key again,
/// and a value that exists gets the new data. So nothing of the installed file is rewritten, and what
/// this class does not understand in it stays as it is. The server writes the file anew, with each
/// key once, at its next flush. The file is ASCII, with other characters escaped by the server, so
/// the names of keys and values are compared without their escapes, and in any letter case.
/// </remarks>
internal sealed class RegistryAdditions
{
    private const string Header = "WINE REGISTRY Version 2";

    private readonly Dictionary<string, Section> _sections = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Section> _order = [];

    private RegistryAdditions()
    {
    }

    /// <summary>Gets the number of keys that the last <see cref="For"/> found missing.</summary>
    public int AddedKeys { get; private set; }

    /// <summary>Gets the number of values that the last <see cref="For"/> found missing or different.</summary>
    public int AddedValues { get; private set; }

    // The keys, each once, in the order in which the file gives them first.
    internal IReadOnlyList<Section> Sections => _order;

    // How many keys and values TryRead could not read.
    internal int Unread { get; private set; }

    // The section of a key, in any case of its letters, or null.
    internal Section? Find(string key) => _sections.GetValueOrDefault(key);

    /// <summary>Reads a registry file.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <returns>The file's sections, or null when Wine would refuse the file.</returns>
    public static RegistryAdditions? TryRead(ReadOnlySpan<byte> file)
    {
        var lines = Encoding.Latin1.GetString(file).Split('\n');
        if (lines[0].TrimEnd('\r') != Header)
        {
            return null;
        }

        var registry = new RegistryAdditions();
        Section? section = null;

        // Whether the last key could not be read, whose values go with it and are not counted again.
        var isKeyLost = false;
        for (var index = 1; index < lines.Length; index++)
        {
            // The server skips white space at the start of a line.
            var line = lines[index].Trim('\r', ' ', '\t');
            if (line.StartsWith('['))
            {
                section = registry.Open(line);
                isKeyLost = section is null;
                registry.Unread += isKeyLost ? 1 : 0;
            }
            else if (line.StartsWith('#'))
            {
                section?.Options.Add(line);
            }
            else if (line.StartsWith('"') || line.StartsWith('@'))
            {
                // A long binary value goes on after a backslash at the end of the line.
                var text = new StringBuilder(line);
                while (line.EndsWith('\\') && index + 1 < lines.Length)
                {
                    line = lines[++index].TrimEnd('\r');
                    text.Append('\n').Append(line);
                }

                var value = text.ToString();
                if (NameOf(value) is not { } name)
                {
                    registry.Unread += isKeyLost ? 0 : 1;
                }
                else if (section is not null)
                {
                    section.Values[name] = value;
                }
            }
            else if (line.Length > 0 && !line.StartsWith(';'))
            {
                registry.Unread++;
            }
        }

        return registry;
    }

    /// <summary>Whether the file holds a key or anything below it.</summary>
    /// <param name="key">The key, with single backslashes.</param>
    /// <returns>True when a section lies at or under the key.</returns>
    public bool HasKey(string key) => _order.Exists(section => IsAtOrUnder(section.Key, key));

    /// <summary>Works out what the rules add to an installed file, which this instance holds.</summary>
    /// <param name="template">The template's file.</param>
    /// <param name="rules">The rules for this file.</param>
    /// <returns>The text to append, empty when the installed file lacks nothing.</returns>
    public string For(RegistryAdditions template, IEnumerable<RegistryRule> rules)
    {
        AddedKeys = 0;
        AddedValues = 0;
        var text = new StringBuilder();
        foreach (var rule in rules)
        {
            foreach (var section in template._order.Where(section => IsAtOrUnder(section.Key, rule.Key)))
            {
                Add(text, section, rule.ReplaceExisting);
            }
        }

        return text.ToString();
    }

    private void Add(StringBuilder text, Section wanted, bool replaceExisting)
    {
        // A link is a key with an option line and its target as a value. Where the prefix has the key,
        // or keys below it, it stays what it is there.
        if (wanted.IsLink && _order.Exists(section => IsAtOrUnder(section.Key, wanted.Key)))
        {
            return;
        }

        // The server follows a link of the prefix, so a value under one would reach the key that the
        // link names, which no rule covers.
        if (LeadsThroughLink(wanted.Key))
        {
            return;
        }

        _sections.TryGetValue(wanted.Key, out var present);

        var values = wanted.Values
            .Where(value => present is null
                || !present.Values.TryGetValue(value.Key, out var old)
                || (replaceExisting && !string.Equals(old, value.Value, StringComparison.Ordinal)))
            .Select(value => value.Value)
            .ToList();
        if (present is not null && values.Count == 0)
        {
            return;
        }

        text.Append('\n').Append(wanted.HeaderLine).Append('\n');
        if (present is null)
        {
            AddedKeys++;
            foreach (var option in wanted.Options)
            {
                text.Append(option).Append('\n');
            }
        }

        AddedValues += values.Count;
        foreach (var value in values)
        {
            text.Append(value).Append('\n');
        }
    }

    // Whether the key or one above it is a link in this file.
    private bool LeadsThroughLink(string key)
    {
        for (var end = key.Length; end > 0; end = key.LastIndexOf('\\', end - 1))
        {
            if (_sections.TryGetValue(key[..end], out var section) && section.IsLink)
            {
                return true;
            }
        }

        return false;
    }

    // A key's section may come twice, in a file that an update appended to: the later values count.
    private Section? Open(string line)
    {
        if (Unescaped(line, ']', out _) is not { } key)
        {
            return null;
        }

        if (!_sections.TryGetValue(key, out var section))
        {
            section = new Section(key, line);
            _sections.Add(key, section);
            _order.Add(section);
        }

        return section;
    }

    // The name of a value line, or null when the line holds none. The default value has an empty name.
    private static string? NameOf(string value) => value[0] == '@' ? string.Empty : Unescaped(value, '"', out _);

    // The text between a line's first character and the closing one, without its escapes: a letter
    // for a control character, up to three octal digits, x with up to four hexadecimal digits, or the
    // character itself. Null when the closing character is missing; else end is its index.
    internal static string? Unescaped(string line, char closing, out int end)
    {
        var text = new StringBuilder();
        var index = 1;
        end = -1;
        while (index < line.Length && line[index] != closing)
        {
            var character = line[index++];
            if (character != '\\')
            {
                text.Append(character);
                continue;
            }

            if (index == line.Length)
            {
                return null;
            }

            character = line[index++];
            if (character == 'x' && Digits(line, index, 4, 16) is var digits and > 0)
            {
                text.Append((char)Convert.ToInt32(line.Substring(index, digits), 16));
                index += digits;
            }
            else if (Digits(line, index - 1, 3, 8) is var octal and > 0)
            {
                text.Append((char)Convert.ToInt32(line.Substring(index - 1, octal), 8));
                index += octal - 1;
            }
            else
            {
                text.Append(character switch
                {
                    'a' => '\a',
                    'b' => '\b',
                    'e' => '\u001b',
                    'f' => '\f',
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    'v' => '\v',
                    _ => character,
                });
            }
        }

        if (index >= line.Length)
        {
            return null;
        }

        end = index;
        return text.ToString();
    }

    // How many digits of a base stand at a place, up to a number.
    private static int Digits(string line, int start, int most, int numberBase)
    {
        var count = 0;
        while (count < most && start + count < line.Length
            && (numberBase == 8 ? line[start + count] is >= '0' and <= '7' : char.IsAsciiHexDigit(line[start + count])))
        {
            count++;
        }

        return count;
    }

    private static bool IsAtOrUnder(string key, string parent) =>
        key.StartsWith(parent, StringComparison.OrdinalIgnoreCase)
        && (key.Length == parent.Length || key[parent.Length] == '\\');

    internal sealed class Section(string key, string headerLine)
    {
        public string Key { get; } = key;

        public string HeaderLine { get; } = headerLine;

        public List<string> Options { get; } = [];

        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool IsLink => Options.Contains("#link");
    }
}

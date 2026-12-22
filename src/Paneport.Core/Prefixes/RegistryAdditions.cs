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
/// key once, at its next flush. The file is ASCII, with other characters escaped by the server.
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
        for (var index = 1; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            if (line.StartsWith('['))
            {
                section = registry.Open(line);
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
                if (section is not null && EndOfName(value) is var end and > 0)
                {
                    section.Values[value[..end]] = value;
                }
            }
        }

        return registry;
    }

    /// <summary>Whether the file holds a key or anything below it.</summary>
    /// <param name="key">The key, with single backslashes.</param>
    /// <returns>True when a section lies at or under the key.</returns>
    public bool HasKey(string key)
    {
        var escaped = Escaped(key);
        return _order.Exists(section => IsAtOrUnder(section.Key, escaped));
    }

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
            var key = Escaped(rule.Key);
            foreach (var section in template._order.Where(section => IsAtOrUnder(section.Key, key)))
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

        _sections.TryGetValue(wanted.Key, out var present);
        if (present?.IsLink == true)
        {
            return;
        }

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

    // A key's section may come twice, in a file that an update appended to: the later values count.
    private Section? Open(string line)
    {
        var end = 1;
        while (end < line.Length && line[end] != ']')
        {
            end += line[end] == '\\' ? 2 : 1;
        }

        if (end >= line.Length)
        {
            return null;
        }

        var key = line[1..end];
        if (!_sections.TryGetValue(key, out var section))
        {
            section = new Section(key, line);
            _sections.Add(key, section);
            _order.Add(section);
        }

        return section;
    }

    // The length of a value line's name, with its quotes, or 0 when the line holds no name.
    private static int EndOfName(string value)
    {
        if (value[0] == '@')
        {
            return 1;
        }

        var end = 1;
        while (end < value.Length && value[end] != '"')
        {
            end += value[end] == '\\' ? 2 : 1;
        }

        return end < value.Length ? end + 1 : 0;
    }

    private static string Escaped(string key) => key.Replace("\\", "\\\\", StringComparison.Ordinal);

    private static bool IsAtOrUnder(string key, string parent) =>
        key.StartsWith(parent, StringComparison.OrdinalIgnoreCase)
        && (key.Length == parent.Length || key.AsSpan(parent.Length).StartsWith(@"\\", StringComparison.Ordinal));

    private sealed class Section(string key, string headerLine)
    {
        public string Key { get; } = key;

        public string HeaderLine { get; } = headerLine;

        public List<string> Options { get; } = [];

        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool IsLink => Options.Contains("#link");
    }
}

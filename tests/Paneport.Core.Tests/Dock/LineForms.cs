// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Tests.Dock;

// Lines that a simple regular expression takes: every alternative of each group, and for a character class
// with a count one line of the fewest characters for each of its characters and one of the most. An
// expression with anything else in it is refused, so that no part of a grammar is passed over unseen. Where
// the parts of one line would come together in too many ways, each of them comes once instead.
internal sealed class LineForms
{
    // What stands for no upper bound: the digits of the largest 64-bit number.
    private const int Unbounded = 20;

    // More ways than a part of a line has alone or with a few words. A fault's four fields would give tens of
    // thousands of lines, and a test makes hundreds of almost right lines out of each.
    private const int MostCombined = 500;

    private readonly string _pattern;
    private int _at;

    private LineForms(string pattern) => _pattern = pattern;

    public static IReadOnlyList<string> Of(string pattern)
    {
        var body = pattern;
        foreach (var start in new[] { "^", @"\A" })
        {
            body = body.StartsWith(start, StringComparison.Ordinal) ? body[start.Length..] : body;
        }

        foreach (var end in new[] { "$", @"\z" })
        {
            body = body.EndsWith(end, StringComparison.Ordinal) ? body[..^end.Length] : body;
        }

        var forms = new LineForms(body);
        var lines = forms.Alternatives();
        return forms._at == body.Length ? lines : throw forms.Unknown();
    }

    private List<string> Alternatives()
    {
        var all = Sequence();
        while (_at < _pattern.Length && _pattern[_at] == '|')
        {
            _at++;
            all.AddRange(Sequence());
        }

        return all;
    }

    private List<string> Sequence()
    {
        List<string> lines = [string.Empty];
        while (_at < _pattern.Length && _pattern[_at] is not ('|' or ')'))
        {
            var next = _pattern[_at] switch
            {
                '(' => Group(),
                '[' => Class(),
                '\\' when _at + 1 < _pattern.Length && _pattern[_at + 1] is '.' or '+' => Escaped(),
                '\\' or '.' or '*' or '+' or '?' or '{' or '}' or ']' or '^' or '$' => throw Unknown(),
                var literal => Literal(literal),
            };
            lines = lines.Count == 1 || next.Count == 1 || (long)lines.Count * next.Count <= MostCombined
                ? [.. lines.SelectMany(_ => next, (line, part) => line + part)]
                : [.. lines.Select(line => line + next[0]), .. next.Skip(1).Select(part => lines[0] + part)];
        }

        return lines;
    }

    private List<string> Literal(char literal)
    {
        _at++;
        return [literal.ToString()];
    }

    // A dot or a plus of a module's name.
    private List<string> Escaped()
    {
        _at++;
        return Literal(_pattern[_at]);
    }

    private List<string> Group()
    {
        _at++;
        if (_pattern[_at] == '?')
        {
            // A group without a number, or one with a name.
            _at = _pattern[_at + 1] switch
            {
                ':' => _at + 2,
                '<' when char.IsAsciiLetter(_pattern[_at + 2]) => _pattern.IndexOf('>', _at) + 1,
                _ => throw Unknown(),
            };
        }

        var lines = Alternatives();
        if (_at == _pattern.Length || _pattern[_at] != ')')
        {
            throw Unknown();
        }

        _at++;
        if (_at < _pattern.Length && _pattern[_at] == '?')
        {
            _at++;
            lines.Add(string.Empty);
        }

        return lines;
    }

    private List<string> Class()
    {
        var end = _pattern.IndexOf(']', _at);
        var inner = _pattern[(_at + 1)..end];
        if (inner.Length == 0 || inner[0] == '^' || inner.Contains('\\', StringComparison.Ordinal))
        {
            throw Unknown();
        }

        var characters = new List<char>();
        for (var i = 0; i < inner.Length; i++)
        {
            var isRange = i + 2 < inner.Length && inner[i + 1] == '-';
            for (var character = inner[i]; character <= inner[isRange ? i + 2 : i]; character++)
            {
                characters.Add(character);
            }

            i += isRange ? 2 : 0;
        }

        _at = end + 1;
        var (fewest, most) = Count();
        if (most == 1)
        {
            return [.. characters.Select(character => character.ToString())];
        }

        if (characters.All(char.IsAsciiDigit))
        {
            // Numbers as a program writes them, without a leading zero. The longest one is 1 and zeros, so
            // it is within every range of the grammar.
            return
            [
                .. characters.Where(digit => digit != '0' || fewest == 1).Select(digit => digit + new string('0', fewest - 1)),
                "1" + new string('0', most - 1),
            ];
        }

        return
        [
            .. characters.Select(character => new string(character, fewest)),
            string.Concat(Enumerable.Range(0, most).Select(i => characters[i % characters.Count])),
        ];
    }

    private (int Fewest, int Most) Count()
    {
        if (_at < _pattern.Length && _pattern[_at] == '+')
        {
            _at++;
            return (1, Unbounded);
        }

        if (_at == _pattern.Length || _pattern[_at] != '{')
        {
            return (1, 1);
        }

        var end = _pattern.IndexOf('}', _at);
        var bounds = _pattern[(_at + 1)..end].Split(',');
        _at = end + 1;
        var fewest = int.Parse(bounds[0], CultureInfo.InvariantCulture);
        return bounds switch
        {
            [_] => (fewest, fewest),
            [_, ""] => (fewest, Unbounded),
            [_, var most] => (fewest, int.Parse(most, CultureInfo.InvariantCulture)),
            _ => throw Unknown(),
        };
    }

    private FormatException Unknown() => new($"The expression has a part at {_at} that this test does not know: {_pattern}");
}

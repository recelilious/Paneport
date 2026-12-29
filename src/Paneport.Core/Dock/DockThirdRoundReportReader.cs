// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;

namespace Paneport.Core.Dock;

/// <summary>
/// Reads version 3 of the report, that of the third round (<c>docs/design/dock-host.md</c> section 7.7).
/// Another version is no report to it, and neither is one with a line that begins with the report's mark
/// and has none of its forms.
/// </summary>
internal sealed partial class DockThirdRoundReportReader : DockReportReader
{
    internal const int MaxLines = 320;

    internal const int MaxModules = 100;

    // The highest position of the user's table that the round uses, which its guard checks up to.
    private const int HighestEntry = 182;

    private readonly Dictionary<string, string> _facts = new(StringComparer.Ordinal);
    private readonly List<string> _steps = [];
    private readonly List<string> _calls = [];
    private readonly List<string> _modules = [];
    private string? _fault;
    private bool _hasVersion;
    private int? _exit;
    private int _lines;

    /// <inheritdoc />
    public override DockThirdRoundReport Read() => Finish(counts => new DockThirdRoundReport
    {
        State = _fault is not null ? DockTryReportState.NotValid : _lines == 0 ? DockTryReportState.None : DockTryReportState.Valid,
        Fault = _fault ?? string.Empty,
        Lines = _lines,
        Counts = counts,
        Facts = new Dictionary<string, string>(_facts, StringComparer.Ordinal),
        Steps = [.. _steps],
        Calls = [.. _calls],
        Modules = [.. _modules],
        ExitCode = _exit,
    });

    // The step that the program began last, for the page while the round runs. Unlike Read it leaves a line
    // that is still coming in pieces as it is.
    public string? StepNow() => Peek(() => _steps.Count == 0 ? null : _steps[^1]);

    protected override bool TakeLine(string line)
    {
        if (!line.StartsWith(Mark, StringComparison.Ordinal))
        {
            return false;
        }

        var match = Form().Match(line);
        var name = match.Groups["name"].Value;
        var value = match.Groups["value"].Value;
        if (!match.Success || !IsInRange(name, value))
        {
            Refuse("a line with the report's mark has none of its forms");
            return false;
        }

        _lines++;
        if (_fault is null && FaultOf(name, value) is { } fault)
        {
            Refuse(fault);
        }

        return true;
    }

    protected override void NoteTooLong(string beginning)
    {
        if (beginning.StartsWith(Mark, StringComparison.Ordinal))
        {
            Refuse("a line with the report's mark is too long");
        }
    }

    // Nothing of a report that breaks the rules is shown, so nothing of it is kept.
    private void Refuse(string fault)
    {
        _fault ??= fault;
        _facts.Clear();
        _steps.Clear();
        _calls.Clear();
        _modules.Clear();
        _exit = null;
    }

    // Takes a line of a known form, and says how the report breaks the rules with it, or null.
    private string? FaultOf(string name, string value)
    {
        if (name == "version")
        {
            var isFirst = !_hasVersion && _lines == 1;
            _hasVersion = true;
            return value != "3" ? "it is not version 3 of the report" : isFirst ? null : "its first line comes late or twice";
        }

        if (!_hasVersion)
        {
            return "it does not begin with its version";
        }

        if (_exit is not null)
        {
            return "a line follows its last one";
        }

        if (_lines > MaxLines)
        {
            return "it has too many lines";
        }

        switch (name)
        {
            case "step":
                // A step can be left out, but none comes back.
                var isLater = _steps.Count == 0 || PlaceOf(value) > PlaceOf(_steps[^1]);
                _steps.Add(value);
                return isLater ? null : "its steps are not in their order";
            case "call":
                _calls.Add(value);
                return null;
            case "module":
                _modules.Add(value);
                return _modules.Count <= MaxModules ? null : "it names too many modules";
            case "exit":
                _exit = int.Parse(value, CultureInfo.InvariantCulture);
                return null;
            default:
                return _facts.TryAdd(name, value) ? null : "it has a fact twice";
        }
    }

    private static int PlaceOf(string step) => DockThirdRoundReport.StepNames.Index().First(item => item.Item == step).Index;

    // What the design's tables say beside the regular expression: the size of a number, no leading zero, and
    // which verdicts an answer can have.
    private static bool IsInRange(string name, string value)
    {
        const string Entry = "entry-";
        if (name.StartsWith("answer-", StringComparison.Ordinal))
        {
            return DockThirdRoundReport.IsVerdictOf(name, value);
        }

        var isGuard = name.StartsWith("guard-", StringComparison.Ordinal);
        var number = isGuard && value.StartsWith(Entry, StringComparison.Ordinal) ? value[Entry.Length..] : value;
        if (name is "library-sha256" or "module" || !char.IsAsciiDigit(number[0]))
        {
            return true;
        }

        ulong highest = name switch
        {
            "exit" or "value-u4" or "value-u16" or "value-a2" or "value-u2" or "value-u4-in" or "value-u4-off"
                or "refusal-result" or "later-end" => byte.MaxValue,
            "failure-code" or "value-h5" => uint.MaxValue,
            _ when isGuard => HighestEntry,
            _ when name.StartsWith("events", StringComparison.Ordinal) => 5000,
            _ => ulong.MaxValue,
        };
        return IsNumber(number, highest);
    }

    // The grammar's regular expression in named parts; DockThirdRoundGrammarTests compares the two. It also
    // takes another version's first line, which says that nothing of the report can be read.
    [GeneratedRegex(
        @"\Adock-try: (?:(?<name>version) (?<value>[0-9]{1,20})"
        + @"|(?<name>step) (?<value>arguments|token|library|exports|object|session|interfaces|events|answers|sign-in|signed-in|licenses|sign-off|shutdown)"
        + @"|(?<name>call) (?<value>x[123]|c(?:[1-7]|9|1[0-3])|h[45]|u(?:[1-7]|1[01569]|2[0-2])|a(?:[123]|13)|i2)"
        + @"|(?<name>mode) (?<value>sign-in|licenses|unknown)"
        + @"|(?<name>token) (?<value>taken|none|failed|damaged|no-id|unknown)"
        + @"|(?<name>token-wiped) (?<value>before-u1|after-u1|after-answer|session-end|unknown)"
        + @"|(?<name>library-size|time-(?:token|library|exports|object|session|interfaces|events|answers|sign-in|signed-in|licenses|sign-off|shutdown)|threads-(?:before|after)|modules) (?<value>[0-9]{1,20}|unknown)"
        + @"|(?<name>library-sha256) (?<value>[0-9a-f]{64}|unknown)"
        + @"|(?<name>export-x[123]) (?<value>found|missing|unknown)"
        + @"|(?<name>object) (?<value>given|none|unknown)"
        + @"|(?<name>failure-code) (?<value>[0-9]{1,10}|unknown)"
        + @"|(?<name>guard-(?:x1|c[3-7])) (?<value>passed|object|table|entry-[0-9]{1,3}|unknown)"
        + @"|(?<name>answer-(?:c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed|(?:x2|b1|sizes)-in|u2|e5|u[34]-in|i2|u10-(?:known|other|list)|u11(?:-known)?|a1|u[34]-off)) (?<value>passed|refuted|expected|unexpected|open|unknown)"
        + @"|(?<name>value-h5) (?<value>[0-9]{1,10}|other-build|other|unknown)"
        + @"|(?<name>value-(?:u4|u16|a2|u2|u4-in|u4-off)) (?<value>[0-9]{1,3}|other|unknown)"
        + @"|(?<name>value-(?:u5|u5-in|u6|u7)) (?<value>yes|no|unknown)"
        + @"|(?<name>value-a13) (?<value>yes|no|not-asked|unknown)"
        + @"|(?<name>length-a3) (?<value>text|text-and-zero|other|unknown)"
        + @"|(?<name>events(?:|-known|-own-user|-e[123]|-dropped)) (?<value>[0-9]{1,4}|unknown)"
        + @"|(?<name>size-event(?:|-in)) (?<value>none|e(?:[1-9]|1[0-4])|unknown)"
        + @"|(?<name>refusal) (?<value>none|u2|e2|e3|unknown)"
        + @"|(?<name>refusal-result) (?<value>[0-9]{1,3}|other|none|unknown)"
        + @"|(?<name>refusal-retries) (?<value>yes|no|none|unknown)"
        + @"|(?<name>e5-seen) (?<value>none|other-user|part|servers|complete|unknown)"
        + @"|(?<name>later-end) (?<value>[0-9]{1,3}|other|none|unknown)"
        + @"|(?<name>licenses-rest) (?<value>yes|no|unknown)"
        + @"|(?<name>layout-a1) (?<value>place-12|place-16|both|neither|unknown)"
        + @"|(?<name>sign-off) (?<value>whole|part|left-out|unknown)"
        + @"|(?<name>ended-at) (?<value>none|session-end|guard-(?:x1|c[3-7])|c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed|(?:x2|b1|sizes)-in|u2|e5|e3|time|u[34]-in|u10-(?:other|list)|u11|u[34]-off|unknown)"
        + @"|(?<name>shutdown) (?<value>whole|part|left-out|unknown)"
        + @"|(?<name>module) (?<value>[A-Za-z0-9._+-]{1,64})"
        + @"|(?<name>exit) (?<value>[0-9]{1,3}))\z",
        RegexOptions.CultureInvariant)]
    internal static partial Regex Form();
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;

namespace Paneport.Core.Dock;

/// <summary>
/// Reads version 2 of the report, that of the second round (<c>docs/design/dock-host.md</c> section 7.6).
/// Another version is no report to it, and neither is one with a line that begins with the report's mark
/// and has none of its forms.
/// </summary>
internal sealed partial class DockSecondRoundReportReader : DockReportReader
{
    internal const int MaxLines = 240;

    internal const int MaxModules = 100;

    private readonly Dictionary<string, string> _facts = new(StringComparer.Ordinal);
    private readonly List<string> _steps = [];
    private readonly List<string> _calls = [];
    private readonly List<string> _modules = [];
    private readonly List<DockFault> _programFaults = [];
    private uint? _loaderError;
    private string? _fault;
    private bool _hasVersion;
    private int? _exit;
    private int _lines;

    /// <inheritdoc />
    public override DockSecondRoundReport Read() => Finish(counts => new DockSecondRoundReport
    {
        State = _fault is not null ? DockTryReportState.NotValid : _lines == 0 ? DockTryReportState.None : DockTryReportState.Valid,
        Fault = _fault ?? string.Empty,
        Lines = _lines,
        Counts = counts,
        Facts = new Dictionary<string, string>(_facts, StringComparer.Ordinal),
        Steps = [.. _steps],
        Calls = [.. _calls],
        Modules = [.. _modules],
        LoaderError = _loaderError,
        ProgramFaults = [.. _programFaults],
        ExitCode = _exit,
    });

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
        _programFaults.Clear();
        _loaderError = null;
        _exit = null;
    }

    // Takes a line of a known form, and says how the report breaks the rules with it, or null.
    private string? FaultOf(string name, string value)
    {
        if (name == "version")
        {
            var isFirst = !_hasVersion && _lines == 1;
            _hasVersion = true;
            return value != "2" ? "it is not version 2 of the report" : isFirst ? null : "its first line comes late or twice";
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
            case "loader-error":
                var isFirstError = _loaderError is null;
                _loaderError = uint.Parse(value, CultureInfo.InvariantCulture);
                return isFirstError ? null : "it names the error of Windows' loader twice";
            case "fault":
                _programFaults.Add(DockFault.Of(value));
                return _programFaults.Count <= DockFault.Most ? null : "it names too many faults";
            case "exit":
                _exit = int.Parse(value, CultureInfo.InvariantCulture);
                return null;
            default:
                return _facts.TryAdd(name, value) ? null : "it has a fact twice";
        }
    }

    private static int PlaceOf(string step) => DockSecondRoundReport.StepNames.Index().First(item => item.Item == step).Index;

    // What the design's table says beside the regular expression: the size of a number, no leading zero, and
    // which verdicts an answer can have.
    private static bool IsInRange(string name, string value)
    {
        const string Entry = "entry-";
        if (name == "fault")
        {
            return IsFaultInRange(value);
        }

        if (name.StartsWith("answer-", StringComparison.Ordinal))
        {
            return DockSecondRoundReport.IsVerdictOf(name, value);
        }

        var isGuard = name.StartsWith("guard-", StringComparison.Ordinal);
        var number = isGuard && value.StartsWith(Entry, StringComparison.Ordinal) ? value[Entry.Length..] : value;
        if (name is "library-sha256" or "module" || !char.IsAsciiDigit(number[0]))
        {
            return true;
        }

        ulong highest = name switch
        {
            "exit" or "value-u4" or "value-u16" or "value-a2" => byte.MaxValue,
            "failure-code" or "value-h5" or "loader-error" => uint.MaxValue,
            _ when isGuard => 173,
            _ when name.StartsWith("events", StringComparison.Ordinal) => 5000,
            _ => ulong.MaxValue,
        };
        return IsNumber(number, highest);
    }

    // The grammar's regular expression in named parts; DockSecondRoundGrammarTests compares the two. It also
    // takes another version's first line, which says that nothing of the report can be read.
    [GeneratedRegex(
        @"\Adock-try: (?:(?<name>version) (?<value>[0-9]{1,20})"
        + @"|(?<name>step) (?<value>arguments|library|exports|object|session|interfaces|events|answers|shutdown)"
        + @"|(?<name>call) (?<value>x[123]|c(?:[1-7]|9|1[0-3])|h[45]|u(?:[345]|15|16|2[0-2])|a[23])"
        + @"|(?<name>library-size|time-(?:library|exports|object|session|interfaces|events|answers|shutdown)|threads-(?:before|after)|modules) (?<value>[0-9]{1,20}|unknown)"
        + @"|(?<name>library-sha256) (?<value>[0-9a-f]{64}|unknown)"
        + @"|(?<name>export-x[123]) (?<value>found|missing|unknown)"
        + @"|(?<name>object) (?<value>given|none|unknown)"
        + @"|(?<name>failure-code) (?<value>[0-9]{1,10}|unknown)"
        + @"|(?<name>guard-(?:x1|c[3-7])) (?<value>passed|object|table|entry-[0-9]{1,3}|unknown)"
        + @"|(?<name>answer-(?:c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed)) (?<value>passed|refuted|expected|unexpected|open|unknown)"
        + @"|(?<name>value-h5) (?<value>[0-9]{1,10}|other-build|other|unknown)"
        + @"|(?<name>value-(?:u4|u16|a2)) (?<value>[0-9]{1,3}|other|unknown)"
        + @"|(?<name>value-u5) (?<value>yes|no|unknown)"
        + @"|(?<name>length-a3) (?<value>text|text-and-zero|other|unknown)"
        + @"|(?<name>events(?:|-known|-own-user|-e[123])) (?<value>[0-9]{1,4}|unknown)"
        + @"|(?<name>size-event) (?<value>none|e(?:[1-9]|1[0-4])|unknown)"
        + @"|(?<name>ended-at) (?<value>none|guard-(?:x1|c[3-7])|c2|c10|c11|c1-open|c[3-7]|x2|b1|sizes|h[45]|u3|u4|u15|u16|u20|u22|a[23]|c13|c1-closed|unknown)"
        + @"|(?<name>shutdown) (?<value>whole|part|left-out|unknown)"
        + @"|(?<name>module) (?<value>[A-Za-z0-9._+-]{1,64})"
        + @"|(?<name>loader-error) (?<value>[0-9]{1,10})"
        + @"|(?<name>fault) (?<value>[0-9]{1,10} (?:read|write|run|read-low|write-low|run-low|other) [A-Za-z0-9._+-]{1,64} [0-9]{1,10})"
        + @"|(?<name>exit) (?<value>[0-9]{1,3}))\z",
        RegexOptions.CultureInvariant)]
    internal static partial Regex Form();
}

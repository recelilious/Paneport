// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;

namespace Paneport.Core.Dock;

/// <summary>
/// Reads version 1 of the report, that of the first round (<c>docs/design/dock-host.md</c> section 7.5).
/// Another version is no report to it.
/// </summary>
internal sealed partial class DockTryReportReader : DockReportReader
{
    internal const int MaxLines = 160;

    internal const int MaxModules = 100;

    private const string Unknown = "unknown";

    private readonly Dictionary<string, string> _facts = new(StringComparer.Ordinal);
    private readonly List<string> _steps = [];
    private readonly List<string> _modules = [];
    private readonly List<DockFault> _programFaults = [];
    private uint? _loaderError;
    private bool _isBroken;
    private bool _hasVersion;
    private int? _exit;
    private int _lines;

    /// <inheritdoc />
    public override DockTryReport Read() => Finish(counts => new DockTryReport
    {
        State = _isBroken ? DockTryReportState.NotValid : _lines == 0 ? DockTryReportState.None : DockTryReportState.Valid,
        Lines = _lines,
        Counts = counts,
        Facts = new Dictionary<string, string>(_facts, StringComparer.Ordinal),
        Steps = [.. _steps],
        Modules = [.. _modules],
        LoaderError = _loaderError,
        ProgramFaults = [.. _programFaults],
        ExitCode = _exit,
    });

    protected override bool TakeLine(string line)
    {
        if (Form().Match(line) is not { Success: true } match)
        {
            return false;
        }

        var name = match.Groups["name"].Value;
        var value = match.Groups["value"].Value;
        if (!IsInRange(name, value))
        {
            return false;
        }

        _lines++;
        if (!_isBroken && !Take(name, value))
        {
            // Nothing of a report that breaks the rules is shown, so nothing of it is kept.
            _isBroken = true;
            _facts.Clear();
            _steps.Clear();
            _modules.Clear();
            _programFaults.Clear();
            _loaderError = null;
            _exit = null;
        }

        return true;
    }

    // Takes a line of a known form, and says whether the report still keeps the rules.
    private bool Take(string name, string value)
    {
        // The version comes first and once, and nothing comes after the exit code.
        if (_exit is not null || _lines > MaxLines || (name == "version") == _hasVersion)
        {
            return false;
        }

        switch (name)
        {
            case "version":
                _hasVersion = true;
                return value == "1";
            case "step":
                _steps.Add(value);
                return _steps.IndexOf(value) == _steps.Count - 1;
            case "module":
                _modules.Add(value);
                return _modules.Count <= MaxModules;
            case "loader-error":
                var isFirst = _loaderError is null;
                _loaderError = uint.Parse(value, CultureInfo.InvariantCulture);
                return isFirst;
            case "fault":
                _programFaults.Add(DockFault.Of(value));
                return _programFaults.Count <= DockFault.Most;
            case "exit":
                _exit = int.Parse(value, CultureInfo.InvariantCulture);
                return true;
            default:
                return _facts.TryAdd(name, value);
        }
    }

    // What the grammar says of numbers beside its regular expression: their size, and no leading zero.
    private static bool IsInRange(string name, string value)
    {
        if (name == "fault")
        {
            return IsFaultInRange(value);
        }

        const string Entry = "entry-";
        var number = name == "guard" && value.StartsWith(Entry, StringComparison.Ordinal) ? value[Entry.Length..] : value;
        if (name is "library-sha256" or "module" || !char.IsAsciiDigit(number[0]))
        {
            return true;
        }

        ulong highest = name switch
        {
            "close-byte" or "exit" => byte.MaxValue,
            "failure-code" or "loader-error" => uint.MaxValue,
            "guard" => 49,
            _ => ulong.MaxValue,
        };
        return IsNumber(number, highest);
    }

    // The grammar's regular expression in named parts; DockTryGrammarTests compares the two. It also takes
    // another version's first line, which says that nothing of the report can be read.
    [GeneratedRegex(
        @"\Adock-try: (?:(?<name>version) (?<value>[0-9]{1,20})"
        + @"|(?<name>step) (?<value>arguments|library|exports|object|close|wait)"
        + @"|(?<name>library-size|time-(?:library|exports|object|close|wait)|threads-(?:before|after)|modules) (?<value>[0-9]{1,20}|" + Unknown + ")"
        + @"|(?<name>library-sha256) (?<value>[0-9a-f]{64}|" + Unknown + ")"
        + @"|(?<name>export-x[123]) (?<value>found|missing|" + Unknown + ")"
        + @"|(?<name>object) (?<value>given|none|" + Unknown + ")"
        + @"|(?<name>failure-code) (?<value>[0-9]{1,10}|" + Unknown + ")"
        + @"|(?<name>guard) (?<value>passed|object|table|entry-[0-9]{1,2}|" + Unknown + ")"
        + @"|(?<name>close-byte) (?<value>[0-9]{1,3}|" + Unknown + ")"
        + @"|(?<name>module) (?<value>[A-Za-z0-9._+-]{1,64})"
        + @"|(?<name>loader-error) (?<value>[0-9]{1,10})"
        + @"|(?<name>fault) (?<value>[0-9]{1,10} (?:read|write|run|read-low|write-low|run-low|other) [A-Za-z0-9._+-]{1,64} [0-9]{1,10})"
        + @"|(?<name>exit) (?<value>[0-9]{1,3}))\z",
        RegexOptions.CultureInvariant)]
    internal static partial Regex Form();
}

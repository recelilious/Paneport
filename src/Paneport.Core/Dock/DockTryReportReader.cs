// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Hosting;

namespace Paneport.Core.Dock;

/// <summary>
/// Reads the report of the first try's program out of what the program wrote (<c>docs/design/dock-host.md</c>,
/// "The report"). Valve's library writes to the same output, and what it writes can hold anything, so only a
/// line that has a form of the report from its first character to its last is taken. Any other line is
/// counted, and nothing of it is kept.
/// </summary>
/// <remarks>
/// <para>
/// The host hands out lines without their line feed, and a long one in pieces. So a line is complete when the
/// next one begins or the report is read. The host also takes a carriage return right before the line feed
/// away, and hands out what stands before the end of the output as a line, so neither can be seen here.
/// </para>
/// <para>Any thread may add, and any thread may read.</para>
/// </remarks>
internal sealed partial class DockTryReportReader
{
    // Without the line feed; with it the grammar allows 128.
    internal const int MaxLineLength = 127;

    internal const int MaxLines = 160;

    internal const int MaxModules = 100;

    private const string Unknown = "unknown";

    private readonly Lock _lock = new();
    private readonly StringBuilder _line = new(MaxLineLength);
    private readonly Dictionary<string, string> _facts = new(StringComparer.Ordinal);
    private readonly List<string> _steps = [];
    private readonly List<string> _modules = [];
    private bool _isInLine;
    private bool _isForeign;
    private bool _isBroken;
    private bool _hasVersion;
    private int? _exit;
    private int _lines;
    private ulong _others;
    private ulong _lost;

    /// <summary>Adds what the host handed out. It keeps no reference to it.</summary>
    /// <param name="piece">A line, a piece of one, or a report that lines were dropped.</param>
    public void Add(HostLogEntry piece)
    {
        lock (_lock)
        {
            if (piece.DroppedLines > 0)
            {
                _lost += piece.DroppedLines;
                if (piece.Source == HostLineSource.GuestOutput)
                {
                    EndLine();
                }

                return;
            }

            if (piece.Source != HostLineSource.GuestOutput)
            {
                // The report goes to the standard output alone.
                _others += piece.IsContinuation ? 0UL : 1UL;
                return;
            }

            if (!piece.IsContinuation)
            {
                EndLine();
            }

            if (!_isInLine)
            {
                // What goes on from a line that was dropped has no beginning.
                _isInLine = true;
                _isForeign = piece.IsContinuation;
            }

            if (_isForeign || _line.Length + piece.Text.Length > MaxLineLength)
            {
                _isForeign = true;
                _line.Clear();
                return;
            }

            _line.Append(piece.Text);
        }
    }

    /// <summary>Gives what was reported so far. The line at the end counts as complete.</summary>
    /// <returns>The report.</returns>
    public DockTryReport Read()
    {
        lock (_lock)
        {
            EndLine();
            return new DockTryReport
            {
                State = _isBroken ? DockTryReportState.NotValid : _lines == 0 ? DockTryReportState.None : DockTryReportState.Valid,
                Lines = _lines,
                OtherLines = _others,
                LostLines = _lost,
                Facts = new Dictionary<string, string>(_facts, StringComparer.Ordinal),
                Steps = [.. _steps],
                Modules = [.. _modules],
                ExitCode = _exit,
            };
        }
    }

    private void EndLine()
    {
        if (!_isInLine)
        {
            return;
        }

        _isInLine = false;
        if (_isForeign)
        {
            _others++;
            return;
        }

        var line = _line.ToString();
        _line.Clear();
        if (Form().Match(line) is not { Success: true } match)
        {
            _others++;
            return;
        }

        var name = match.Groups["name"].Value;
        var value = match.Groups["value"].Value;
        if (!IsInRange(name, value))
        {
            _others++;
            return;
        }

        _lines++;
        if (!_isBroken && !Take(name, value))
        {
            // Nothing of a report that breaks the rules is shown, so nothing of it is kept.
            _isBroken = true;
            _facts.Clear();
            _steps.Clear();
            _modules.Clear();
            _exit = null;
        }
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
        const string Entry = "entry-";
        var number = name == "guard" && value.StartsWith(Entry, StringComparison.Ordinal) ? value[Entry.Length..] : value;
        if (name is "library-sha256" or "module" || !char.IsAsciiDigit(number[0]))
        {
            return true;
        }

        ulong highest = name switch
        {
            "close-byte" or "exit" => byte.MaxValue,
            "failure-code" => uint.MaxValue,
            "guard" => 49,
            _ => ulong.MaxValue,
        };
        return (number.Length == 1 || number[0] != '0')
            && ulong.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            && parsed <= highest;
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
        + @"|(?<name>exit) (?<value>[0-9]{1,3}))\z",
        RegexOptions.CultureInvariant)]
    internal static partial Regex Form();
}

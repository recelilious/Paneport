// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Hosting;

namespace Paneport.Core.Dock;

/// <summary>
/// Collects the lines of what the test build of the Dock host wrote and hands each whole one to the reader of
/// one version of its report (<c>docs/design/dock-host.md</c>, "The report"). Valve's library writes to the
/// same output, and what it writes can hold anything, so only a line that has a form of the report from its
/// first character to its last is taken. Any other line is counted, and nothing of it is kept.
/// </summary>
/// <remarks>
/// <para>
/// The host hands out lines without their line feed, and a long one in pieces. So a line is complete when the
/// next one begins or the report is read. The host also takes a carriage return right before the line feed
/// away, and hands out what stands before the end of the output as a line, so neither can be seen here.
/// </para>
/// <para>Any thread may add, and any thread may read.</para>
/// </remarks>
internal abstract class DockReportReader
{
    // How every line of a report begins.
    internal const string Mark = "dock-try: ";

    // Without the line feed; with it the grammar allows 128.
    internal const int MaxLineLength = 127;

    private readonly Lock _lock = new();
    private readonly StringBuilder _line = new(MaxLineLength);

    // The last characters of the line so far, one less than the mark has, to find a mark that two pieces share.
    private readonly char[] _tail = new char[Mark.Length - 1];
    private int _tailLength;
    private bool _hasMark;
    private bool _isInLine;
    private bool _isForeign;
    private ulong _others;
    private ulong _lost;
    private ulong _damaged;

    /// <summary>Adds what the host handed out. It keeps no reference to it.</summary>
    /// <param name="piece">A line, a piece of one, or a report that lines were dropped.</param>
    public void Add(HostLogEntry piece)
    {
        lock (_lock)
        {
            // The runtime's lines are handed over in the third round, so that they reach no log. Nothing of the
            // report is among them, and a report of dropped ones says nothing about it.
            if (piece.Source == HostLineSource.Runtime)
            {
                _others += piece.IsContinuation || piece.DroppedLines > 0 ? 0UL : 1UL;
                return;
            }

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

            LookForTheMark(piece.Text);
            if (_isForeign)
            {
                return;
            }

            if (_line.Length + piece.Text.Length > MaxLineLength)
            {
                NoteTooLong(string.Concat(_line.ToString(), piece.Text.AsSpan(0, Math.Min(piece.Text.Length, Mark.Length))));
                _isForeign = true;
                _line.Clear();
                return;
            }

            _line.Append(piece.Text);
        }
    }

    /// <summary>Gives what was reported so far. The line at the end counts as complete.</summary>
    /// <returns>The report.</returns>
    public abstract DockReport Read();

    // Reads something of what was taken so far, without ending a line that is still coming.
    protected T Peek<T>(Func<T> read)
    {
        lock (_lock)
        {
            return read();
        }
    }

    // Takes a whole line. False when it is none of the report's.
    protected abstract bool TakeLine(string line);

    // A line that is too long for the report began like this. It is counted as another line.
    protected virtual void NoteTooLong(string beginning)
    {
    }

    // Makes the report, out of the lines that TakeLine took and the numbers of the rest.
    protected T Finish<T>(Func<DockReportCounts, T> make)
    {
        lock (_lock)
        {
            EndLine();
            return make(new DockReportCounts(_others, _damaged, _lost));
        }
    }

    // Whether a number is written without a leading zero and is not above the highest.
    protected static bool IsNumber(string number, ulong highest) =>
        (number.Length == 1 || number[0] != '0')
        && ulong.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
        && parsed <= highest;

    // The words behind "fault ": its code first and its offset last, each a number of 32 bits.
    protected static bool IsFaultInRange(string words) =>
        words.Split(' ') is [var code, _, _, var offset] && IsNumber(code, uint.MaxValue) && IsNumber(offset, uint.MaxValue);

    // Valve's library can write without a line feed, and a line of the report then goes on behind its text. Such
    // a line is not taken, and all that is known of it is that something of the report may be lost there.
    private void LookForTheMark(string piece)
    {
        if (_hasMark)
        {
            return;
        }

        Span<char> border = stackalloc char[2 * (Mark.Length - 1)];
        _tail.AsSpan(0, _tailLength).CopyTo(border);
        var beginning = piece.AsSpan(0, Math.Min(piece.Length, Mark.Length - 1));
        beginning.CopyTo(border[_tailLength..]);
        var both = border[..(_tailLength + beginning.Length)];
        _hasMark = piece.Contains(Mark, StringComparison.Ordinal) || both.IndexOf(Mark, StringComparison.Ordinal) >= 0;

        var end = piece.Length >= _tail.Length ? piece.AsSpan(piece.Length - _tail.Length) : both[^Math.Min(both.Length, _tail.Length)..];
        end.CopyTo(_tail);
        _tailLength = end.Length;
    }

    private void CountOther()
    {
        _others++;
        _damaged += _hasMark ? 1UL : 0UL;
    }

    private void EndLine()
    {
        if (!_isInLine)
        {
            return;
        }

        _isInLine = false;
        Settle();
        _hasMark = false;
        _tailLength = 0;
        _tail.AsSpan().Clear();
    }

    private void Settle()
    {
        if (_isForeign)
        {
            CountOther();
            return;
        }

        var line = _line.ToString();
        _line.Clear();
        if (!TakeLine(line))
        {
            CountOther();
        }
    }
}

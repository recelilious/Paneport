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
    private bool _isInLine;
    private bool _isForeign;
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

    // Takes a whole line. False when it is none of the report's.
    protected abstract bool TakeLine(string line);

    // A line that is too long for the report began like this. It is counted as another line.
    protected virtual void NoteTooLong(string beginning)
    {
    }

    // Makes the report, out of the lines that TakeLine took and the numbers of other and of lost lines.
    protected T Finish<T>(Func<ulong, ulong, T> make)
    {
        lock (_lock)
        {
            EndLine();
            return make(_others, _lost);
        }
    }

    // Whether a number is written without a leading zero and is not above the highest.
    protected static bool IsNumber(string number, ulong highest) =>
        (number.Length == 1 || number[0] != '0')
        && ulong.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
        && parsed <= highest;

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
        if (!TakeLine(line))
        {
            _others++;
        }
    }
}

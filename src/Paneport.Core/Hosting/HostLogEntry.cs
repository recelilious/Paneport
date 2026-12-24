// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.Hosting;

/// <summary>A log line of the native host (<c>pp_log_line_t</c>, C-0005 section 2).</summary>
/// <param name="Level">How important the line is.</param>
/// <param name="ThreadId">The system's identifier of the thread that logged it.</param>
/// <param name="Text">The text, which never holds a password, token or other secret (C-0010 section 2).</param>
/// <param name="Source">Where the line came from.</param>
/// <param name="Process">The process that a program's line belongs to, or 0.</param>
/// <param name="IsContinuation">Whether the line goes on from the one before it of the same source and process, because that one was cut.</param>
/// <param name="DroppedLines">For a report that lines were dropped, how many; otherwise 0.</param>
public readonly record struct HostLogEntry(
    LogLevel Level,
    ulong ThreadId,
    string Text,
    HostLineSource Source = HostLineSource.Host,
    ulong Process = 0,
    bool IsContinuation = false,
    ulong DroppedLines = 0)
{
    /// <summary>What the host puts before a line that it took from the app's descriptor 2 during a session.</summary>
    public const string CapturedPrefix = "stderr: ";

    /// <summary>
    /// Gets whether the host took the line from the app's descriptor 2 (docs/design/native-host.md
    /// section 6): what Wine, DXMT and the system printed there, which can hold paths and names.
    /// </summary>
    public bool IsCaptured =>
        Source == HostLineSource.Runtime && Text.StartsWith(CapturedPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Gets whether a program can have made the line: what a Windows program printed, and every captured
    /// line. Such a line can hold anything, a game's name included.
    /// </summary>
    public bool IsFromProgram =>
        Source is HostLineSource.GuestOutput or HostLineSource.GuestErrors || IsCaptured;
}

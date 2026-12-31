// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Hosting;

namespace Paneport.Core.Sessions;

/// <summary>
/// Reads the lines that the host captured, and those of the runtime itself, while a session runs, for what
/// can say why the game ended (docs/design/session-flow.md section 3). It keeps one match of each kind and
/// no line. A line alone names no cause: the exit code must fit it too.
/// </summary>
public sealed class EndReasonCollector
{
    /// <summary>The most characters of a library's or a function's name that are kept.</summary>
    public const int MaxNameLength = 80;

    // The Wine fork hands this line to the host itself, so it has no prefix.
    private const string TakenBaseLine = "main image: the program has no relocations, and its base 0x";

    private const uint DllNotFound = 0xC0000135;
    private const uint ConflictingAddresses = 0xC0000018;
    private const uint UnimplementedFunction = 0x80000100;
    private const uint FirstExceptionCode = 0xC0000000;

    private string? _library;
    private string? _function;
    private string? _calledFunction;
    private bool _takenBase;
    private bool _dotNet;
    private bool _unhandled;

    // The library that a line said was not found, whether or not the exit code fits it.
    internal string? Library => _library;

    /// <summary>Takes lines of the host; only the captured ones and the runtime's own count.</summary>
    /// <param name="entries">The lines, in their order.</param>
    public void Add(IReadOnlyList<HostLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        foreach (var entry in entries)
        {
            if (!entry.IsCaptured)
            {
                _takenBase |= entry.Source == HostLineSource.Runtime
                    && entry.Text.StartsWith(TakenBaseLine, StringComparison.Ordinal);
                continue;
            }

            var line = entry.Text.AsSpan(HostLogEntry.CapturedPrefix.Length);
            _library ??= NameBetween(line, "Library ", " (which is needed by ", ") not found");

            // Wine writes the first line only when nothing handled the call, and the second at every such
            // call, also in a game with a handler of its own. The last call is the one that ended it.
            _function ??= NameBetween(line, "Unimplemented function ", " called", string.Empty);
            _calledFunction = NameBetween(line, " to unimplemented function ", ", aborting", string.Empty) ?? _calledFunction;
            _dotNet |= line.Contains("Wine Mono is not installed", StringComparison.Ordinal);
            _unhandled |= line.Contains("wine: Unhandled ", StringComparison.Ordinal);
        }
    }

    /// <summary>Names the cause that the lines and the exit code agree on.</summary>
    /// <param name="exitCode">The exit code that says how the game ended, or null when it is unknown.</param>
    /// <param name="startFailed">Whether the game's program failed to start.</param>
    /// <returns>The cause, or null when none is known.</returns>
    public EndReason? Find(long? exitCode, bool startFailed)
    {
        uint? code = exitCode is { } known ? unchecked((uint)known) : null;

        // The causes whose code is exact come first, so that they win over the wider ones.
        if (code == DllNotFound && _library is not null)
        {
            return new EndReason(EndCause.MissingLibrary, _library, exitCode);
        }

        if (code == ConflictingAddresses && _takenBase)
        {
            return new EndReason(EndCause.TakenBase, null, exitCode);
        }

        if (code == UnimplementedFunction && (_function ?? _calledFunction) is { } function)
        {
            return new EndReason(EndCause.MissingFunction, function, exitCode);
        }

        if (_dotNet && (startFailed || code is not (null or 0)))
        {
            return new EndReason(EndCause.DotNet, null, exitCode);
        }

        return _unhandled && code >= FirstExceptionCode ? new EndReason(EndCause.Crash, null, exitCode) : null;
    }

    /// <summary>
    /// Reads the exit code from the host's message for a program that ended before it finished its
    /// start, which holds "exit code 0x" and hexadecimal digits.
    /// </summary>
    /// <param name="message">The host's message.</param>
    /// <returns>The code, or null when the message holds none.</returns>
    public static long? ExitCodeIn(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        const string Marker = "exit code 0x";
        var at = message.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var rest = message.AsSpan(at + Marker.Length);
        var length = 0;
        while (length < rest.Length && char.IsAsciiHexDigit(rest[length]))
        {
            length++;
        }

        if (length is 0 or > 8 || (length < rest.Length && char.IsLetterOrDigit(rest[length])))
        {
            return null;
        }

        return uint.Parse(rest[..length], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
    }

    // The name between two fragments of a line, when the line goes on as the third one says. It comes
    // from the game's files, so only a file name is kept, without control characters and not too long.
    private static string? NameBetween(ReadOnlySpan<char> line, string before, string after, string later)
    {
        var start = line.IndexOf(before, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        var rest = line[(start + before.Length)..];
        var end = rest.IndexOf(after, StringComparison.Ordinal);
        if (end < 0 || !rest[(end + after.Length)..].Contains(later, StringComparison.Ordinal))
        {
            return null;
        }

        var name = rest[..end];
        name = name[(name.LastIndexOfAny('\\', '/') + 1)..];
        var kept = new char[Math.Min(name.Length, MaxNameLength)];
        var count = 0;
        foreach (var character in name)
        {
            if (count < kept.Length && !char.IsSurrogate(character) && char.GetUnicodeCategory(character)
                is not (UnicodeCategory.Control or UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            {
                kept[count++] = character;
            }
        }

        var cleaned = new string(kept, 0, count).Trim();
        return cleaned.Length > 0 ? cleaned : null;
    }
}

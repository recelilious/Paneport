// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Sessions;

namespace Paneport.Core.Gates;

/// <summary>
/// What an earlier launch's signal gate record says, as the page shows it. The text is for copying
/// into the evidence: the page never computes a verdict from it.
/// </summary>
/// <param name="Message">The sentence over the text; empty when there is no record.</param>
/// <param name="Text">The record's text as it was written, without any personal data; empty when there is none or it is damaged.</param>
public sealed record SignalGateRecordReading(string Message, string Text)
{
    /// <summary>The reading when no file exists.</summary>
    public static readonly SignalGateRecordReading None = new(string.Empty, string.Empty);

    /// <summary>The reading of a file that is not a whole record, or that could not be read.</summary>
    public static readonly SignalGateRecordReading Damaged = new(
        "The signal gate record of an earlier launch is damaged or cannot be read, so it is not shown. A new run replaces it.",
        string.Empty);

    // Strict, so that bytes that are no text make the record a damaged one.
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads a record's file. It checks that the record is whole, not what its run counted.</summary>
    /// <param name="bytes">The file's content.</param>
    /// <param name="redactor">Removes the personal data of the text that is shown.</param>
    /// <returns>The reading, or <see cref="Damaged"/>.</returns>
    public static SignalGateRecordReading Parse(ReadOnlySpan<byte> bytes, PersonalDataRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        string text;
        try
        {
            text = s_utf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Damaged;
        }

        var lines = text.Split('\n');
        if (lines is not [SignalGateRecord.FirstLine, var statusLine, .., SignalGateRecord.LastLine, ""]
            || StatusOf(statusLine) is not { } status
            || WrittenIn(lines) is not { } written)
        {
            return Damaged;
        }

        var message = status switch
        {
            SignalGateRunStatus.Ended => "This record comes from an earlier launch of the app. Its run ended at its target.",
            SignalGateRunStatus.Stopped => "This record comes from an earlier launch of the app. Its run was stopped before its target.",
            _ => "This record comes from an earlier launch of the app. "
                + $"The last write was at {written} UTC, with the counters below. No end was recorded, so there is no verdict: "
                + "either the app ended during the run, or the write at the end did not complete. "
                + "See the Crash record section of Diagnostics and the log.",
        };
        // The structure is checked on the file's own text; only what is shown is redacted.
        return new SignalGateRecordReading($"{message} A new run replaces it.", redactor.RedactReport(text.TrimEnd('\n')));
    }

    private static SignalGateRunStatus? StatusOf(string line) => line switch
    {
        SignalGateRecord.StatusName + nameof(SignalGateRunStatus.Running) => SignalGateRunStatus.Running,
        SignalGateRecord.StatusName + nameof(SignalGateRunStatus.Ended) => SignalGateRunStatus.Ended,
        SignalGateRecord.StatusName + nameof(SignalGateRunStatus.Stopped) => SignalGateRunStatus.Stopped,
        _ => null,
    };

    private static string? WrittenIn(string[] lines)
    {
        var line = Array.Find(lines, line => line.StartsWith(SignalGateRecord.WrittenName, StringComparison.Ordinal));
        return DateTime.TryParseExact(
            line?[SignalGateRecord.WrittenName.Length..],
            SignalGateRecord.TimeFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var time)
            ? time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : null;
    }
}

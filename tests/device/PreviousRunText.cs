// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.DeviceTest;

// What the Previous run page shows (L4): the message of the previous run's crash record and the last lines
// of the previous run's managed log. Pure, which Paneport.Core.Tests compiles too. The whole text goes
// through the redactor, as the gate pages' text does.
internal static class PreviousRunText
{
    public const int LogLines = 40;

    public static string Build(string cachesFolder, string logsFolder, PersonalDataRedactor redactor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cachesFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(logsFolder);
        ArgumentNullException.ThrowIfNull(redactor);

        var text = new StringBuilder();
        text.AppendLine(DescribeCrashRecord(Path.Combine(cachesFolder, CrashRecordStore.FileName)));
        text.AppendLine();
        text.Append(DescribeLog(Path.Combine(logsFolder, FileLog.PreviousFileName)));
        return redactor.Redact(text.ToString());
    }

    private static string DescribeLog(string path)
    {
        string[] lines;
        try
        {
            if (!File.Exists(path))
            {
                return "No log of the previous run.";
            }

            lines = File.ReadAllLines(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "The log of the previous run could not be read.";
        }

        var last = lines.Length > LogLines ? lines[^LogLines..] : lines;
        return string.Create(CultureInfo.InvariantCulture, $"The last {LogLines} lines of the previous run's log:") + "\n" + string.Join('\n', last);
    }

    private static string DescribeCrashRecord(string path)
    {
        byte[] bytes;
        try
        {
            if (!File.Exists(path))
            {
                return "No crash record.";
            }

            bytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "The crash record file could not be read.";
        }

        var reading = CrashRecordReader.Parse(bytes);
        return reading.Record is { } record
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Crash record of the previous run: {record.SignalName} on the {record.ThreadRoleName}{(record.IsTest ? " (a test record)" : string.Empty)} at {record.Time.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC.\nMessage: {record.Message}")
            : $"The crash record is malformed: {reading.Problem}";
    }
}

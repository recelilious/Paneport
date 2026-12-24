#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Prints what an evidence record and a test report take from a session export
// (docs/design/session-flow.md section 9): the metrics table of the record, where the long frames
// were, what took the processor's time, what the runtime printed to descriptor 2, a `reports` entry
// for the title file (C-0008 section 4), a summary of the session's log and what the export holds
// besides the session. An export without a session prints the last part only.
//
//   dotnet run tools/SessionMetrics.cs -- <export.jsonl> [--rating <rating>] [--evidence <path>]
//
// Read what it prints before you copy it into the repository: the export is redacted on the device,
// but no redaction is certain. Exit codes: 0 printed, 1 the file could not be read, 2 usage.

#:include Shared/SessionReport.cs
#:include Shared/SessionTimeline.cs
#:property PublishAot=false

string? path = null;
string? rating = null;
string? evidence = null;
for (var index = 0; index < args.Length; index++)
{
    if (args[index] is "--rating" && index + 1 < args.Length)
    {
        rating = args[++index];
    }
    else if (args[index] is "--evidence" && index + 1 < args.Length)
    {
        evidence = args[++index];
    }
    else if (path is null && !args[index].StartsWith('-'))
    {
        path = args[index];
    }
    else
    {
        path = null;
        break;
    }
}

if (path is null || rating is not (null or "perfect" or "playable" or "runs" or "boots" or "broken"))
{
    Console.Error.WriteLine("usage: dotnet run tools/SessionMetrics.cs -- <export.jsonl> [--rating perfect|playable|runs|boots|broken] [--evidence docs/evidence/<name>.md]");
    return 2;
}

SessionReport report;
try
{
    report = SessionReport.Read(File.ReadLines(path));
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    // The path stays out of the message, since it names the user's folders.
    Console.Error.WriteLine($"error: the export cannot be read ({exception.GetType().Name}).");
    return 1;
}
catch (InvalidDataException exception)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 1;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;

// An export without a session has only what the app knew.
if (!report.HasSession)
{
    Console.WriteLine("## Besides the session\n");
    Console.Write(report.Besides());
    return 0;
}

Console.WriteLine("## Metrics\n");
Console.Write(report.MetricsTable());
Console.WriteLine("\n## Long frames\n");
Console.Write(report.LongFrames());
Console.WriteLine("\n## Processor time per frame\n");
Console.Write(report.ProcessorTime());
Console.WriteLine("\n## Captured lines\n");
Console.Write(report.CapturedLines());
Console.WriteLine("\n## Report entry\n");
Console.WriteLine(report.ReportEntry(rating, evidence));
Console.WriteLine("\n## Log summary\n");
Console.Write(report.LogSummary());
Console.WriteLine("\n## Besides the session\n");
Console.Write(report.Besides());
return 0;

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Sessions;

/// <summary>
/// What an export holds after a session's lines (docs/design/session-flow.md section 8): what the app
/// knows of itself, of earlier sessions, of the previous run's crash, of JIT and of its own log. Every
/// source is optional, and a part that cannot be read leaves a line that says so.
/// </summary>
public sealed partial class ExportContext
{
    private const int CurrentRunLines = 300;
    private const int EarlierRunLines = 100;
    private const int LineLength = 2000;

    /// <summary>Gets how the app was built, or null.</summary>
    public BuildStamp? Build { get; init; }

    /// <summary>Gets the device, or null.</summary>
    public IDeviceInfo? Device { get; init; }

    /// <summary>Gets the previous run's crash records, or null.</summary>
    public CrashRecordStore? CrashRecords { get; init; }

    /// <summary>Gets the JIT flow, or null.</summary>
    public JitFlow? Jit { get; init; }

    /// <summary>Gets the log, flushed before its files are read, or null.</summary>
    public IFlushableLog? Log { get; init; }

    /// <summary>Gets the log's files, this run's first and then the earlier runs', the newest first.</summary>
    public IReadOnlyList<string> LogFiles { get; init; } = [];

    // The longest wait for the log's queued lines. The app keeps this value; a test that needs them on a
    // busy machine waits longer.
    internal TimeSpan LogFlushBound { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets the clock of the export's time.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>
    /// Makes the lines. The caller is on the UI thread: what the app holds in memory is read before the
    /// first wait, and the files are read off that thread.
    /// </summary>
    /// <param name="records">The session records.</param>
    /// <param name="exported">The record whose lines stand before these, or null for none.</param>
    /// <param name="now">The export's time.</param>
    /// <param name="redactor">Removes the personal data from a log line before the line is cut.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The lines, not yet redacted.</returns>
    internal async Task<IReadOnlyList<JsonObject>> LinesAsync(
        SessionRecordStore records,
        string? exported,
        DateTimeOffset now,
        PersonalDataRedactor redactor,
        CancellationToken cancellationToken)
    {
        List<JsonObject> export = [];
        List<JsonObject> state = [];
        Add(export, "export", () => export.Add(Heading(now, exported is not null)));
        Add(state, "crash", () => AddCrash(state));
        Add(state, "managedException", () => AddManagedException(state));
        Add(state, "jit", () => AddJit(state));

        List<JsonObject> earlier = [];
        try
        {
            earlier.AddRange(await records.EarlierSessionsAsync(exported, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            earlier.Add(Unread("earlierSession", exception));
        }

        var log = await Task.Run(() => ReadLog(redactor), cancellationToken).ConfigureAwait(false);
        return [.. export, .. earlier, .. state, .. log];
    }

    private static void Add(List<JsonObject> lines, string type, Action add)
    {
        try
        {
            add();
        }
        catch (Exception exception)
        {
            lines.Add(Unread(type, exception));
        }
    }

    // Only the type is named: a message can hold a path.
    private static JsonObject Unread(string type, Exception exception) =>
        new() { ["type"] = type, ["problem"] = $"Could not be read ({exception.GetType().Name})." };

    private JsonObject Heading(DateTimeOffset now, bool session)
    {
        var line = new JsonObject
        {
            ["type"] = "export",
            ["exportedUtc"] = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        };
        if (Build is { } build)
        {
            line["paneportVersion"] = build.Version;
            line["commit"] = build.Commit;
            line["configuration"] = build.Configuration;
        }

        if (Device is { } device)
        {
            line["device"] = device.ModelIdentifier;
            line["iosVersion"] = device.SystemVersion;
            line["iosBuild"] = device.SystemBuild;
        }

        line["session"] = session;
        return line;
    }

    private void AddCrash(List<JsonObject> lines)
    {
        if (CrashRecords is not { } store || store.Current.Status == CrashRecordStatus.None)
        {
            return;
        }

        var part = DiagnosticsViewModel.HostPart(null, store.Current, null);
        lines.Add(PartLine("crash", part.Summary, part.Rows));
    }

    // The rows of the Diagnostics page, with every frame. The build's commit is written apart, because
    // among other words the redactor would take it for a key.
    private void AddManagedException(List<JsonObject> lines)
    {
        if (CrashRecords is not { } store || store.ManagedException.Status == CrashRecordStatus.None)
        {
            return;
        }

        var part = DiagnosticsViewModel.ManagedPart(null, store.ManagedException, string.Empty);
        if (part.CanShowAllFrames)
        {
            part.ShowAllFramesCommand.Execute(null);
        }

        IReadOnlyList<DiagnosticsRow> rows = part.Rows;
        var build = store.ManagedException.Record is { } record ? CommitAndVersion().Match(record.Build) : Match.Empty;
        if (build.Success)
        {
            rows = [.. rows.Where(row => row.Label != "Build")];
        }

        var line = PartLine("managedException", part.Summary, rows);
        if (build.Success)
        {
            line["commit"] = build.Groups[1].Value;
            line["version"] = build.Groups[2].Value;
        }

        if (store.Current.Status != CrashRecordStatus.None)
        {
            line["pairsWithCrash"] = store.RecordsPair;
        }

        lines.Add(line);
    }

    // A record that is malformed has no rows, and its summary names the problem.
    private static JsonObject PartLine(string type, string summary, IReadOnlyList<DiagnosticsRow> rows)
    {
        var line = new JsonObject { ["type"] = type };
        if (summary.Length > 0)
        {
            line["summary"] = summary;
        }

        if (rows.Count > 0)
        {
            var values = new JsonObject();
            foreach (var row in rows)
            {
                values[row.Label] = row.Value;
            }

            line["rows"] = values;
        }

        return line;
    }

    // The words of "Export diagnostics" (EvidenceReport).
    private void AddJit(List<JsonObject> lines)
    {
        if (Jit is not { } flow)
        {
            return;
        }

        var line = new JsonObject { ["type"] = "jit" };
        if (flow.Status is { } status)
        {
            line["state"] = status.State.ToString();
            if (status.Failure != JitFailure.None)
            {
                line["reason"] = status.Failure.ToString();
            }

            line["poolMiB"] = status.PoolMiB;
            line["requestedMiB"] = status.RequestedMiB;
        }
        else
        {
            line["problem"] = "The host could not tell.";
        }

        lines.Add(line);
    }

    private List<JsonObject> ReadLog(PersonalDataRedactor redactor)
    {
        List<JsonObject> lines = [];
        Add(lines, "appLog", () => FlushLog(lines));
        for (var index = 0; index < LogFiles.Count; index++)
        {
            var run = index;
            try
            {
                AddRun(lines, run, redactor);
            }
            catch (Exception exception)
            {
                var line = Unread("appLog", exception);
                line["run"] = run;
                lines.Add(line);
            }
        }

        return lines;
    }

    // A log that has stopped, as after a failed write on a full device, cannot be flushed either.
    private void FlushLog(List<JsonObject> lines)
    {
        if (Log?.Flush(LogFlushBound) is false)
        {
            lines.Add(new JsonObject
            {
                ["type"] = "appLog",
                ["run"] = 0,
                ["problem"] = "The newest lines may be missing: the log was not written out in time, or it has stopped.",
            });
        }
    }

    private void AddRun(List<JsonObject> lines, int run, PersonalDataRedactor redactor)
    {
        if (!File.Exists(LogFiles[run]))
        {
            return;
        }

        var kept = run == 0 ? CurrentRunLines : EarlierRunLines;
        var last = new Queue<string>(kept);
        var leftOut = 0;
        var withheld = 0;
        var fromProgram = false;

        // The log's writer holds this run's file open.
        using var reader = new StreamReader(
            new FileStream(LogFiles[run], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (reader.ReadLine() is { } line)
        {
            // A program's line can name a game that this export is not about. A line without a source goes on
            // from the one before it.
            if (LogLineSource().Match(line) is { Success: true } start)
            {
                fromProgram = start.Groups[1].Value is NativeRuntimeHost.ProgramLogSource or NativeRuntimeHost.OldLogSource;
            }

            if (fromProgram)
            {
                withheld++;
                continue;
            }

            if (last.Count == kept)
            {
                last.Dequeue();
                leftOut++;
            }

            last.Enqueue(line);
        }

        // Redacted before the cut, which could otherwise leave a part of what a rule would take out.
        foreach (var line in last)
        {
            lines.Add(new JsonObject { ["type"] = "appLog", ["run"] = run, ["text"] = Cut(redactor.Redact(SteamApp().Replace(line, "<id>"))) });
        }

        if (leftOut > 0 || withheld > 0)
        {
            var end = new JsonObject { ["type"] = "appLogEnd", ["run"] = run, ["leftOut"] = leftOut };
            if (withheld > 0)
            {
                end["withheld"] = withheld;
            }

            lines.Add(end);
        }
    }

    private static string Cut(string line) => line.Length <= LineLength
        ? line
        : line[..(char.IsHighSurrogate(line[LineLength - 1]) ? LineLength - 1 : LineLength)];

    // The build stamp of a managed exception record: the commit, then the version.
    [GeneratedRegex(@"^([0-9a-f]{40}), (.*)\z")]
    private static partial Regex CommitAndVersion();

    // The start of a line of FileLog: the time, the level and the source.
    [GeneratedRegex(@"^\d{4}-\d\d-\d\dT[\d:.]+Z [A-Za-z]+ ([^\s:]+): ")]
    private static partial Regex LogLineSource();

    // The number of a Steam app or depot, which names a game as well as its title does.
    [GeneratedRegex(@"(?<=\b(?:app|depot) )\d+", RegexOptions.IgnoreCase)]
    private static partial Regex SteamApp();
}

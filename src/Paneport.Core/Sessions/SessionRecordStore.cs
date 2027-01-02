// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Paneport.Core.Logging;

namespace Paneport.Core.Sessions;

/// <summary>
/// The records of the game sessions, one JSON Lines file each, and their exports
/// (docs/design/session-flow.md section 8). A record is written while its session runs, so it is
/// there after the relaunch, and after a crash up to the last flush. It stays on the device; only an
/// export, which is redacted, is meant to leave it.
/// </summary>
public sealed class SessionRecordStore
{
    /// <summary>How many records the folder keeps; older ones are deleted.</summary>
    public const int Kept = 10;

    /// <summary>How many exports the folder keeps; older ones are deleted.</summary>
    public const int KeptExports = 5;

    /// <summary>The ending of a record's file name.</summary>
    public const string Extension = ".jsonl";

    /// <summary>
    /// The ending of an export's file name. An export has the same lines as a record, but the player sends it on:
    /// GitHub takes no attachment whose name ends in .jsonl, and iOS opens a text file with a tap.
    /// </summary>
    public const string ExportExtension = ".txt";

    /// <summary>
    /// The file that keeps the name of the record without an end that no start has to tell of: the player
    /// was told already, or the app was there when the record stopped.
    /// </summary>
    public const string NoticedFileName = "unfinished.noticed";

    /// <summary>The file that keeps the name of the record that was made last.</summary>
    public const string NewestFileName = "newest.record";

    private const string ExportFolderName = "export";
    private const string ExportPrefix = "paneport-";
    private const string FramesStart = "{\"type\":\"frames\"";
    private const string LogSource = nameof(SessionRecordStore);

    // The values of these members are the app's own and are written as they are; every other text is
    // redacted. A game's build and Paneport's commit are long hexadecimal numbers that the redactor
    // would take for keys.
    private static readonly HashSet<string> s_ownMembers = new(StringComparer.Ordinal)
    {
        "type", "format", "startedUtc", "paneportVersion", "commit", "configuration", "device",
        "iosVersion", "iosBuild", "gameBuild", "level", "from", "thermal", "pressure", "state",
        "metalFx", "aspectRatio", "touchMode", "finishedUtc", "what", "exportedUtc",
    };

    // The export is read by people before it is shared, so it keeps < and > as they are.
    private static readonly JsonSerializerOptions s_export = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _folder;
    private readonly ILog _log;
    private bool _lookedForUnfinished;

    /// <summary>Creates the store.</summary>
    /// <param name="folder">The folder of the records, below the caches folder.</param>
    /// <param name="log">The log.</param>
    public SessionRecordStore(string folder, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(log);
        _folder = folder;
        _log = log;
    }

    /// <summary>Lists the records, the newest first.</summary>
    /// <returns>The full paths.</returns>
    public IReadOnlyList<string> List()
    {
        try
        {
            if (!Directory.Exists(_folder))
            {
                return [];
            }

            // The names start with the time, so their order is the order of the sessions. A clock that was
            // ahead breaks that order, so the record that was made last comes first whatever its name.
            var newest = ReadNewest();
            return [.. Directory.EnumerateFiles(_folder, "*" + Extension)
                .OrderByDescending(path => Path.GetFileName(path) == newest)
                .ThenByDescending(Path.GetFileName, StringComparer.Ordinal)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Listing the session records failed with {exception.GetType().Name}.");
            return [];
        }
    }

    /// <summary>Begins the record of a session and deletes the oldest beyond <see cref="Kept"/>.</summary>
    /// <param name="header">What the record says about the session.</param>
    /// <returns>The recorder; null when the file cannot be made, which the log says.</returns>
    public SessionRecorder? Create(SessionHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);

        // From here on the newest record is one of this run.
        _lookedForUnfinished = true;
        try
        {
            Directory.CreateDirectory(_folder);
            var name = string.Create(
                CultureInfo.InvariantCulture, $"{header.StartedUtc.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{header.TitleId}");
            var path = Path.Combine(_folder, name + Extension);
            for (var number = 2; File.Exists(path); number++)
            {
                path = Path.Combine(_folder, $"{name}-{number}{Extension}");
            }

            var recorder = new SessionRecorder(path, header, _log);
            NoteNewest(path);
            Prune();
            return recorder;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Making the session record failed with {exception.GetType().Name}.");
            return null;
        }
    }

    /// <summary>
    /// Looks whether the last session of an earlier run stopped without an end while the app was in
    /// front, and notes that the player was told, so that no later look gives it again.
    /// </summary>
    /// <remarks>
    /// A player who closes the app with a swipe opens the app switcher first, so such a record ends with
    /// the app away and gives nothing here. The same holds for an app that iOS ended in the background,
    /// which looks the same, and for a record of a version that did not note where the app was.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>What the record's last lines say, or null.</returns>
    public async Task<UnfinishedSession?> TakeUnfinishedAsync(CancellationToken cancellationToken)
    {
        if (_lookedForUnfinished || List() is not [var latest, ..])
        {
            return null;
        }

        UnfinishedSession? unfinished;
        try
        {
            unfinished = await WasNoticedAsync(latest, cancellationToken).ConfigureAwait(false)
                ? null
                : await ReadUnfinishedAsync(latest, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the last session record failed with {exception.GetType().Name}.");
            return null;
        }

        _lookedForUnfinished = true;
        if (unfinished is not null)
        {
            TryMarkNoticed(latest, _log);
        }

        return unfinished;
    }

    /// <summary>Notes that no later start has to tell of a record without an end.</summary>
    /// <param name="record">The record's full path.</param>
    /// <param name="log">The log, which says when that fails.</param>
    /// <returns>Whether it is noted.</returns>
    internal static bool TryMarkNoticed(string record, ILog log)
    {
        try
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(record)!, NoticedFileName), Path.GetFileName(record));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write(LogLevel.Warning, LogSource, $"Noting the unfinished session failed with {exception.GetType().Name}.");
            return false;
        }
    }

    /// <summary>
    /// Writes the export of a record: the same lines with the personal data removed from every text
    /// that the app did not make itself. A last line that a crash cut short is left out.
    /// </summary>
    /// <param name="record">The record's full path, as <see cref="List"/> gives it.</param>
    /// <param name="redactor">Removes the personal data.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The export's full path.</returns>
    /// <exception cref="IOException">The record cannot be read or the export cannot be written.</exception>
    public Task<string> ExportAsync(string record, PersonalDataRedactor redactor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(record);
        return ExportAsync(record, default, redactor, [], cancellationToken);
    }

    /// <summary>
    /// Writes an export: the record's lines as above, when there is a record, and after them further lines,
    /// whose texts are redacted in the same way.
    /// </summary>
    /// <param name="record">The record's full path, or null when there is none.</param>
    /// <param name="now">
    /// The export's time, which ends the file's name. So two exports of one session have two names, and neither
    /// takes the place of the other where the user saves both.
    /// </param>
    /// <param name="redactor">Removes the personal data.</param>
    /// <param name="added">The further lines; their texts are changed in place.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The export's full path.</returns>
    /// <exception cref="IOException">The record cannot be read or the export cannot be written.</exception>
    public async Task<string> ExportAsync(
        string? record,
        DateTimeOffset now,
        PersonalDataRedactor redactor,
        IReadOnlyList<JsonObject> added,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        ArgumentNullException.ThrowIfNull(added);

        var lines = new List<string>();
        if (record is not null)
        {
            await foreach (var line in ReadLinesAsync(record, cancellationToken).ConfigureAwait(false))
            {
                if (ParseLine(line) is { } entry)
                {
                    Redact(entry, redactor);
                    lines.Add(entry.ToJsonString(s_export));
                }
            }
        }

        foreach (var entry in added)
        {
            Redact(entry, redactor);
            lines.Add(entry.ToJsonString(s_export));
        }

        var folder = Path.Combine(_folder, ExportFolderName);
        Directory.CreateDirectory(folder);
        var name = record is null ? "app" : "session-" + Path.GetFileNameWithoutExtension(record);
        var export = Path.Combine(folder, string.Create(
            CultureInfo.InvariantCulture,
            $"{ExportPrefix}{name}-{now.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}{ExportExtension}"));
        await File.WriteAllLinesAsync(export, lines, cancellationToken).ConfigureAwait(false);
        PruneExports(folder, export);
        return export;
    }

    // A line of the export for each record but the exported one, the newest first. It names no title:
    // which other games the player has is nobody's business.
    internal async Task<IReadOnlyList<JsonObject>> EarlierSessionsAsync(string? exported, CancellationToken cancellationToken)
    {
        var sessions = new List<JsonObject>();
        foreach (var record in List().Where(record => record != exported))
        {
            try
            {
                sessions.Add(await SummarizeAsync(record, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                sessions.Add(new JsonObject
                {
                    ["type"] = "earlierSession",
                    ["problem"] = $"Could not be read ({exception.GetType().Name}).",
                });
            }
        }

        return sessions;
    }

    private static async Task<JsonObject> SummarizeAsync(string record, CancellationToken cancellationToken)
    {
        string? started = null;
        double? seconds = null;
        string? cause = null;
        JsonObject? end = null;
        await foreach (var line in ReadLinesAsync(record, cancellationToken).ConfigureAwait(false))
        {
            // Most of a long record is frame times, which say nothing here.
            if (line.StartsWith(FramesStart, StringComparison.Ordinal) || ParseLine(line) is not { } entry)
            {
                continue;
            }

            seconds = Value<double?>(entry, "s") ?? seconds;
            switch (Value<string>(entry, "type"))
            {
                case "session":
                    started = Value<string>(entry, "startedUtc");
                    break;
                case "cause":
                    cause = Value<string>(entry, "kind");
                    break;
                case "end":
                    end = entry;
                    break;
                default:
                    break;
            }
        }

        var summary = new JsonObject { ["type"] = "earlierSession" };
        if (started is not null)
        {
            summary["startedUtc"] = started;
        }

        if (seconds is { } length)
        {
            summary["seconds"] = length;
        }

        if (end is null)
        {
            summary["ended"] = false;
            return summary;
        }

        // The reason of an end with a known cause can name a file of the game.
        if (cause is not null)
        {
            summary["cause"] = cause;
        }
        else if (Value<string>(end, "reason") is { } reason)
        {
            summary["reason"] = reason;
        }

        if (Value<long?>(end, "exitCode") is { } code)
        {
            summary["exitCode"] = code;
        }

        return summary;
    }

    // The recorder may still hold the file open: a session that is over waits for its last lines.
    private static async IAsyncEnumerable<string> ReadLinesAsync(
        string record, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            yield return line;
        }
    }

    private string NoticedPath => Path.Combine(_folder, NoticedFileName);

    private string NewestPath => Path.Combine(_folder, NewestFileName);

    // Null where no record was noted, as in the folder of an older build.
    private string? ReadNewest()
    {
        try
        {
            return File.Exists(NewestPath) ? File.ReadAllText(NewestPath) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the name of the newest session record failed with {exception.GetType().Name}.");
            return null;
        }
    }

    private void NoteNewest(string record)
    {
        try
        {
            File.WriteAllText(NewestPath, Path.GetFileName(record));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The session has its record all the same.
            _log.Write(LogLevel.Warning, LogSource, $"Noting the newest session record failed with {exception.GetType().Name}.");
        }
    }

    private async Task<bool> WasNoticedAsync(string record, CancellationToken cancellationToken) =>
        File.Exists(NoticedPath)
        && await File.ReadAllTextAsync(NoticedPath, cancellationToken).ConfigureAwait(false) == Path.GetFileName(record);

    // Null for a record that ends, or whose last word on the app is not that it was in front.
    private static async Task<UnfinishedSession?> ReadUnfinishedAsync(string record, CancellationToken cancellationToken)
    {
        string? presence = null;
        JsonObject? memory = null;
        await foreach (var line in ReadLinesAsync(record, cancellationToken).ConfigureAwait(false))
        {
            // Most of a long record is frame times, which say nothing here.
            if (line.StartsWith(FramesStart, StringComparison.Ordinal) || ParseLine(line) is not { } entry)
            {
                continue;
            }

            switch (Value<string>(entry, "type"))
            {
                case "app":
                    presence = Value<string>(entry, "state");
                    break;
                case "memory":
                    memory = entry;
                    break;
                case "end":
                    return null;
                default:
                    break;
            }
        }

        return presence == "active"
            ? new UnfinishedSession(Value<long?>(memory, "footprintMiB"), Value<long?>(memory, "limitMiB"))
            : null;
    }

    private static T? Value<T>(JsonObject? entry, string name) =>
        entry?[name] is JsonValue value && value.TryGetValue<T>(out var content) ? content : default;

    private static JsonObject? ParseLine(string line)
    {
        try
        {
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Redact(JsonObject entry, PersonalDataRedactor redactor)
    {
        foreach (var (name, value) in entry.ToArray())
        {
            switch (value)
            {
                case JsonObject inner:
                    Redact(inner, redactor);
                    break;
                case JsonValue text when !s_ownMembers.Contains(name) && text.TryGetValue<string>(out var content):
                    entry[name] = redactor.Redact(content);
                    break;
                default:
                    break;
            }
        }
    }

    private void Prune() => Delete(List().Skip(Kept), "session record");

    // The share sheet of an earlier export has closed before the next one is written, so nothing reads the old files.
    // The new one stays whatever the clock says of the others.
    private void PruneExports(string folder, string written)
    {
        try
        {
            Delete(
                new DirectoryInfo(folder).GetFiles(ExportPrefix + "*")
                    .Where(file => file.FullName != Path.GetFullPath(written))
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .Skip(KeptExports - 1)
                    .Select(file => file.FullName),
                "export");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The new report is written, so it is shared all the same.
            _log.Write(LogLevel.Warning, LogSource, $"Listing the old exports failed with {exception.GetType().Name}.");
        }
    }

    private void Delete(IEnumerable<string> paths, string what)
    {
        foreach (var path in paths)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.Write(LogLevel.Warning, LogSource, $"Deleting an old {what} failed with {exception.GetType().Name}.");
            }
        }
    }
}

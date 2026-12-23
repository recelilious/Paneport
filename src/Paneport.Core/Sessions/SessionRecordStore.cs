// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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

    /// <summary>The ending of a record's file name.</summary>
    public const string Extension = ".jsonl";

    private const string ExportFolderName = "export";
    private const string LogSource = nameof(SessionRecordStore);

    // The values of these members are the app's own and are written as they are; every other text is
    // redacted. A game's build and Paneport's commit are long hexadecimal numbers that the redactor
    // would take for keys.
    private static readonly HashSet<string> s_ownMembers = new(StringComparer.Ordinal)
    {
        "type", "format", "startedUtc", "paneportVersion", "commit", "configuration", "device",
        "iosVersion", "iosBuild", "gameBuild", "level", "from", "thermal", "pressure", "state",
        "metalFx", "touchMode", "finishedUtc",
    };

    // The export is read by people before it is shared, so it keeps < and > as they are.
    private static readonly JsonSerializerOptions s_export = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _folder;
    private readonly ILog _log;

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

            // The names start with the time, so their order is the order of the sessions.
            return [.. Directory.EnumerateFiles(_folder, "*" + Extension)
                .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)];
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
        try
        {
            Directory.CreateDirectory(_folder);
            var name = $"{header.StartedUtc.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{header.TitleId}";
            var path = Path.Combine(_folder, name + Extension);
            for (var number = 2; File.Exists(path); number++)
            {
                path = Path.Combine(_folder, $"{name}-{number}{Extension}");
            }

            var recorder = new SessionRecorder(path, header, _log);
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
    /// Writes the export of a record: the same lines with the personal data removed from every text
    /// that the app did not make itself. A last line that a crash cut short is left out.
    /// </summary>
    /// <param name="record">The record's full path, as <see cref="List"/> gives it.</param>
    /// <param name="redactor">Removes the personal data.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The export's full path.</returns>
    /// <exception cref="IOException">The record cannot be read or the export cannot be written.</exception>
    public async Task<string> ExportAsync(string record, PersonalDataRedactor redactor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(record);
        ArgumentNullException.ThrowIfNull(redactor);

        var lines = new List<string>();
        foreach (var line in await ReadLinesAsync(record, cancellationToken).ConfigureAwait(false))
        {
            if (ParseLine(line) is { } entry)
            {
                Redact(entry, redactor);
                lines.Add(entry.ToJsonString(s_export));
            }
        }

        var folder = Path.Combine(_folder, ExportFolderName);
        Directory.CreateDirectory(folder);
        var export = Path.Combine(
            folder, "paneport-session-" + Path.GetFileNameWithoutExtension(record) + Extension);
        await File.WriteAllLinesAsync(export, lines, cancellationToken).ConfigureAwait(false);
        return export;
    }

    // The recorder may still hold the file open: a session that is over waits for its last lines.
    private static async Task<List<string>> ReadLinesAsync(string record, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        var lines = new List<string>();
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }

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

    private void Prune()
    {
        foreach (var path in List().Skip(Kept))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.Write(LogLevel.Warning, LogSource, $"Deleting an old session record failed with {exception.GetType().Name}.");
            }
        }
    }
}

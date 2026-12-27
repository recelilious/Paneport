// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Paneport.Core.Files;

// What a run is about to do, written whole before its first rename (docs/design/file-manager.md section 4). The
// paths are relative to the app container, whose own place changes with an update of the app, with '/' between
// the names.
internal sealed class FileJournal
{
    internal const int CurrentFormat = 1;

    public int Format { get; set; }

    // The renames in their order.
    public List<JournalMove> Moves { get; set; } = [];

    // The folders that a move joins into others, the deepest first, which go when they are empty.
    public List<string> Emptied { get; set; } = [];

    // The Steam apps in whose folders something changes.
    public List<uint> Apps { get; set; } = [];

    internal byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this, FileJournalJsonContext.Default.FileJournal);

    // Returns the journal, or null when it is damaged, or of a format that this version does not know.
    internal static FileJournal? Parse(ReadOnlySpan<byte> utf8)
    {
        try
        {
            return JsonSerializer.Deserialize(utf8, FileJournalJsonContext.Default.FileJournal) is { Format: CurrentFormat } journal
                && journal.Moves.All(move => IsPath(move.From) && IsPath(move.To)) && journal.Emptied.All(IsPath)
                ? journal
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal bool SaysTheSame(FileJournal other) =>
        Moves.SequenceEqual(other.Moves) && Emptied.SequenceEqual(other.Emptied) && Apps.SequenceEqual(other.Apps);

    // A path that stays below the container.
    private static bool IsPath(string? path) =>
        path is not null && !path.Split('/').Any(name => name is "" or "." or "..");
}

// One rename: an entry goes from one path to another.
internal sealed record JournalMove(string From, string To);

// The source-generated JSON of a run's journal, so that nothing reflects at run time.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(FileJournal))]
internal sealed partial class FileJournalJsonContext : JsonSerializerContext;

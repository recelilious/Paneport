// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;
using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// What download.json holds (section 8). A file of another format version or one that cannot be
// read counts as missing: the download's folder is then not taken for a download.
internal sealed class DownloadRecord
{
    internal const int CurrentFormat = 1;

    public int Format { get; set; }

    public uint AppId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string InstallFolder { get; set; } = string.Empty;

    public ulong BuildId { get; set; }

    public string Language { get; set; } = string.Empty;

    public List<DownloadDepot> Depots { get; set; } = [];

    // What Steam's app information said when the download was asked for, or when its manifests
    // changed. Null for a download that an older version began, which gets no facts.json.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(SteamAppFactsConverter))]
    public SteamAppFacts? SteamFacts { get; set; }

    public DownloadKind Kind { get; set; }

    public bool StartedByUser { get; set; }

    // When the title was put into the queue. Null in a file of a version that did not write it.
    public DateTimeOffset? StartedUtc { get; set; }

    // Smaller numbers come first in the queue.
    public long Order { get; set; }

    public DownloadState State { get; set; }

    public DownloadStopReason Reason { get; set; }

    public DownloadPhase Phase { get; set; }

    // The bytes written and the plan's size when the download last stopped, only to be shown and
    // for the early check of free space: the journal says what is really written. Null for a
    // download that never had a plan.
    public long WrittenBytes { get; set; }

    public long? TotalBytes { get; set; }

    // A copy that no one else changes, so that it can be saved while the original goes on changing.
    internal DownloadRecord Clone() => new()
    {
        Format = Format,
        AppId = AppId,
        Name = Name,
        InstallFolder = InstallFolder,
        BuildId = BuildId,
        Language = Language,
        Depots = [.. Depots.Select(static depot => new DownloadDepot { AppId = depot.AppId, DepotId = depot.DepotId, ManifestId = depot.ManifestId, Size = depot.Size, CustomExecutable = depot.CustomExecutable })],
        SteamFacts = SteamFacts,
        Kind = Kind,
        StartedByUser = StartedByUser,
        StartedUtc = StartedUtc,
        Order = Order,
        State = State,
        Reason = Reason,
        Phase = Phase,
        WrittenBytes = WrittenBytes,
        TotalBytes = TotalBytes,
    };

    internal byte[] ToBytes()
    {
        Format = CurrentFormat;
        return JsonSerializer.SerializeToUtf8Bytes(this, DownloadRecordJsonContext.Default.DownloadRecord);
    }

    // The name alone, of a file that is JSON but no record of this build.
    internal static string? ParseName(ReadOnlyMemory<byte> utf8)
    {
        try
        {
            using var document = JsonDocument.Parse(utf8);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("name", out var name)
                && name.ValueKind == JsonValueKind.String
                ? name.GetString()
                : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: the text holds half of a surrogate pair.
            return null;
        }
    }

    internal static DownloadRecord? Parse(ReadOnlySpan<byte> utf8)
    {
        DownloadRecord? record;
        try
        {
            record = JsonSerializer.Deserialize(utf8, DownloadRecordJsonContext.Default.DownloadRecord);
        }
        catch (JsonException)
        {
            return null;
        }

        if (record is null
            || record.Format != CurrentFormat
            || record.Name is null
            || record.InstallFolder is null
            || record.Language is null
            || record.Depots is null
            || record.Depots.Any(static depot => depot is null)
            || !Enum.IsDefined(record.Kind)
            || !Enum.IsDefined(record.State)
            || !Enum.IsDefined(record.Reason)
            || !Enum.IsDefined(record.Phase)
            || record.WrittenBytes < 0
            || record.WrittenBytes > (record.TotalBytes ?? 0))
        {
            return null;
        }

        // Damaged facts say nothing, and the download goes on without them.
        if (record.SteamFacts is { } facts && !facts.IsWhole())
        {
            record.SteamFacts = null;
        }

        return record;
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Steam;

namespace Paneport.Steam.Content;

// What the Steam gate shows of a manifest (S2.3.5), and which chunks it downloads (S2.3.6).
internal static class ManifestSummaries
{
    // How many of the downloaded chunks are the manifest's largest, at most (L2's integration).
    public const int LargestTestChunks = 3;

    // Files without folders; distinct chunks, since files can share one; and the files' sizes.
    public static ManifestSummary Summarize(DepotManifestData manifest, TimeSpan downloadTime)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var files = manifest.Files.Where(file => !file.IsDirectory).ToList();
        var size = 0UL;
        foreach (var file in files)
        {
            size += file.Size;
        }

        return new ManifestSummary(manifest.DepotId, files.Count, DistinctChunks(manifest).Count, size, downloadTime);
    }

    // The chunks that a test download takes: mostly the smallest, so that it is quick, and a few of
    // the largest, which have the full size, so that it also decrypts and decompresses such chunks
    // under full ahead-of-time compilation. The same manifest always gives the same chunks, the
    // small ones first.
    public static IReadOnlyList<ManifestChunk> TestChunks(DepotManifestData manifest, int count)
    {
        var chunks = DistinctChunks(manifest);
        if (chunks.Count <= count)
        {
            return chunks;
        }

        var largest = chunks
            .OrderByDescending(chunk => chunk.UncompressedLength)
            .ThenByDescending(chunk => chunk.CompressedLength)
            .ThenBy(chunk => chunk.IdText, StringComparer.Ordinal)
            .Take(Math.Min(LargestTestChunks, count / 2))
            .ToHashSet();
        return [.. chunks.Where(chunk => !largest.Contains(chunk)).Take(count - largest.Count), .. chunks.Where(largest.Contains)];
    }

    // The distinct chunks of the manifest, smallest first and then by ID.
    public static IReadOnlyList<ManifestChunk> DistinctChunks(DepotManifestData manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var chunks = new List<ManifestChunk>();
        foreach (var chunk in manifest.Files.SelectMany(file => file.Chunks))
        {
            if (seen.Add(chunk.IdText))
            {
                chunks.Add(chunk);
            }
        }

        return [.. chunks.OrderBy(chunk => chunk.CompressedLength).ThenBy(chunk => chunk.IdText, StringComparer.Ordinal)];
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// A chunk that the plan fetches once and writes to every place it belongs to.
internal sealed class PlannedChunk
{
    internal PlannedChunk(int index, int depotIndex, ManifestChunk chunk, ChunkPlace[] places)
    {
        Index = index;
        DepotIndex = depotIndex;
        Chunk = chunk;
        Places = places;
    }

    // The place in the plan's chunk list, which names the chunk in the journal.
    internal int Index { get; }

    // The place of the chunk's depot in the list of manifests that the plan was made from.
    internal int DepotIndex { get; }

    internal ManifestChunk Chunk { get; }

    internal int Length => (int)Chunk.UncompressedLength;

    // The bytes that writing the chunk takes in all: its length once for each place.
    internal long BytesWritten => (long)Length * Places.Count;

    internal IReadOnlyList<ChunkPlace> Places { get; }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;

namespace Paneport.Core.Downloads;

// Reads chunks from the installed files of a title, so that an update does not fetch what the
// disk has (section 11). A chunk is returned only after its length and hash were checked, so a
// file that the user changed or that is damaged never reaches the new files.
internal sealed class InstalledContent
{
    private readonly InstallPlan _plan;
    private readonly string _installFolder;

    internal InstalledContent(InstallPlan plan, string installFolder)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrEmpty(installFolder);
        _plan = plan;
        _installFolder = installFolder;
    }

    // Returns the verified content of the chunk, or null when no installed file has it.
    internal bool TryReadChunk(PlannedChunk chunk, [NotNullWhen(true)] out byte[]? bytes)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        bytes = null;
        foreach (var place in _plan.InstalledPlacesOf(chunk))
        {
            var candidate = TryRead(place, chunk);
            if (candidate is not null)
            {
                bytes = candidate;
                return true;
            }
        }

        return false;
    }

    private byte[]? TryRead(InstalledPlace place, PlannedChunk chunk)
    {
        try
        {
            // A link inside the title's folder could lead anywhere, so it is not read.
            if (SafeTree.RunsThroughLink(_installFolder, place.Path, includeLast: true))
            {
                return null;
            }

            using var handle = File.OpenHandle(
                InstallPath.Combine(_installFolder, place.Path),
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                FileOptions.None);
            var content = new byte[chunk.Length];
            var read = 0;
            while (read < content.Length)
            {
                var count = RandomAccess.Read(handle, content.AsSpan(read), place.Offset + read);
                if (count == 0)
                {
                    return null;
                }

                read += count;
            }

            return ChunkVerifier.Check(chunk.Chunk, content) == ChunkCheck.Matches ? content : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file that cannot be read is fetched from Steam instead.
            return null;
        }
    }
}

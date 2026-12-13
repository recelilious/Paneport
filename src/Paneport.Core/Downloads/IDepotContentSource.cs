// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// Where manifests and chunks come from: Steam's content servers, through Paneport.Steam
/// (<c>docs/design/library-and-downloads.md</c> section 10).
/// </summary>
/// <remarks>
/// Members may be called from any thread and several at a time. The source keeps depot keys,
/// request codes and server tokens to itself, asks for them again when a server refuses them, and
/// tries several servers for each request. Every failure but the caller's cancellation is a
/// <see cref="DepotContentException"/>.
/// </remarks>
public interface IDepotContentSource
{
    /// <summary>Downloads a manifest.</summary>
    /// <param name="depot">The depot and its version.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>The manifest, with its file names decrypted.</returns>
    /// <exception cref="DepotContentException">The manifest could not be had.</exception>
    Task<DepotManifestData> GetManifestAsync(DepotVersion depot, CancellationToken cancellationToken);

    /// <summary>Downloads a chunk, decrypts it and decompresses it. The caller verifies it.</summary>
    /// <param name="depot">The depot that holds the chunk.</param>
    /// <param name="chunk">The chunk's manifest entry.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>The chunk's content, in a buffer of the caller's own.</returns>
    /// <exception cref="DepotContentException">The chunk could not be had, or arrived damaged.</exception>
    Task<ReadOnlyMemory<byte>> GetChunkAsync(DepotVersion depot, ManifestChunk chunk, CancellationToken cancellationToken);
}

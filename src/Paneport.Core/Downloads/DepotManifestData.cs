// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// A depot manifest: the files of one version of a depot and the chunks they are made of. The
/// Steam service copies SteamKit2's manifest into it, and tests build their own (C-0011 section 1).
/// </summary>
public sealed class DepotManifestData
{
    /// <summary>Creates a manifest.</summary>
    /// <param name="depotId">The depot's ID.</param>
    /// <param name="manifestId">The manifest's ID.</param>
    /// <param name="files">The files and folders, in the manifest's order.</param>
    public DepotManifestData(uint depotId, ulong manifestId, IReadOnlyList<ManifestFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        DepotId = depotId;
        ManifestId = manifestId;
        Files = files;
    }

    /// <summary>Gets the depot's ID.</summary>
    public uint DepotId { get; }

    /// <summary>Gets the manifest's ID.</summary>
    public ulong ManifestId { get; }

    /// <summary>Gets the files and folders, in the manifest's order.</summary>
    public IReadOnlyList<ManifestFile> Files { get; }

    /// <summary>
    /// Gets whether a file of the manifest has the flag <c>CustomExecutable</c>, which marks CEG;
    /// null when that is not known, as for a manifest that was read from the disk, whose format
    /// keeps no such flag.
    /// </summary>
    public bool? HasCustomExecutable { get; init; }
}

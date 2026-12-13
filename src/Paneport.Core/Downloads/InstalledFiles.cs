// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// What an update knows about the installed title: the manifests it was installed from, and the
// size of an installed file by its relative path, or null when the file is missing.
internal sealed class InstalledFiles
{
    internal InstalledFiles(IReadOnlyList<DepotManifestData> manifests, Func<string, long?> sizeOf)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(sizeOf);
        Manifests = manifests;
        SizeOf = sizeOf;
    }

    internal IReadOnlyList<DepotManifestData> Manifests { get; }

    internal Func<string, long?> SizeOf { get; }
}

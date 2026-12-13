// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>A file or a folder of a manifest, with the chunks that its content is made of.</summary>
public sealed class ManifestFile
{
    /// <summary>Creates an entry.</summary>
    /// <param name="name">The path as SteamKit2 gives it, with the separator of the platform that read the manifest: backslashes on Windows, slashes elsewhere. It is not checked yet, and consumers accept both.</param>
    /// <param name="size">The file's size in bytes.</param>
    /// <param name="isDirectory">Whether the entry is a folder.</param>
    /// <param name="chunks">The file's chunks.</param>
    public ManifestFile(string name, ulong size, bool isDirectory, IReadOnlyList<ManifestChunk> chunks)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(chunks);
        Name = name;
        Size = size;
        IsDirectory = isDirectory;
        Chunks = chunks;
    }

    /// <summary>Gets the path with the separator of the platform that read the manifest (backslashes on Windows, slashes elsewhere), as SteamKit2 gives it. It is not checked yet, and consumers accept both.</summary>
    public string Name { get; }

    /// <summary>Gets the file's size in bytes.</summary>
    public ulong Size { get; }

    /// <summary>Gets whether the entry is a folder.</summary>
    public bool IsDirectory { get; }

    /// <summary>Gets whether the entry is a link, which is never created.</summary>
    public bool IsLink { get; init; }

    /// <summary>
    /// Gets whether the file is the user's configuration, which an update does not replace.
    /// </summary>
    public bool IsUserConfig { get; init; }

    /// <summary>Gets the file's chunks.</summary>
    public IReadOnlyList<ManifestChunk> Chunks { get; }
}

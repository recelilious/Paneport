// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Paneport.Core.Downloads;

namespace Paneport.Tests.Fakes;

// A depot manifest that tests build in a few lines, with the content of each file and chunk that it
// names. The content is made from a seed, so that two builders with the same arguments give the same
// bytes and the same chunk IDs, which is how tests make files that share chunks. Chunk IDs are
// the SHA-1 hashes of the content, as Steam's are. Nothing here is real Steam data.
internal sealed class SyntheticDepot
{
    // The depot and app IDs of tests lie far above any that Steam has assigned.
    public const uint DefaultDepotId = 4_100_000_101;
    public const uint DefaultAppId = 4_100_000_100;

    private readonly List<ManifestFile> _entries = [];
    private readonly Dictionary<string, byte[]> _chunkContent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _fileContent = new(StringComparer.Ordinal);

    public SyntheticDepot(uint depotId = DefaultDepotId, ulong manifestId = 1)
    {
        DepotId = depotId;
        ManifestId = manifestId;
    }

    public uint DepotId { get; }

    public ulong ManifestId { get; }

    // Whether a file of the depot has the flag CustomExecutable, as a manifest from Steam says.
    public bool HasCustomExecutable { get; set; }

    // The names of the files that were added, as they were given.
    public IReadOnlyCollection<string> FileNames => _fileContent.Keys;

    // Bytes that depend only on their length and the seed.
    public static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        var state = unchecked((uint)((seed * 2654435761L) + 12345));
        for (var i = 0; i < bytes.Length; i++)
        {
            state = unchecked((state * 1664525) + 1013904223);
            bytes[i] = (byte)(state >> 24);
        }

        return bytes;
    }

    // A file of a given size cut into chunks of chunkSize bytes; the last one is shorter.
    public SyntheticDepot AddFile(string name, int size, int seed = 1, int chunkSize = 1000, bool userConfig = false) =>
        AddFile(name, Bytes(size, seed), chunkSize, userConfig);

    public SyntheticDepot AddFile(string name, byte[] content, int chunkSize = 1000, bool userConfig = false)
    {
        var pieces = new List<byte[]>();
        for (var at = 0; at < content.Length; at += chunkSize)
        {
            pieces.Add(content[at..Math.Min(content.Length, at + chunkSize)]);
        }

        return AddPieces(name, userConfig, [.. pieces]);
    }

    // A file made of exactly these chunks, in this order. A piece with the same bytes in another
    // file is the same chunk.
    public SyntheticDepot AddPieces(string name, params byte[][] pieces) => AddPieces(name, false, pieces);

    public SyntheticDepot AddPieces(string name, bool userConfig, params byte[][] pieces)
    {
        var chunks = new List<ManifestChunk>();
        ulong offset = 0;
        foreach (var piece in pieces)
        {
            var chunk = MakeChunk(piece, offset);
            _chunkContent[chunk.IdText] = piece;
            chunks.Add(chunk);
            offset += (ulong)piece.Length;
        }

        _entries.Add(new ManifestFile(name, offset, isDirectory: false, chunks) { IsUserConfig = userConfig });
        _fileContent[name] = [.. pieces.SelectMany(static piece => piece)];
        return this;
    }

    public SyntheticDepot AddFolder(string name)
    {
        _entries.Add(new ManifestFile(name, 0, isDirectory: true, []));
        return this;
    }

    public SyntheticDepot AddLink(string name)
    {
        _entries.Add(new ManifestFile(name, 0, isDirectory: false, []) { IsLink = true });
        return this;
    }

    // Adds an entry as it is, for a manifest that is wrong on purpose.
    public SyntheticDepot AddRaw(ManifestFile entry)
    {
        _entries.Add(entry);
        return this;
    }

    public DepotManifestData Manifest() => new(DepotId, ManifestId, [.. _entries]) { HasCustomExecutable = HasCustomExecutable };

    public DepotVersion Version(uint appId = DefaultAppId) => new(appId, DepotId, ManifestId);

    // The content of a file that was added, by the name it was added with.
    public byte[] ContentOf(string name) => _fileContent[name];

    // The content of a chunk that this depot made, or null for one it does not know.
    public byte[]? ContentOf(ManifestChunk chunk) => _chunkContent.GetValueOrDefault(chunk.IdText);

    // Writes the files and folders under a root, with the separator of this system.
    public void WriteTo(string root)
    {
        foreach (var entry in _entries)
        {
            var path = Path.Combine(root, entry.Name.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
            if (entry.IsLink)
            {
                continue;
            }

            if (entry.IsDirectory)
            {
                Directory.CreateDirectory(path);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, _fileContent[entry.Name]);
            }
        }
    }

    [SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "A manifest names each chunk by the SHA-1 hash of its content; the test makes such an ID.")]
    public static ManifestChunk MakeChunk(byte[] content, ulong offset) =>
        new(SHA1.HashData(content), Adler32(content), offset, (uint)content.Length, (uint)content.Length);

    private static uint Adler32(byte[] data)
    {
        uint a = 1;
        uint b = 0;
        foreach (var value in data)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }

        return (b << 16) | a;
    }
}

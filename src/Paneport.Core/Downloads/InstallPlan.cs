// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Classification;
using Paneport.Core.Files;

namespace Paneport.Core.Downloads;

// What a download writes and where, made from manifests that come from outside (docs/design/
// library-and-downloads.md sections 8, 9 and 11). The same manifests always give the same plan, so
// a chunk is named by its index in the journal. Everything that could harm the disk is refused
// here, before a file is created: paths, the layout of the chunks of a file and chunk sizes.
internal sealed class InstallPlan
{
    // No manifest can make the writer or the verifier ask for a larger buffer. Steam's chunks have
    // about 1 MiB, so this is four times what real content needs.
    internal const int MaxChunkLength = 4 * 1024 * 1024;

    // What the servers may send for one chunk: the content, which may grow a little when it does not
    // compress, and the envelope of the encryption.
    internal const int MaxCompressedLength = MaxChunkLength + (64 * 1024);

    // The longest path that a file may have in bytes of UTF-8, the root of the title included. iOS
    // refuses a path of 1024 bytes, and this leaves room for a name that the system adds.
    internal const int MaxFullPathBytes = 1000;

    // Chunks that an update may copy from installed files are kept in a few places only.
    private const int MaxInstalledPlaces = 4;

    private readonly InstalledPlace[]?[]? _installedPlaces;
    private readonly PathTable? _installedTable;
    private readonly byte[] _fingerprint;

    private InstallPlan(
        IReadOnlyList<PlannedFile> files,
        IReadOnlyList<string> folders,
        IReadOnlyList<PlannedChunk> chunks,
        PlanDeletions deletions,
        int skippedLinks,
        int skippedUserFiles,
        long totalBytes,
        long installedBytes,
        byte[] fingerprint,
        InstalledPlace[]?[]? installedPlaces,
        PathTable? installedTable)
    {
        Files = files;
        Folders = folders;
        Chunks = chunks;
        Deletions = deletions;
        SkippedLinks = skippedLinks;
        SkippedUserFiles = skippedUserFiles;
        TotalBytes = totalBytes;
        InstalledBytes = installedBytes;
        _fingerprint = fingerprint;
        _installedPlaces = installedPlaces;
        _installedTable = installedTable;
    }

    // The files to write, in a fixed order.
    internal IReadOnlyList<PlannedFile> Files { get; }

    // Every folder of the manifests, also the empty ones, each after its parent.
    internal IReadOnlyList<string> Folders { get; }

    // The distinct chunks, in the order in which the files first need them.
    internal IReadOnlyList<PlannedChunk> Chunks { get; }

    // What an update removes; empty for an install.
    internal PlanDeletions Deletions { get; }

    // The number of links in the manifests, which are never created.
    internal int SkippedLinks { get; }

    // The number of the user's own configuration files that an update left alone.
    internal int SkippedUserFiles { get; }

    // The sizes of the plan's files added up.
    internal long TotalBytes { get; }

    // The sizes of all files of the manifests added up, also those that the plan does not write:
    // the size that the title takes on the disk once the plan is done.
    internal long InstalledBytes { get; }

    // SHA-256 over everything that the writer depends on. A journal belongs to one fingerprint.
    internal ReadOnlyMemory<byte> Fingerprint => _fingerprint;

    // Makes the plan, or throws DownloadRefusedException when the manifests must not be written.
    // rootBytes is the length in UTF-8 of the longer of the two roots that the files are created
    // under, the staging folder and the title's folder; a path that would pass the limit with it is
    // refused. A caller that writes nothing may pass 0.
    // A caller that only compares may pass uncovered: a file whose chunks do not cover it is then
    // put there by its path and planned without a chunk, so that it can be named, instead of the
    // manifests being refused.
    internal static InstallPlan Create(
        IReadOnlyList<DepotManifestData> manifests,
        InstalledFiles? installed,
        int rootBytes = 0,
        ICollection<string>? uncovered = null)
    {
        ArgumentNullException.ThrowIfNull(manifests);

        PathTable? oldTable = null;
        List<Resolved>? oldFiles = null;
        if (installed is not null)
        {
            oldTable = new PathTable(null);
            oldFiles = Resolve(installed.Manifests, oldTable, 0, out _);
            foreach (var old in oldFiles)
            {
                old.Size = ToSize(old.Source.Size);
                old.Chunks = SortedByOffset(old.Source.Chunks);
            }
        }

        // The new tree takes the spellings of the installed one, so that a file in another letter
        // case is replaced and not doubled.
        var table = new PathTable(oldTable);
        var files = Resolve(manifests, table, rootBytes, out var links);
        foreach (var file in files)
        {
            file.Size = ToSize(file.Source.Size);
            try
            {
                file.Chunks = CheckLayout(file.Source, file.Size);
            }
            catch (DownloadRefusedException) when (uncovered is not null)
            {
                uncovered.Add(file.Path);
                file.Chunks = [];
            }
        }

        long installedBytes = 0;
        foreach (var file in files)
        {
            if (file.Size > long.MaxValue - installedBytes)
            {
                throw new DownloadRefusedException(DownloadRefusal.TooLarge);
            }

            installedBytes += file.Size;
        }

        var skippedUserFiles = 0;
        var deletions = PlanDeletions.None;
        var included = files;
        Dictionary<string, long?>? sizes = null;
        if (installed is not null && oldFiles is not null && oldTable is not null)
        {
            sizes = new Dictionary<string, long?>(StringComparer.OrdinalIgnoreCase);
            var oldByPath = new Dictionary<string, Resolved>(oldFiles.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var old in oldFiles)
            {
                oldByPath[old.Path] = old;
            }

            included = [];
            foreach (var file in files)
            {
                var changed = !oldByPath.TryGetValue(file.Path, out var old) || !SameContent(old, file);
                var installedSize = SizeOf(installed, sizes, file.Path);
                if (file.Source.IsUserConfig && installedSize is not null)
                {
                    if (changed)
                    {
                        skippedUserFiles++;
                    }

                    continue;
                }

                // A file that both versions give alike stays as it is, also with another size: a game may have
                // written its progress over it.
                if (!changed && installedSize is not null
                    && (installedSize == file.Size || !MustBeAsSteamGaveIt(file.Path)))
                {
                    continue;
                }

                included.Add(file);
            }

            deletions = DeletionsOf(oldFiles, oldTable, table);
        }

        var (plannedFiles, chunkBuilders, ids) = Layout(included);
        long total = 0;
        foreach (var file in plannedFiles)
        {
            if (file.Size > long.MaxValue - total)
            {
                throw new DownloadRefusedException(DownloadRefusal.TooLarge);
            }

            total += file.Size;
        }

        var chunks = new PlannedChunk[chunkBuilders.Count];
        for (var i = 0; i < chunks.Length; i++)
        {
            chunks[i] = chunkBuilders[i].Build(i);
        }

        InstalledPlace[]?[]? installedPlaces = null;
        if (installed is not null && oldFiles is not null && sizes is not null)
        {
            installedPlaces = FindInstalledPlaces(installed, sizes, oldFiles, ids, chunks);
        }

        var fingerprint = Fingerprint256(table.Folders, plannedFiles, chunks);
        return new InstallPlan(plannedFiles, table.Folders, chunks, deletions, links, skippedUserFiles, total, installedBytes, fingerprint, installedPlaces, oldTable);
    }

    // True when a manifest of the installed version names a file at this path: what stands there is
    // Paneport's, whatever its bytes are now.
    internal bool IsInstalledFile(string path) => _installedTable?.Find(path) is { IsFile: true };

    // Where the old manifests put the same chunk in installed files that still have their size.
    internal IReadOnlyList<InstalledPlace> InstalledPlacesOf(PlannedChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        return _installedPlaces is not null && _installedPlaces[chunk.Index] is { } places ? places : [];
    }

    // By its name, a file of which a start without Steam asks that it is the one that Steam gave
    // (ProgramFilesCheck): with another size an update writes it again.
    internal static bool MustBeAsSteamGaveIt(string path) =>
        PlaceRules.IsProgramFile(PlaceRules.Key(path))
        || string.Equals(Path.GetFileName(path), FolderClassifier.AppIdFileName, StringComparison.OrdinalIgnoreCase);

    private static long? SizeOf(InstalledFiles installed, Dictionary<string, long?> cache, string path)
    {
        if (!cache.TryGetValue(path, out var size))
        {
            size = installed.SizeOf(path);
            cache[path] = size;
        }

        return size;
    }

    // Checks every path and lets a later depot's file replace an earlier one's. Links are counted.
    private static List<Resolved> Resolve(IReadOnlyList<DepotManifestData> manifests, PathTable table, int rootBytes, out int links)
    {
        var files = new List<Resolved>();
        links = 0;
        for (var depot = 0; depot < manifests.Count; depot++)
        {
            var manifest = manifests[depot] ?? throw new ArgumentException("A manifest is missing.", nameof(manifests));
            foreach (var entry in manifest.Files)
            {
                if (!InstallPath.TryParse(entry.Name, out var path))
                {
                    throw new DownloadRefusedException(DownloadRefusal.UnsafePath);
                }

                if (rootBytes > 0 && (long)rootBytes + 1 + Encoding.UTF8.GetByteCount(path) > MaxFullPathBytes)
                {
                    throw new DownloadRefusedException(DownloadRefusal.PathTooLong);
                }

                if (entry.IsLink)
                {
                    links++;
                }
                else if (entry.IsDirectory)
                {
                    table.AddFolder(path);
                }
                else
                {
                    var node = table.AddFile(path, out var existed);
                    var resolved = new Resolved(node.Canonical, entry, depot);
                    if (existed)
                    {
                        files[node.Slot] = resolved;
                    }
                    else
                    {
                        node.Slot = files.Count;
                        files.Add(resolved);
                    }
                }
            }
        }

        return files;
    }

    private static long ToSize(ulong size) =>
        size <= long.MaxValue ? (long)size : throw new DownloadRefusedException(DownloadRefusal.TooLarge);

    private static IReadOnlyList<ManifestChunk> SortedByOffset(IReadOnlyList<ManifestChunk> chunks)
    {
        var sorted = true;
        for (var i = 1; i < chunks.Count && sorted; i++)
        {
            sorted = chunks[i - 1].Offset <= chunks[i].Offset;
        }

        if (sorted)
        {
            return chunks;
        }

        var copy = new ManifestChunk[chunks.Count];
        for (var i = 0; i < copy.Length; i++)
        {
            copy[i] = chunks[i];
        }

        Array.Sort(copy, static (a, b) => a.Offset.CompareTo(b.Offset));
        return copy;
    }

    // The chunks of a file must cover it exactly: no gap, no overlap, nothing past its end.
    private static IReadOnlyList<ManifestChunk> CheckLayout(ManifestFile file, long size)
    {
        var chunks = SortedByOffset(file.Chunks);
        var total = (ulong)size;
        ulong expected = 0;
        foreach (var chunk in chunks)
        {
            var length = chunk.UncompressedLength;
            if (length > MaxChunkLength || chunk.CompressedLength > MaxCompressedLength)
            {
                throw new DownloadRefusedException(DownloadRefusal.ChunkTooLarge);
            }

            // expected never passes total, so the subtraction cannot wrap.
            if (length == 0 || chunk.CompressedLength == 0 || chunk.Offset != expected || length > total - expected)
            {
                throw new DownloadRefusedException(DownloadRefusal.BadChunkLayout);
            }

            expected += length;
        }

        return expected == total ? chunks : throw new DownloadRefusedException(DownloadRefusal.BadChunkLayout);
    }

    private static bool SameContent(Resolved old, Resolved current)
    {
        if (old.Size != current.Size || old.Chunks.Count != current.Chunks.Count)
        {
            return false;
        }

        for (var i = 0; i < old.Chunks.Count; i++)
        {
            var a = old.Chunks[i];
            var b = current.Chunks[i];
            if (a.Offset != b.Offset
                || a.UncompressedLength != b.UncompressedLength
                || !a.Id.AsSpan().SequenceEqual(b.Id))
            {
                return false;
            }
        }

        return true;
    }

    private static PlanDeletions DeletionsOf(List<Resolved> oldFiles, PathTable oldTable, PathTable table)
    {
        var files = new List<string>();
        foreach (var old in oldFiles)
        {
            if (!old.Source.IsUserConfig && table.Find(old.Path) is not { IsFile: true })
            {
                files.Add(old.Path);
            }
        }

        var folders = new List<string>();
        foreach (var folder in oldTable.Folders)
        {
            if (table.Find(folder) is not { IsFile: false })
            {
                folders.Add(folder);
            }
        }

        folders.Sort(static (a, b) =>
        {
            var depth = DepthOf(b).CompareTo(DepthOf(a));
            return depth != 0 ? depth : string.CompareOrdinal(a, b);
        });
        return new PlanDeletions(files, folders);
    }

    private static int DepthOf(string path) => path.AsSpan().Count('/');

    private static (List<PlannedFile> Files, List<ChunkBuilder> Chunks, Dictionary<IdKey, int> Ids) Layout(List<Resolved> included)
    {
        var plannedFiles = new List<PlannedFile>(included.Count);
        var builders = new List<ChunkBuilder>();
        var ids = new Dictionary<IdKey, int>();
        for (var fileIndex = 0; fileIndex < included.Count; fileIndex++)
        {
            var file = included[fileIndex];
            var pieces = new FilePiece[file.Chunks.Count];
            for (var j = 0; j < pieces.Length; j++)
            {
                var chunk = file.Chunks[j];
                var place = new ChunkPlace(fileIndex, (long)chunk.Offset);
                var key = new IdKey(chunk.Id);
                if (ids.TryGetValue(key, out var index))
                {
                    // A chunk is its content's hash, so the same ID with another length is a lie.
                    if (builders[index].Chunk.UncompressedLength != chunk.UncompressedLength)
                    {
                        throw new DownloadRefusedException(DownloadRefusal.BadChunkLayout);
                    }

                    builders[index].Add(place);
                }
                else
                {
                    index = builders.Count;
                    ids.Add(key, index);
                    builders.Add(new ChunkBuilder(file.DepotIndex, chunk, place));
                }

                pieces[j] = new FilePiece(index, (long)chunk.Offset, (int)chunk.UncompressedLength);
            }

            plannedFiles.Add(new PlannedFile(fileIndex, file.Path, file.Size, pieces));
        }

        return (plannedFiles, builders, ids);
    }

    private static InstalledPlace[]?[]? FindInstalledPlaces(
        InstalledFiles installed,
        Dictionary<string, long?> sizes,
        List<Resolved> oldFiles,
        Dictionary<IdKey, int> ids,
        PlannedChunk[] chunks)
    {
        if (chunks.Length == 0)
        {
            return null;
        }

        var found = new List<InstalledPlace>?[chunks.Length];
        foreach (var old in oldFiles)
        {
            if (SizeOf(installed, sizes, old.Path) != old.Size)
            {
                continue;
            }

            var size = (ulong)old.Size;
            foreach (var chunk in old.Chunks)
            {
                if (!ids.TryGetValue(new IdKey(chunk.Id), out var index)
                    || chunks[index].Chunk.UncompressedLength != chunk.UncompressedLength
                    || chunk.Offset > size
                    || chunk.UncompressedLength > size - chunk.Offset)
                {
                    continue;
                }

                var list = found[index] ??= [];
                if (list.Count < MaxInstalledPlaces)
                {
                    list.Add(new InstalledPlace(old.Path, (long)chunk.Offset));
                }
            }
        }

        var places = new InstalledPlace[]?[chunks.Length];
        for (var i = 0; i < places.Length; i++)
        {
            places[i] = found[i]?.ToArray();
        }

        return places;
    }

    private static byte[] Fingerprint256(IReadOnlyList<string> folders, List<PlannedFile> files, PlannedChunk[] chunks)
    {
        using var sink = new HashSink();
        sink.AddText("paneport-install-plan-1");
        sink.Add(folders.Count);
        foreach (var folder in folders)
        {
            sink.AddText(folder);
        }

        sink.Add(files.Count);
        foreach (var file in files)
        {
            sink.AddText(file.Path);
            sink.Add(file.Size);
            sink.Add(file.Pieces.Count);
            foreach (var piece in file.Pieces)
            {
                sink.Add(piece.ChunkIndex);
                sink.Add(piece.Offset);
                sink.Add(piece.Length);
            }
        }

        sink.Add(chunks.Length);
        foreach (var chunk in chunks)
        {
            sink.Add(chunk.DepotIndex);
            sink.Add(chunk.Chunk.Id);
            sink.Add(chunk.Length);
        }

        return sink.Finish();
    }

    // A file of a manifest after the paths were checked, and the chunks as the plan reads them.
    private sealed class Resolved(string path, ManifestFile source, int depotIndex)
    {
        internal string Path { get; } = path;

        internal ManifestFile Source { get; } = source;

        internal int DepotIndex { get; } = depotIndex;

        internal long Size { get; set; }

        internal IReadOnlyList<ManifestChunk> Chunks { get; set; } = source.Chunks;
    }

    private sealed class ChunkBuilder(int depotIndex, ManifestChunk chunk, ChunkPlace first)
    {
        private List<ChunkPlace>? _more;

        internal ManifestChunk Chunk { get; } = chunk;

        internal void Add(ChunkPlace place) => (_more ??= []).Add(place);

        internal PlannedChunk Build(int index)
        {
            var places = new ChunkPlace[1 + (_more?.Count ?? 0)];
            places[0] = first;
            _more?.CopyTo(places, 1);
            return new PlannedChunk(index, depotIndex, Chunk, places);
        }
    }

    // A chunk ID as a dictionary key. HashCode is seeded for each process, so that a manifest
    // cannot choose IDs that pile up in one bucket.
    private readonly struct IdKey(byte[] id) : IEquatable<IdKey>
    {
        private readonly byte[] _id = id;

        public bool Equals(IdKey other) => _id.AsSpan().SequenceEqual(other._id);

        public override bool Equals(object? obj) => obj is IdKey other && Equals(other);

        public override int GetHashCode()
        {
            var hash = default(HashCode);
            hash.AddBytes(_id);
            return hash.ToHashCode();
        }
    }

    private sealed class HashSink : IDisposable
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly byte[] _buffer = new byte[8192];
        private int _used;

        internal void Add(int value)
        {
            Reserve(sizeof(int));
            BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(_used), value);
            _used += sizeof(int);
        }

        internal void Add(long value)
        {
            Reserve(sizeof(long));
            BinaryPrimitives.WriteInt64LittleEndian(_buffer.AsSpan(_used), value);
            _used += sizeof(long);
        }

        internal void Add(ReadOnlySpan<byte> bytes)
        {
            Reserve(bytes.Length);
            bytes.CopyTo(_buffer.AsSpan(_used));
            _used += bytes.Length;
        }

        internal void AddText(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            Add(bytes.Length);
            if (bytes.Length > _buffer.Length)
            {
                Flush();
                _hash.AppendData(bytes);
            }
            else
            {
                Add(bytes);
            }
        }

        internal byte[] Finish()
        {
            Flush();
            return _hash.GetHashAndReset();
        }

        public void Dispose() => _hash.Dispose();

        private void Reserve(int length)
        {
            if (_used + length > _buffer.Length)
            {
                Flush();
            }
        }

        private void Flush()
        {
            _hash.AppendData(_buffer, 0, _used);
            _used = 0;
        }
    }
}

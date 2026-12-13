// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Downloads;

// Helpers of the download tests; not a test itself.
internal static class DownloadTestSupport
{
    public static InstallPlan PlanOf(params SyntheticDepot[] depots) =>
        InstallPlan.Create([.. depots.Select(static depot => depot.Manifest())], null);

    // The update plan against a tree that is on the disk under a root.
    public static InstallPlan UpdatePlan(string root, SyntheticDepot[] old, params SyntheticDepot[] current) =>
        InstallPlan.Create([.. current.Select(static depot => depot.Manifest())], InstalledAt(root, old));

    public static InstalledFiles InstalledAt(string root, params SyntheticDepot[] old) =>
        new([.. old.Select(static depot => depot.Manifest())], path =>
        {
            var file = new FileInfo(InstallPath.Combine(root, path));
            return file.Exists ? file.Length : null;
        });

    // The content of a chunk, from the first depot that knows it.
    public static byte[] ContentOf(PlannedChunk chunk, params SyntheticDepot[] depots) =>
        depots.Select(depot => depot.ContentOf(chunk.Chunk)).First(static content => content is not null)!;

    public static void WriteAll(StagedFiles staged, InstallPlan plan, params SyntheticDepot[] depots)
    {
        foreach (var chunk in plan.Chunks)
        {
            staged.WriteChunk(chunk.Index, ContentOf(chunk, depots));
        }
    }

    // Every file under a root, by relative path with '/', with its bytes, in a fixed order.
    public static SortedDictionary<string, byte[]> ReadTree(string root)
    {
        var result = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        if (!Directory.Exists(root))
        {
            return result;
        }

        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            result[Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')] = File.ReadAllBytes(path);
        }

        return result;
    }

    public static SortedSet<string> FoldersOf(string root) =>
        new(
            Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')),
            StringComparer.Ordinal);

    public static void AssertSameTree(SortedDictionary<string, byte[]> expected, SortedDictionary<string, byte[]> actual)
    {
        Xunit.Assert.Equal(expected.Keys, actual.Keys);
        foreach (var (path, bytes) in expected)
        {
            Xunit.Assert.True(bytes.AsSpan().SequenceEqual(actual[path]), "The content of " + path + " differs.");
        }
    }

    // A manifest file entry with a hand-made chunk list.
    public static ManifestFile RawFile(string name, ulong size, params ManifestChunk[] chunks) =>
        new(name, size, isDirectory: false, chunks);

    public static ManifestChunk RawChunk(ulong offset, uint length, byte idSeed = 1)
    {
        var id = new byte[ManifestChunk.IdLength];
        id[0] = idSeed;
        return new ManifestChunk(id, 0, offset, length, length);
    }

    public static InstallPlan PlanOfRaw(params ManifestFile[] files) =>
        InstallPlan.Create([new DepotManifestData(SyntheticDepot.DefaultDepotId, 1, files)], null);
}

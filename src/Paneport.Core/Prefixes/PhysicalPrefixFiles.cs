// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using Paneport.Core.Downloads;

namespace Paneport.Core.Prefixes;

/// <summary>The prefix files through System.IO, which behaves the same on iOS and on the workstation.</summary>
public sealed class PhysicalPrefixFiles : IPrefixFiles
{
    private const int CopyChunkBytes = 1024 * 1024;

    /// <inheritdoc />
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <inheritdoc />
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc />
    public IReadOnlyList<PrefixEntry> List(string root, bool isDeep = true)
    {
        var entries = new List<PrefixEntry>();
        Walk(new DirectoryInfo(root), string.Empty, isDeep, entries);
        entries.Sort((left, right) => string.CompareOrdinal(left.Path, right.Path));
        return entries;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> ListFolders(string path)
    {
        if (!Directory.Exists(path))
        {
            return [];
        }

        var names = new DirectoryInfo(path).EnumerateDirectories()
            .Where(folder => folder.LinkTarget is null)
            .Select(folder => folder.Name)
            .ToList();
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <inheritdoc />
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    /// <inheritdoc />
    public long CopyFile(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        // One chunk is a megabyte: a cancel waits for at most one read and one write of that size, a
        // fraction of a second on the slowest storage of a phone, and the calls are few enough that
        // they cost next to nothing against the copy itself. A file smaller than that is one chunk.
        var buffer = ArrayPool<byte>.Shared.Rent(CopyChunkBytes);
        var copied = 0L;
        var whole = false;
        try
        {
            using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int read;
                while ((read = input.Read(buffer, 0, CopyChunkBytes)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    copied += read;
                }

                // The rename that follows a copy is the commit, so the content must be on storage first.
                output.Flush(flushToDisk: true);
                whole = true;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            if (!whole)
            {
                // A part of a file must not stay under the destination's name, whatever stopped the copy.
                TryDelete(destinationPath);
            }
        }

        return copied;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What stays is in a staging folder that the caller deletes, and the first failure is the one to report.
        }
    }

    /// <inheritdoc />
    public void CloneFile(string sourcePath, string destinationPath)
    {
        File.Copy(sourcePath, destinationPath, overwrite: true);

        // Where the copy cloned, the flush finds little to write; where it copied the data, the
        // content must be on storage before the rename and the marker that make it count.
        try
        {
            using var output = new FileStream(destinationPath, FileMode.Open, FileAccess.Write, FileShare.None);
            output.Flush(flushToDisk: true);
        }
        catch (UnauthorizedAccessException)
        {
            // The copy keeps a read-only source's mode, and fsync works on a descriptor opened for reading.
            using var input = new FileStream(destinationPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            input.Flush(flushToDisk: true);
        }
    }

    /// <inheritdoc />
    public void CreateSymbolicLink(string path, string target) => File.CreateSymbolicLink(path, target);

    /// <inheritdoc />
    public byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

    /// <inheritdoc />
    public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes)
    {
        using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        output.Write(bytes);
        output.Flush(flushToDisk: true);
    }

    /// <inheritdoc />
    public void ReplaceFile(string sourcePath, string destinationPath) =>
        File.Move(sourcePath, destinationPath, overwrite: true);

    /// <inheritdoc />
    public void MoveDirectory(string sourcePath, string destinationPath) =>
        Directory.Move(sourcePath, destinationPath);

    /// <inheritdoc />
    public void DeleteFile(string path) => File.Delete(path);

    /// <inheritdoc />
    /// <remarks>
    /// A link goes as itself. .NET's own recursive delete fails on a junction of Windows.
    /// </remarks>
    public void DeleteDirectoryTree(string path) => SafeTree.DeleteTree(path);

    /// <inheritdoc />
    public bool DeleteDirectoryIfEmpty(string path)
    {
        try
        {
            Directory.Delete(path, recursive: false);
            return true;
        }
        catch (IOException)
        {
            return !Directory.Exists(path);
        }
    }

    private static void Walk(DirectoryInfo folder, string parent, bool isDeep, List<PrefixEntry> entries)
    {
        foreach (var info in folder.EnumerateFileSystemInfos())
        {
            var path = parent + info.Name;
            if (info.LinkTarget is { } target)
            {
                entries.Add(new PrefixEntry(path, PrefixEntryKind.Symlink, target));
            }
            else if (info is DirectoryInfo directory)
            {
                entries.Add(new PrefixEntry(path, PrefixEntryKind.Directory));
                if (isDeep)
                {
                    Walk(directory, path + "/", isDeep, entries);
                }
            }
            else
            {
                entries.Add(new PrefixEntry(path, PrefixEntryKind.File, Length: info is FileInfo file ? file.Length : 0));
            }
        }
    }
}

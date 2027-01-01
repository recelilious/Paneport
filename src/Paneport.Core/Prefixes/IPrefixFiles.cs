// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

/// <summary>
/// The file operations that the prefix installer and the save exporter need.
/// <see cref="PhysicalPrefixFiles"/> does them with System.IO on every platform; tests wrap it to
/// make a copy fail part way.
/// </summary>
/// <remarks>
/// Every call is synchronous, because the installer runs them on a worker thread. The exceptions
/// of an implementation can name a local path in their message, so callers log only their type.
/// </remarks>
public interface IPrefixFiles
{
    /// <summary>Checks whether a folder exists.</summary>
    /// <param name="path">The folder's full path.</param>
    /// <returns>True when the folder exists.</returns>
    bool DirectoryExists(string path);

    /// <summary>Checks whether a file exists.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>True when the file exists.</returns>
    bool FileExists(string path);

    /// <summary>Lists every entry below a folder, without following symbolic links.</summary>
    /// <param name="root">The folder's full path.</param>
    /// <param name="isDeep">True to list entries at any depth, false to list only those directly in the folder.</param>
    /// <returns>The entries, ordered by path, so that a folder comes before what it holds. A file's entry holds its size.</returns>
    IReadOnlyList<PrefixEntry> List(string root, bool isDeep = true);

    /// <summary>Lists the folders that lie directly in a folder, without the symbolic links.</summary>
    /// <param name="path">The folder's full path.</param>
    /// <returns>The folders' names, ordered ordinally; none when the folder does not exist.</returns>
    IReadOnlyList<string> ListFolders(string path);

    /// <summary>Creates a folder and the folders above it, if they do not exist yet.</summary>
    /// <param name="path">The folder's full path.</param>
    void CreateDirectory(string path);

    /// <summary>
    /// Copies a file's content to a new or existing file and flushes it to storage. It copies in chunks
    /// and checks the token between them, so that a cancel lands within one chunk, and a copy that
    /// stops leaves no file under the destination's name.
    /// </summary>
    /// <param name="sourcePath">The file to copy.</param>
    /// <param name="destinationPath">The file to write, in a folder that exists.</param>
    /// <param name="cancellationToken">Stops the copy between two chunks.</param>
    /// <returns>The number of bytes that were read from the source and written, which can differ from the size that a listing gave when the file changed since.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled before the copy was whole.</exception>
    long CopyFile(string sourcePath, string destinationPath, CancellationToken cancellationToken);

    /// <summary>
    /// Copies a file with the platform's own file copy, which on Apple platforms clones the file on
    /// APFS when it can, so that it takes no space of its own while the bundle and the destination
    /// share a volume. It replaces a file that exists and flushes the destination to storage, which
    /// costs little on a clone, and costs the write where the copy had to copy the data: the rename
    /// and the marker that make the file count come after it.
    /// </summary>
    /// <param name="sourcePath">The file to copy.</param>
    /// <param name="destinationPath">The file to write, in a folder that exists.</param>
    void CloneFile(string sourcePath, string destinationPath);

    /// <summary>Creates a symbolic link.</summary>
    /// <param name="path">The link's full path.</param>
    /// <param name="target">Where the link points.</param>
    void CreateSymbolicLink(string path, string target);

    /// <summary>Reads a whole file.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>The file's bytes.</returns>
    byte[] ReadAllBytes(string path);

    /// <summary>Writes a whole file, replacing one that exists, and flushes it to storage.</summary>
    /// <param name="path">The file's full path.</param>
    /// <param name="bytes">The content.</param>
    void WriteAllBytes(string path, ReadOnlySpan<byte> bytes);

    /// <summary>Moves a file over another in one step: a reader sees the old or the new file, never a part.</summary>
    /// <param name="sourcePath">The file to move, in the same folder as the destination.</param>
    /// <param name="destinationPath">The file to replace, which may not exist yet.</param>
    void ReplaceFile(string sourcePath, string destinationPath);

    /// <summary>Renames a folder in one step.</summary>
    /// <param name="sourcePath">The folder to rename.</param>
    /// <param name="destinationPath">The new path, in the same parent folder, which does not exist.</param>
    void MoveDirectory(string sourcePath, string destinationPath);

    /// <summary>Deletes a file or a symbolic link; one that does not exist is not an error.</summary>
    /// <param name="path">The full path.</param>
    void DeleteFile(string path);

    /// <summary>Deletes a folder with everything in it; one that does not exist is not an error.</summary>
    /// <param name="path">The folder's full path.</param>
    void DeleteDirectoryTree(string path);

    /// <summary>Deletes a folder only when it is empty.</summary>
    /// <param name="path">The folder's full path.</param>
    /// <returns>True when the folder is gone afterwards.</returns>
    bool DeleteDirectoryIfEmpty(string path);
}

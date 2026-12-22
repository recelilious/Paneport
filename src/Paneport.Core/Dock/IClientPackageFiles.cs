// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// The file operations that storing a package needs, with streams, which
/// <see cref="Storage.IFileSystem"/> does not offer. Exceptions can name a local path in their
/// message, so callers log only their type.
/// </summary>
public interface IClientPackageFiles
{
    /// <summary>Creates a folder and the folders above it, if they do not exist yet.</summary>
    /// <param name="path">The folder's full path.</param>
    void CreateDirectory(string path);

    /// <summary>Checks whether a file exists.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>True when the file exists.</returns>
    bool FileExists(string path);

    /// <summary>Opens a file for reading.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>The stream, which the caller disposes.</returns>
    Stream OpenRead(string path);

    /// <summary>Creates a file for writing, replacing one that exists.</summary>
    /// <param name="path">The file's full path.</param>
    /// <returns>The stream, which the caller disposes; its data is on storage once it is disposed.</returns>
    Stream Create(string path);

    /// <summary>Moves a file to a name that does not exist, in one step.</summary>
    /// <param name="sourcePath">The file to move.</param>
    /// <param name="destinationPath">The new name, in the same folder.</param>
    void Move(string sourcePath, string destinationPath);

    /// <summary>Deletes a file; a file that does not exist is not an error.</summary>
    /// <param name="path">The file's full path.</param>
    void Delete(string path);
}

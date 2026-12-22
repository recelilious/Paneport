// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// The file operations on the client folder and on the kept lists. None follows a link: a link shows
// as a link, and deleting one deletes the link itself. Tests wrap the physical ones to stop a run at
// any step.
internal interface IClientFolderFiles
{
    // What lies at a path, without following a link at its end.
    ClientFolderKind KindOf(string path);

    // What lies directly in a folder.
    IReadOnlyList<ClientFolderEntry> List(string folder);

    Stream OpenRead(string path);

    // Creates a file that must not exist yet; flushing the stream brings its content to storage.
    Stream CreateFile(string path);

    // Creates a folder and those above it that do not exist yet.
    void CreateFolder(string path);

    // Moves a file in one step, over one that exists, also over a read-only one.
    void MoveFile(string source, string destination);

    // Where a link leads, as it is stored, or null when the path is no link.
    string? LinkTargetOf(string path);

    // Deletes a file; one that does not exist is not an error.
    void DeleteFile(string path);

    // Deletes a link of the file system, to a file or to a folder, or one that Wine keeps as a file or
    // as a folder of its own.
    void DeleteLink(string path);

    // Deletes a folder that is empty.
    void DeleteFolder(string path);

    // Deletes a folder with everything in it. Links in it are deleted as links.
    void DeleteTree(string folder);
}

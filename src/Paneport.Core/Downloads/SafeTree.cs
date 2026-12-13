// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// File operations on a tree that may hold links. Deleting and writing must never leave the tree
// they were asked to work in, so none of these follows a link: a link is deleted as itself, and a
// path that runs through a link is not touched.
internal static class SafeTree
{
    // True for a symbolic link or a junction, to a file or to a folder.
    internal static bool IsLink(string path)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }

        if ((attributes & FileAttributes.ReparsePoint) == 0)
        {
            return false;
        }

        FileSystemInfo info = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(path) : new FileInfo(path);
        return info.LinkTarget is not null;
    }

    // True when a folder of the path, below the root, is a link. The last part counts only when
    // includeLast is set.
    internal static bool RunsThroughLink(string root, string path, bool includeLast)
    {
        var parts = path.Split('/');
        var current = root;
        for (var i = 0; i < parts.Length; i++)
        {
            if (i == parts.Length - 1 && !includeLast)
            {
                break;
            }

            current = Path.Combine(current, parts[i]);
            if (IsLink(current))
            {
                return true;
            }
        }

        return false;
    }

    // Deletes a file, also a read-only one. A link is deleted and not what it points to.
    internal static void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (UnauthorizedAccessException)
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
    }

    // Deletes a link without touching its target.
    internal static void DeleteLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.Directory) == 0)
        {
            DeleteFile(path);
            return;
        }

        try
        {
            Directory.Delete(path, recursive: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Some systems remove a link to a folder as a file.
            File.Delete(path);
        }
    }

    // Deletes a folder with everything in it. Links inside are deleted as links and never followed.
    internal static void DeleteTree(string path)
    {
        if (IsLink(path))
        {
            DeleteLink(path);
            return;
        }

        if (!Directory.Exists(path))
        {
            if (File.Exists(path))
            {
                DeleteFile(path);
            }

            return;
        }

        foreach (var entry in Directory.GetFileSystemEntries(path))
        {
            if (!IsLink(entry) && Directory.Exists(entry))
            {
                DeleteTree(entry);
            }
            else if (IsLink(entry))
            {
                DeleteLink(entry);
            }
            else
            {
                DeleteFile(entry);
            }
        }

        try
        {
            Directory.Delete(path, recursive: false);
        }
        catch (UnauthorizedAccessException)
        {
            File.SetAttributes(path, FileAttributes.Directory);
            Directory.Delete(path, recursive: false);
        }
    }
}

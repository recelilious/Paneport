// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Storage;

/// <summary>
/// Finds the folder that a free-space question can be asked about. The folders of the library and
/// of the downloads may not exist yet, and the system answers only for a path that does.
/// </summary>
public static class NearestFolder
{
    /// <summary>Gets the path itself when it is a folder, or else its nearest ancestor that is one.</summary>
    /// <param name="path">A full path.</param>
    /// <returns>The folder, or null when no ancestor exists.</returns>
    public static string? Of(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var current = path;
        while (!Directory.Exists(current))
        {
            current = Path.GetDirectoryName(current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(current))
            {
                return null;
            }
        }

        return current;
    }
}

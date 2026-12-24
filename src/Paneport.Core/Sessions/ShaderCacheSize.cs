// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>How much a title's shader cache folder held: a count and a size, never a file's name.</summary>
/// <param name="Files">How many files, at most <see cref="MaxFiles"/>.</param>
/// <param name="Bytes">The size of those files together.</param>
public readonly record struct ShaderCacheSize(int Files, long Bytes)
{
    /// <summary>The count stops here, since a session's start waits for it.</summary>
    public const int MaxFiles = 10_000;

    /// <summary>Counts the files of a folder and of the folders in it, without following links.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The count; zero for a folder that is not there, and null for one that cannot be read.</returns>
    public static ShaderCacheSize? Of(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        try
        {
            var root = new DirectoryInfo(folder);
            if (!root.Exists || root.LinkTarget is not null)
            {
                return new ShaderCacheSize(0, 0);
            }

            // A link is a reparse point, to a file or to a folder; a skipped folder is not entered.
            var options = new EnumerationOptions
            {
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false,
                RecurseSubdirectories = true,
            };
            var files = 0;
            var bytes = 0L;
            foreach (var file in root.EnumerateFiles("*", options).Take(MaxFiles))
            {
                files++;
                bytes += file.Length;
            }

            return new ShaderCacheSize(files, bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

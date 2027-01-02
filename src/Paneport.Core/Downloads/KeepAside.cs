// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Files;
using Paneport.Core.Logging;

namespace Paneport.Core.Downloads;

// Moves a file or a folder that Paneport did not put in a title's place out of the way, so that an
// install or an update never deletes what may be the user's (section 11). It goes to
// <root>/<n>/<its path below the title's folder>, where n is the first number from 1 that is free,
// so that each <root>/<n> is laid out like the title's folder and it can be told where a file was.
// It is one rename: the root is on the volume of the library, so nothing is copied. A link is moved
// as the link, never followed.
internal sealed class KeepAside(string root, string titleFolder, ILog? log)
{
    private const string LogSource = nameof(KeepAside);

    // Moves the title's folder, or something in it, and returns the new place. The folder itself
    // becomes <root>/<n>; a file or a link that stands where it should be keeps its name in there.
    internal string Move(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var relative = Path.GetRelativePath(titleFolder, Path.TrimEndingDirectorySeparator(path));
        if (relative == ".")
        {
            relative = Directory.Exists(path) && !SafeTree.IsLink(path)
                ? string.Empty
                : Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        }
        else if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("A path is not in the title's folder.", nameof(path));
        }

        Directory.CreateDirectory(root);
        for (var n = 1; ; n++)
        {
            var slot = Path.Combine(root, n.ToString(CultureInfo.InvariantCulture));
            if (Directory.Exists(slot) || File.Exists(slot))
            {
                continue;
            }

            // A stop after the folders are made and before the rename leaves a number that is
            // taken, which the next run skips.
            var destination = relative.Length == 0 ? slot : Path.Combine(slot, relative);
            if (relative.Length != 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            }

            if (Directory.Exists(path))
            {
                Directory.Move(path, destination);
            }
            else
            {
                File.Move(path, destination);
            }

            log?.Write(LogLevel.Information, LogSource, "A file or folder that the download did not write was moved aside.");
            return destination;
        }
    }
}

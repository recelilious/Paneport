// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Logging;

namespace Paneport.Core.Downloads;

// Moves a file or a folder that Paneport did not put in a title's place out of the way, so that an
// install or an update never deletes what may be the user's (section 11). It goes to
// <root>/<n>/<name>, where n is the first number from 1 that is free, by a rename: the root is on
// the volume of the library, so nothing is copied. A link is moved as the link, never followed.
internal sealed class KeepAside(string root, ILog? log)
{
    private const string LogSource = nameof(KeepAside);

    // Returns the new place of the file or folder.
    internal string Move(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        Directory.CreateDirectory(root);
        for (var n = 1; ; n++)
        {
            var slot = Path.Combine(root, n.ToString(CultureInfo.InvariantCulture));
            if (Directory.Exists(slot) || File.Exists(slot))
            {
                continue;
            }

            Directory.CreateDirectory(slot);
            var destination = Path.Combine(slot, name);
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

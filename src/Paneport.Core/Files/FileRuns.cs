// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;

namespace Paneport.Core.Files;

// The folder that holds one folder for each run. iOS never empties it, as it may empty the caches, so what a run
// moved aside is still there at the app's next start.
internal sealed class FileRuns(string container, string folder, IFileOps files, ILog log)
{
    // Makes the folder of a new run. The numbers say which of two runs came later.
    internal FileRun New()
    {
        if (SafeTree.RunsThroughLink(container, Path.GetRelativePath(container, folder).Replace(Path.DirectorySeparatorChar, '/'), includeLast: true))
        {
            throw new IOException("A link stands where the runs have their folders.");
        }

        var last = Directory.Exists(folder) ? Directory.GetDirectories(folder).Select(NumberOf).DefaultIfEmpty(0).Max() : 0;
        var run = RunAt(Path.Combine(folder, (last + 1).ToString("D8", CultureInfo.InvariantCulture)));
        files.CreateDirectory(run.Folder);
        return run;
    }

    // Brings every run that the system ended to an end, the latest first, by renames alone. It returns the runs
    // whose folders can go, and the Steam apps in whose folders something changed.
    internal (IReadOnlyList<FileRun> Over, IReadOnlyCollection<uint> Apps) Recover()
    {
        var over = new List<FileRun>();
        var apps = new HashSet<uint>();
        foreach (var path in Directory.GetDirectories(folder).OrderByDescending(NumberOf))
        {
            if (SafeTree.IsLink(path))
            {
                continue;
            }

            var run = RunAt(path);
            try
            {
                if (run.Recover(apps))
                {
                    over.Add(run);
                }
            }
            catch (Exception exception)
            {
                log.Write(LogLevel.Error, nameof(FileManager), $"Bringing an ended run to an end failed with {exception.GetType().Name}.");
            }
        }

        return (over, apps);
    }

    private static int NumberOf(string path) =>
        int.TryParse(Path.GetFileName(path), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;

    private FileRun RunAt(string path) => new(container, path, files, log);
}

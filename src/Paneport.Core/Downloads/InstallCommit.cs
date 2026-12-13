// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// The file part of the commit of an install and of an update (sections 10 and 11). Every step can
// be run again after a stop at any point: each works from what is on the disk and not from what
// it did before. Nothing follows a link, so that neither a deletion nor a write leaves the
// title's folder, also when a folder inside it is a symbolic link.
internal static class InstallCommit
{
    // Moves the finished tree to the title's folder in one step. A target that is the leftover of
    // an interrupted removal is deleted first; when the staged tree is gone and the target is
    // there, an earlier run did the move.
    internal static void MoveInstall(string stagedFiles, string target, bool targetIsLeftover)
    {
        ArgumentException.ThrowIfNullOrEmpty(stagedFiles);
        ArgumentException.ThrowIfNullOrEmpty(target);
        if (!Directory.Exists(stagedFiles))
        {
            if (Directory.Exists(target))
            {
                return;
            }

            throw new DirectoryNotFoundException("The downloaded files are missing.");
        }

        if (Directory.Exists(target) || File.Exists(target) || SafeTree.IsLink(target))
        {
            if (!targetIsLeftover)
            {
                throw new IOException("The folder of the title exists already.");
            }

            SafeTree.DeleteTree(target);
        }

        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(target));
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        Directory.Move(stagedFiles, target);
    }

    // Puts the changed files over the installed ones and removes what the new version no longer
    // has. The deletions go first, so that a path that changes from a file to a folder or back
    // finds its place free; then each staged file is moved, which leaves only what is still to do
    // in the staged folder; then the empty folders go and last the staged folder itself.
    internal static void ApplyUpdate(string stagedFiles, string target, PlanDeletions deletions)
    {
        ArgumentException.ThrowIfNullOrEmpty(stagedFiles);
        ArgumentException.ThrowIfNullOrEmpty(target);
        ArgumentNullException.ThrowIfNull(deletions);
        foreach (var path in deletions.Files)
        {
            DeleteInstalledFile(target, Checked(path));
        }

        if (Directory.Exists(stagedFiles) && !SafeTree.IsLink(stagedFiles))
        {
            Directory.CreateDirectory(target);
            MoveStaged(stagedFiles, target, string.Empty, []);
        }

        foreach (var path in deletions.Folders)
        {
            DeleteEmptyFolder(target, Checked(path));
        }

        SafeTree.DeleteTree(stagedFiles);
    }

    // Moves the manifests of a finished download to the folder of the installed ones and then
    // removes the old ones, so that a stop leaves a complete set at every moment.
    internal static void ReplaceManifests(DownloadFolder download, string installedFolder, IReadOnlyList<DepotVersion> depots)
    {
        ArgumentNullException.ThrowIfNull(download);
        ArgumentException.ThrowIfNullOrEmpty(installedFolder);
        ArgumentNullException.ThrowIfNull(depots);
        Directory.CreateDirectory(installedFolder);
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var depot in depots)
        {
            var name = DownloadFolder.ManifestNameOf(depot);
            keep.Add(name);
            var source = download.ManifestPathOf(depot);
            var destination = Path.Combine(installedFolder, name);
            if (File.Exists(source))
            {
                File.Move(source, destination, overwrite: true);
            }
            else if (!File.Exists(destination))
            {
                throw new FileNotFoundException("A manifest of the download is missing.");
            }
        }

        foreach (var path in Directory.GetFiles(installedFolder))
        {
            var name = Path.GetFileName(path);
            if (DownloadFolder.IsManifestName(name) && !keep.Contains(name))
            {
                SafeTree.DeleteFile(path);
            }
        }
    }

    private static string Checked(string path) =>
        InstallPath.TryParse(path, out var parsed) ? parsed : throw new ArgumentException("A path is not allowed.", nameof(path));

    private static void DeleteInstalledFile(string target, string relative)
    {
        if (SafeTree.RunsThroughLink(target, relative, includeLast: false))
        {
            return;
        }

        var path = InstallPath.Combine(target, relative);
        if (SafeTree.IsLink(path))
        {
            SafeTree.DeleteLink(path);
        }
        else if (File.Exists(path))
        {
            SafeTree.DeleteFile(path);
        }
    }

    private static void DeleteEmptyFolder(string target, string relative)
    {
        if (SafeTree.RunsThroughLink(target, relative, includeLast: true))
        {
            return;
        }

        var path = InstallPath.Combine(target, relative);
        if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
        {
            Directory.Delete(path);
        }
    }

    private static void MoveStaged(string staged, string target, string relative, HashSet<string> ready)
    {
        foreach (var entry in Directory.GetFileSystemEntries(staged))
        {
            var name = Path.GetFileName(entry);
            var entryRelative = relative.Length == 0 ? name : relative + "/" + name;
            if (SafeTree.IsLink(entry))
            {
                continue;
            }

            if (Directory.Exists(entry))
            {
                EnsureFolder(target, entryRelative, ready);
                MoveStaged(entry, target, entryRelative, ready);
            }
            else
            {
                if (relative.Length != 0)
                {
                    EnsureFolder(target, relative, ready);
                }

                MoveOver(entry, InstallPath.Combine(target, entryRelative));
            }
        }
    }

    // Makes sure that each folder of the path is a real folder. A link in the way is deleted as a
    // link, and a file in the way is deleted, because the new version has a folder there.
    private static void EnsureFolder(string target, string relative, HashSet<string> ready)
    {
        var current = target;
        foreach (var part in relative.Split('/'))
        {
            current = Path.Combine(current, part);
            if (ready.Contains(current))
            {
                continue;
            }

            if (SafeTree.IsLink(current))
            {
                SafeTree.DeleteLink(current);
                Directory.CreateDirectory(current);
            }
            else if (!Directory.Exists(current))
            {
                if (File.Exists(current))
                {
                    SafeTree.DeleteFile(current);
                }

                Directory.CreateDirectory(current);
            }

            ready.Add(current);
        }
    }

    private static void MoveOver(string source, string destination)
    {
        if (SafeTree.IsLink(destination))
        {
            SafeTree.DeleteLink(destination);
        }
        else if (Directory.Exists(destination))
        {
            // Only an empty folder gives way; one with files in it is the user's.
            Directory.Delete(destination);
        }
        else if (File.Exists(destination) && (File.GetAttributes(destination) & FileAttributes.ReadOnly) != 0)
        {
            File.SetAttributes(destination, FileAttributes.Normal);
        }

        File.Move(source, destination, overwrite: true);
    }
}

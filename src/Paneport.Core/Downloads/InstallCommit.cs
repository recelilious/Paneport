// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using Paneport.Core.Classification;
using Paneport.Core.Files;
using Paneport.Core.Launch;

namespace Paneport.Core.Downloads;

// The file part of the commit of an install and of an update (sections 10 and 11). Every step can
// be run again after a stop at any point: each works from what is on the disk and not from what
// it did before. Nothing follows a link, so that neither a deletion nor a write leaves the
// title's folder, also when a folder inside it is a symbolic link.
internal static class InstallCommit
{
    private const int CompareBytes = 128 * 1024;

    // Moves the finished tree to the title's folder in one step. A target that a removal marked is
    // the leftover of that removal and is deleted first; any other target was not put there by this
    // install, so it is moved aside and not deleted. When the staged tree is gone and the target is
    // there, an earlier run did the move.
    internal static void MoveInstall(string stagedFiles, string target, bool targetIsLeftover, KeepAside keep)
    {
        ArgumentException.ThrowIfNullOrEmpty(stagedFiles);
        ArgumentException.ThrowIfNullOrEmpty(target);
        ArgumentNullException.ThrowIfNull(keep);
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
            if (targetIsLeftover)
            {
                SafeTree.DeleteTree(target);
            }
            else
            {
                keep.Move(target);
            }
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
    // in the staged folder; then the empty folders go and last the staged folder itself. What the
    // old manifests do not name and that stands in the way of a new file or folder is moved aside.
    // isInstalled says whether they name a file; it is null when they cannot be read, and then
    // nothing tells a file of the user from one of Paneport's, so a new file replaces what is there.
    // isChanged says of a file that they name whether the player's progress or settings may be in it
    // (ChangedSince): it is then neither deleted nor overwritten.
    internal static void ApplyUpdate(
        string stagedFiles,
        string target,
        PlanDeletions deletions,
        Func<string, bool>? isInstalled,
        KeepAside keep,
        Func<string, bool>? isChanged = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(stagedFiles);
        ArgumentException.ThrowIfNullOrEmpty(target);
        ArgumentNullException.ThrowIfNull(deletions);
        ArgumentNullException.ThrowIfNull(keep);
        foreach (var path in deletions.Files)
        {
            DeleteInstalledFile(target, Checked(path), isChanged);
        }

        if (Directory.Exists(stagedFiles) && !SafeTree.IsLink(stagedFiles))
        {
            Directory.CreateDirectory(target);
            MoveStaged(stagedFiles, target, string.Empty, [], isInstalled, isChanged, keep);
        }

        foreach (var path in deletions.Folders)
        {
            DeleteEmptyFolder(target, Checked(path));
        }

        SafeTree.DeleteTree(stagedFiles);
    }

    // Of the files that the installed manifests name as small ones, those that no longer have the
    // content that those give: a game may have written its progress over one, and the file may have
    // grown to any size, which its length alone shows. A program file and steam_appid.txt never
    // count, since a start without Steam asks for Steam's own. A file that the manifests give as
    // larger, a link, one that cannot be read and manifests that give no plan count as unchanged.
    // The answer is of the file as it is when it is asked for.
    internal static Func<string, bool> ChangedSince(string target, IReadOnlyList<DepotManifestData> installed)
    {
        ArgumentException.ThrowIfNullOrEmpty(target);
        ArgumentNullException.ThrowIfNull(installed);
        var uncovered = new HashSet<string>(StringComparer.Ordinal);
        InstallPlan plan;
        try
        {
            plan = InstallPlan.Create(installed, null, uncovered: uncovered);
        }
        catch (DownloadRefusedException)
        {
            return static _ => false;
        }

        var files = new Dictionary<string, PlannedFile>(StringComparer.Ordinal);
        foreach (var file in plan.Files.Where(file => file.Size <= FileManager.SmallFileBytes && !uncovered.Contains(file.Path)))
        {
            files[PlaceRules.Key(file.Path)] = file;
        }

        var buffer = new byte[FileManager.SmallFileBytes];
        return relative =>
        {
            if (InstallPlan.MustBeAsSteamGaveIt(relative) || !files.TryGetValue(PlaceRules.Key(relative), out var file))
            {
                return false;
            }

            try
            {
                var bytes = 0L;
                return ProgramFilesCheck.CompareContent(target, relative, file, plan, buffer, ref bytes, CancellationToken.None)
                        == ProgramFilesVerdict.Changed
                    && !FolderClassifier.StartsAsProgram(InstallPath.Combine(target, relative));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        };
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

    // A changed file stays where it is and is the player's from then on, since no manifest names it
    // any more.
    private static void DeleteInstalledFile(string target, string relative, Func<string, bool>? isChanged)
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
        else if (File.Exists(path) && isChanged?.Invoke(relative) != true)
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

    private static void MoveStaged(
        string staged,
        string target,
        string relative,
        HashSet<string> ready,
        Func<string, bool>? isInstalled,
        Func<string, bool>? isChanged,
        KeepAside keep)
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
                EnsureFolder(target, entryRelative, ready, keep);
                MoveStaged(entry, target, entryRelative, ready, isInstalled, isChanged, keep);
            }
            else
            {
                if (relative.Length != 0)
                {
                    EnsureFolder(target, relative, ready, keep);
                }

                var destination = InstallPath.Combine(target, entryRelative);
                MoveOver(entry, destination, () => isInstalled?.Invoke(entryRelative) == false || isChanged?.Invoke(entryRelative) == true, keep);
            }
        }
    }

    // Makes sure that each folder of the path is a real folder. A link in the way is deleted as a
    // link. A file in the way is moved aside: the manifests that named it were applied by the
    // deletions before, so a file that is left is not Paneport's.
    private static void EnsureFolder(string target, string relative, HashSet<string> ready, KeepAside keep)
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
                    keep.Move(current);
                }

                Directory.CreateDirectory(current);
            }

            ready.Add(current);
        }
    }

    // Puts a staged file in its place. A folder that is there gives way when nothing is left in it
    // but empty folders, which are removed deepest first. One that still holds a file or a link is
    // moved aside with all that is in it, and so is a file that may be the player's (one that the
    // installed version did not have, or one that was changed since), unless it holds the same bytes
    // as the new one. This works from what is on the disk, so a run that stopped at any point of it
    // can run again: a file that was put in its place is no longer staged and is not looked at again.
    private static void MoveOver(string source, string destination, Func<bool> mayBeThePlayers, KeepAside keep)
    {
        if (SafeTree.IsLink(destination))
        {
            SafeTree.DeleteLink(destination);
        }
        else if (Directory.Exists(destination))
        {
            if (!DeleteEmptyTree(destination))
            {
                keep.Move(destination);
            }
        }
        else if (File.Exists(destination))
        {
            if (mayBeThePlayers() && !HaveSameBytes(source, destination))
            {
                keep.Move(destination);
            }
            else if ((File.GetAttributes(destination) & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(destination, FileAttributes.Normal);
            }
        }

        File.Move(source, destination, overwrite: true);
    }

    // The same content needs no second copy. A commit that failed half way and was then cancelled
    // leaves such files: new ones of the version that the next update brings again.
    private static bool HaveSameBytes(string left, string right)
    {
        using var a = new FileStream(left, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        using var b = new FileStream(right, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        if (a.Length != b.Length)
        {
            return false;
        }

        var first = ArrayPool<byte>.Shared.Rent(CompareBytes);
        var second = ArrayPool<byte>.Shared.Rent(CompareBytes);
        try
        {
            while (true)
            {
                var read = a.ReadAtLeast(first.AsSpan(0, CompareBytes), CompareBytes, throwOnEndOfStream: false);
                if (b.ReadAtLeast(second.AsSpan(0, CompareBytes), CompareBytes, throwOnEndOfStream: false) != read
                    || !first.AsSpan(0, read).SequenceEqual(second.AsSpan(0, read)))
                {
                    return false;
                }

                if (read < CompareBytes)
                {
                    return true;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(first);
            ArrayPool<byte>.Shared.Return(second);
        }
    }

    // Deletes the folder and the folders in it when no file and no link is in the tree. Returns
    // whether the folder is gone; otherwise the files stay where they are and so does every folder
    // on the way to them.
    private static bool DeleteEmptyTree(string folder)
    {
        foreach (var entry in Directory.GetFileSystemEntries(folder))
        {
            if (!SafeTree.IsLink(entry) && Directory.Exists(entry))
            {
                DeleteEmptyTree(entry);
            }
        }

        if (Directory.EnumerateFileSystemEntries(folder).Any())
        {
            return false;
        }

        Directory.Delete(folder);
        return true;
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Dock;

/// <summary>
/// Makes and removes the drive <c>L:</c> of a Dock session: <c>runtime/steam-library/</c> with a copy of
/// the title's app manifest and a link to its install folder, and the link <c>l:</c> in the prefix's
/// <c>dosdevices</c> (<c>docs/design/dock-host.md</c> section 4.2).
/// </summary>
/// <remarks>
/// It follows no link, as the cleanup of Valve's cached state does (section 1.5 there): a link is removed
/// as itself, and a prefix or a <c>dosdevices</c> that is a link is neither entered nor changed. No
/// Windows program runs while the app calls this, so nothing changes the prefix between a check and its
/// use. The log holds counts and exception types, never a path.
/// </remarks>
public sealed class DockLibraryDrive : IDockLibraryDrive
{
    // The drive's link in dosdevices. Wine takes a letter in lower case and a colon for a drive.
    internal const string LinkName = "l:";

    private const string DosDevices = "dosdevices";
    private const string FolderName = "steam-library";

    private readonly string _prefixesRoot;
    private readonly string _runtimeRoot;
    private readonly string _folder;
    private readonly LibraryFolders _library;
    private readonly string _linkName;
    private readonly Action<string, string> _createLink;
    private readonly ILog _log;

    /// <summary>Creates the drive's maker. Nothing is made on the disk.</summary>
    /// <param name="containerRoot">The app container's root folder.</param>
    /// <param name="log">The log. No path is written to it.</param>
    public DockLibraryDrive(string containerRoot, ILog log)
        : this(containerRoot, log, LinkName, static (link, target) => Directory.CreateSymbolicLink(link, target))
    {
    }

    // A test on Windows gives the drive's link another name, because no file name there can hold a colon,
    // and makes junctions, because a symbolic link needs a privilege.
    internal DockLibraryDrive(string containerRoot, ILog log, string linkName, Action<string, string> createLink)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerRoot);
        ArgumentNullException.ThrowIfNull(log);
        _prefixesRoot = StorageLayout.PathOf(containerRoot, StorageLayout.Prefixes);
        _runtimeRoot = StorageLayout.PathOf(containerRoot, StorageLayout.Runtime);
        _folder = Path.Combine(_runtimeRoot, FolderName);
        _library = new LibraryFolders(
            StorageLayout.PathOf(containerRoot, StorageLayout.Library), StorageLayout.PathOf(containerRoot, StorageLayout.Downloads));
        _linkName = linkName;
        _createLink = createLink;
        _log = log;
    }

    /// <inheritdoc />
    public void RemoveAll()
    {
        try
        {
            if (Directory.Exists(_prefixesRoot) && !SafeTree.IsLink(_prefixesRoot))
            {
                foreach (var prefix in Directory.GetDirectories(_prefixesRoot).Where(IsPrefixName))
                {
                    _ = RemoveLink(prefix);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Warn("Reading the prefixes for old library drives", exception);
        }

        _ = RemoveFolder();
    }

    /// <inheritdoc />
    public bool Remove(string prefixFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);

        // Without the link no program sees the folder, so a folder that stays does not stop a game.
        var removed = IsPrefix(prefixFolder) && RemoveLink(prefixFolder);
        _ = RemoveFolder();
        return removed;
    }

    /// <inheritdoc />
    public void Create(string prefixFolder, SteamInstall install)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);
        ArgumentNullException.ThrowIfNull(install);
        if (!IsPrefix(prefixFolder) || !Directory.Exists(prefixFolder))
        {
            throw new IOException("The folder is no prefix.");
        }

        if (!Remove(prefixFolder) || !RemoveFolder())
        {
            throw new IOException("An earlier library drive could not be removed.");
        }

        var name = Path.GetFileName(install.InstallFolder);
        if (!InstallPath.IsFolderName(name)
            || !SamePath(_library.InstallFolderOf(name), install.InstallFolder)
            || !Directory.Exists(install.InstallFolder)
            || SafeTree.IsLink(install.InstallFolder))
        {
            throw new IOException("The install folder is not one of the library.");
        }

        // The copy says that the title is whole, which the launch decision has made sure of, so that
        // Valve's client sees nothing to update.
        var source = _library.AppManifestOf(install.AppId);
        if (SafeTree.IsLink(source)
            || !AppManifestText.TryRead(File.ReadAllText(source), out var manifest)
            || manifest.AppId != install.AppId
            || manifest.UpdateNeeded
            || !string.Equals(manifest.InstallFolder, name, StringComparison.Ordinal))
        {
            throw new IOException("The app manifest does not describe this install.");
        }

        if (SafeTree.IsLink(_runtimeRoot))
        {
            throw new IOException("The runtime folder is a link.");
        }

        var session = new LibraryFolders(_folder, _folder);
        Directory.CreateDirectory(session.Common);
        File.Copy(source, session.AppManifestOf(install.AppId));
        _createLink(session.InstallFolderOf(name), install.InstallFolder);

        // Last, so that the drive never shows a folder that is not whole. The template prefix has no
        // dosdevices, which a session makes itself otherwise.
        var devices = Path.Combine(prefixFolder, DosDevices);
        Directory.CreateDirectory(devices);
        _createLink(Path.Combine(devices, _linkName), _folder);
    }

    private static bool SamePath(string one, string other) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // The names that the prefix installer allows, as in the cleanup of Valve's cached state.
    private static bool IsPrefixName(string path) =>
        Path.GetFileName(path) is { Length: > 0 } name && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private bool IsPrefix(string prefixFolder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(prefixFolder));
        return Path.GetDirectoryName(full) is { } parent && SamePath(parent, _prefixesRoot) && IsPrefixName(full);
    }

    // True when the prefix has no drive any more. A folder under the drive's name is not Paneport's and is
    // never deleted, so it counts as a drive that stays.
    private bool RemoveLink(string prefixFolder)
    {
        try
        {
            var devices = Path.Combine(prefixFolder, DosDevices);
            if (SafeTree.IsLink(prefixFolder) || SafeTree.IsLink(devices))
            {
                _log.Write(LogLevel.Warning, nameof(DockLibraryDrive), "A prefix or its drives folder is a link and was left alone.");
                return false;
            }

            var link = Path.Combine(devices, _linkName);
            if (SafeTree.IsLink(link))
            {
                SafeTree.DeleteLink(link);
            }
            else if (File.Exists(link))
            {
                SafeTree.DeleteFile(link);
            }
            else if (Directory.Exists(link))
            {
                _log.Write(LogLevel.Warning, nameof(DockLibraryDrive), "A folder has the name of the library drive and was left alone.");
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Warn("Removing a library drive", exception);
            return false;
        }
    }

    // SafeTree removes the link in the folder and never what it points to.
    private bool RemoveFolder()
    {
        try
        {
            if (SafeTree.IsLink(_runtimeRoot))
            {
                return false;
            }

            SafeTree.DeleteTree(_folder);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Warn("Removing the session's library folder", exception);
            return false;
        }
    }

    private void Warn(string what, Exception exception) =>
        _log.Write(LogLevel.Warning, nameof(DockLibraryDrive), $"{what} failed with {exception.GetType().Name}.");
}

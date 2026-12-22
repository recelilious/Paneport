// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Steam.Dock;

/// <summary>Where a <see cref="ValveCacheEntry"/> lies: what its folder is relative to.</summary>
public enum ValveCacheRoot
{
    /// <summary>The folder of Valve's client inside the prefix.</summary>
    ClientFolder,

    /// <summary>Each Wine user folder, <c>drive_c/users/&lt;name&gt;</c>.</summary>
    WineUserFolder,
}

/// <summary>
/// One entry of the table of Valve's cached login state (<c>docs/design/dock-host.md</c>, "Valve's
/// cached state"). A file enters the table only when a public source says that it can hold a
/// credential, a token or a secret derived from one.
/// </summary>
/// <param name="Name">The file's name, or the start of the names, ignoring case.</param>
/// <param name="NameIsPrefix">Whether <paramref name="Name"/> is the start of the names.</param>
/// <param name="Root">What <paramref name="Folder"/> is relative to.</param>
/// <param name="Folder">The folder of the file inside the root, with <c>/</c> between names, or empty.</param>
/// <param name="Holds">What the file may hold.</param>
public sealed record ValveCacheEntry(string Name, bool NameIsPrefix, ValveCacheRoot Root, string Folder, string Holds);

/// <summary>
/// Deletes the login state that Valve's client may cache inside a Wine prefix (C-0007 section 3). It
/// holds the table of that state and the place of the client's folder, and it is the one place that
/// knows both.
/// </summary>
/// <remarks>
/// <para>
/// Only the files of <see cref="Entries"/> are deleted. Nothing under <c>userdata/</c> or
/// <c>steamapps/</c> is, and no file that the table does not name. A file is deleted only when it is a
/// regular file. A symbolic link or another reparse point at any step of the way from the prefix
/// folder down is not followed: a linked folder or file is skipped, and a folder is never deleted.
/// Names are matched ignoring case, because Wine keeps the case that a program wrote.
/// </para>
/// <para>
/// A call never throws. A file that cannot be deleted is counted and the rest goes on. The log holds
/// counts and exception types only, never a path or a file name: a Wine user folder's name can be a
/// person's name. The sign-out step can run while a Dock session runs, since S8.2.6 lets the user sign
/// out then: a file that the client holds open counts as failed, and the cleanups at the end of the
/// session and at the next launch cover the gap. The check of a link and the deletion are two steps, as
/// in the save export; the prefix is Paneport's own folder, so that only Valve's client could put a link
/// there in between.
/// </para>
/// </remarks>
public sealed class ValveClientCache : IValveClientCacheCleaner
{
    /// <summary>
    /// The client's folder inside a prefix, with <c>/</c> between names: where the app unpacks the client
    /// (<c>docs/design/dock-host.md</c> section 4.2).
    /// </summary>
    public const string DefaultClientFolder = "drive_c/Program Files (x86)/Steam";

    private const string UsersFolder = "drive_c/users";
    private const string AnyName = "*";
    private const string LogSource = nameof(ValveClientCache);

    private static readonly string[] s_neverEntered = ["userdata", "steamapps"];

    private readonly string _prefixesRoot;
    private readonly string[] _clientFolder;
    private readonly ILog _log;
    private readonly Lock _lock = new();

    /// <summary>Creates the cleaner.</summary>
    /// <param name="prefixesRoot">The folder that holds the prefixes (C-0004 section 4).</param>
    /// <param name="log">The log. No path or file name is written to it.</param>
    /// <param name="clientFolder">
    /// The folder of Valve's client inside a prefix, relative, with <c>/</c> between names; by default
    /// <see cref="DefaultClientFolder"/>.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The client folder is empty, is not relative, goes up with <c>..</c>, or names
    /// <c>userdata</c> or <c>steamapps</c>.
    /// </exception>
    public ValveClientCache(string prefixesRoot, ILog log, string clientFolder = DefaultClientFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixesRoot);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientFolder);
        _prefixesRoot = prefixesRoot;
        _log = log;
        _clientFolder = clientFolder.Split('/');
        foreach (var name in _clientFolder)
        {
            if (name.Length == 0 || name is "." or ".." || name.AsSpan().IndexOfAny('\\', ':') >= 0
                || s_neverEntered.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The client folder must be a relative path of plain names.", nameof(clientFolder));
            }
        }
    }

    /// <summary>
    /// Gets the table of Valve's cached login state. Unconfirmed until the L8 device run
    /// (<c>docs/design/dock-host.md</c>), and so is the Windows location of <c>local.vdf</c> under
    /// the user folder.
    /// </summary>
    public static IReadOnlyList<ValveCacheEntry> Entries { get; } =
    [
        new("ssfn", true, ValveCacheRoot.ClientFolder, string.Empty, "Steam Guard files, with which a logon skips Steam Guard"),
        new("config.vdf", false, ValveCacheRoot.ClientFolder, "config", "may hold a ConnectCache field, with which the account logs on without a prompt"),
        new("loginusers.vdf", false, ValveCacheRoot.ClientFolder, "config", "remembered accounts and their automatic logon flags"),
        new("local.vdf", false, ValveCacheRoot.ClientFolder, string.Empty, "ConnectCache, encrypted session data"),
        new("local.vdf", false, ValveCacheRoot.WineUserFolder, "AppData/Local/Steam", "ConnectCache, encrypted session data"),
    ];

    /// <inheritdoc />
    public ValveCacheCleanResult CleanAllPrefixes()
    {
        var result = ValveCacheCleanResult.None;
        var prefixes = 0;
        lock (_lock)
        {
            var skipped = 0;
            var failed = 0;
            foreach (var prefix in Folders(_prefixesRoot, AnyName, ref skipped, ref failed).Where(IsPrefixFolder))
            {
                prefixes++;
                result = result.Plus(CleanFolder(prefix));
            }

            result = result.Plus(new ValveCacheCleanResult(0, skipped, failed));
        }

        Report($"in all prefixes (prefixes {prefixes})", result);
        return result;
    }

    /// <summary>
    /// Registers the cleanup of every prefix as a sign-out step of the library, which runs it before the
    /// saved sign-in is deleted (C-0007 section 3).
    /// </summary>
    /// <param name="library">The library whose sign-out runs the step.</param>
    public void RegisterSignOutStep(ISteamLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        library.AddSignOutStep(
            token =>
            {
                _ = CleanAllPrefixes();
                return Task.CompletedTask;
            });
    }

    /// <inheritdoc />
    public ValveCacheCleanResult CleanPrefix(string prefixFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);
        if (!IsPrefixOfThisCache(prefixFolder))
        {
            _log.Write(LogLevel.Warning, LogSource, "A folder that is no prefix under the prefixes folder was left alone.");
            return new ValveCacheCleanResult(0, 1, 0);
        }

        ValveCacheCleanResult result;
        lock (_lock)
        {
            result = CleanFolder(prefixFolder);
        }

        Report("in one prefix", result);
        return result;
    }

    // The argument of CleanPrefix is trusted no further than the folder listing is: its parent must be the
    // prefixes folder and its name must be a prefix's.
    private bool IsPrefixOfThisCache(string prefixFolder)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(prefixFolder));
        var parent = Path.GetDirectoryName(full);
        return parent is not null
            && string.Equals(parent, Path.TrimEndingDirectorySeparator(Path.GetFullPath(_prefixesRoot)), comparison)
            && IsPrefixFolder(full);
    }

    // A prefix's folder name is made of the characters that the prefix installer allows, which leaves out a
    // staging folder of an install that runs or was cut short, and a folder that Paneport did not make.
    private static bool IsPrefixFolder(string path) =>
        Path.GetFileName(path) is { Length: > 0 } name && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private void Report(string where, ValveCacheCleanResult result) =>
        _log.Write(
            result.Failed > 0 ? LogLevel.Warning : LogLevel.Information,
            LogSource,
            $"Cleaned Valve's cached login state {where} (deleted {result.Deleted}, skipped {result.Skipped}, failed {result.Failed}).");

    // Cleans one prefix folder that is not a link.
    private ValveCacheCleanResult CleanFolder(string prefix)
    {
        var skipped = 0;
        var failed = 0;
        var deleted = 0;
        try
        {
            if (!Directory.Exists(prefix))
            {
                return ValveCacheCleanResult.None;
            }

            if (IsLink(prefix))
            {
                return new ValveCacheCleanResult(0, 1, 0);
            }

            var clients = Descend([prefix], _clientFolder, ref skipped, ref failed);
            var users = Descend([prefix], UsersFolder.Split('/').Append(AnyName).ToArray(), ref skipped, ref failed);
            foreach (var entry in Entries)
            {
                var roots = entry.Root == ValveCacheRoot.ClientFolder ? clients : users;
                var folders = entry.Folder.Length == 0 ? roots : Descend(roots, entry.Folder.Split('/'), ref skipped, ref failed);
                foreach (var folder in folders)
                {
                    DeleteMatches(folder, entry, ref deleted, ref skipped, ref failed);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading a prefix failed with {exception.GetType().Name}.");
            failed++;
        }

        return new ValveCacheCleanResult(deleted, skipped, failed);
    }

    // The folders that the names lead to, from each start folder. A name that is a link is not entered
    // and counts as skipped; a name that is not a folder leads nowhere. AnyName matches every folder.
    private static List<string> Descend(IEnumerable<string> starts, string[] names, ref int skipped, ref int failed)
    {
        var current = starts.ToList();
        foreach (var name in names)
        {
            var next = new List<string>();
            foreach (var folder in current)
            {
                next.AddRange(Folders(folder, name, ref skipped, ref failed));
            }

            current = next;
        }

        return current;
    }

    // The folders directly in a folder that have a name, or any name; not the links.
    private static List<string> Folders(string folder, string name, ref int skipped, ref int failed)
    {
        var found = new List<string>();
        try
        {
            foreach (var path in Directory.GetFileSystemEntries(folder))
            {
                if (name != AnyName && !string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!TryGetAttributes(path, out var attributes))
                {
                    failed++;
                    continue;
                }

                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    skipped++;
                }
                else if ((attributes & FileAttributes.Directory) != 0)
                {
                    found.Add(path);
                }
            }
        }
        catch (DirectoryNotFoundException)
        {
            // A folder that is not there holds nothing.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            failed++;
        }

        return found;
    }

    // Deletes the files of one folder that the entry names. A name that is a link or a folder stays.
    private void DeleteMatches(string folder, ValveCacheEntry entry, ref int deleted, ref int skipped, ref int failed)
    {
        try
        {
            foreach (var path in Directory.GetFileSystemEntries(folder))
            {
                var name = Path.GetFileName(path);
                var matches = entry.NameIsPrefix
                    ? name.StartsWith(entry.Name, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase);
                if (!matches)
                {
                    continue;
                }

                if (!TryGetAttributes(path, out var attributes))
                {
                    failed++;
                    continue;
                }

                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    File.Delete(path);
                    deleted++;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failed++;
                    _log.Write(LogLevel.Warning, LogSource, $"Deleting a cached login file failed with {exception.GetType().Name}.");
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            failed++;
            _log.Write(LogLevel.Warning, LogSource, $"Reading a folder of cached login files failed with {exception.GetType().Name}.");
        }
    }

    // An entry that vanished since the listing, or that cannot be read, counts as failed for itself and
    // does not end the walk of its folder.
    private static bool TryGetAttributes(string path, out FileAttributes attributes)
    {
        try
        {
            attributes = File.GetAttributes(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            attributes = 0;
            return false;
        }
    }

    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}

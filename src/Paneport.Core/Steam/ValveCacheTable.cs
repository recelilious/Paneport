// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// The table of Valve's cached login state (<c>docs/design/dock-host.md</c> section 1.2), in the one
/// place that holds it. The cleanup deletes what it names (C-0007 section 3), and the list of a prefix's
/// files marks it.
/// </summary>
public static class ValveCacheTable
{
    /// <summary>
    /// Gets the entries. Unconfirmed until the L8 device run, and so is the Windows location of
    /// <c>local.vdf</c> under the user folder.
    /// </summary>
    public static IReadOnlyList<ValveCacheEntry> Entries { get; } =
    [
        new("ssfn", true, ValveCacheRoot.ClientFolder, string.Empty, "Steam Guard files, with which a logon skips Steam Guard"),
        new("config.vdf", false, ValveCacheRoot.ClientFolder, "config", "may hold a ConnectCache field, with which the account logs on without a prompt"),
        new("loginusers.vdf", false, ValveCacheRoot.ClientFolder, "config", "remembered accounts and their automatic logon flags"),
        new("local.vdf", false, ValveCacheRoot.ClientFolder, string.Empty, "ConnectCache, encrypted session data"),
        new("local.vdf", false, ValveCacheRoot.WineUserFolder, "AppData/Local/Steam", "ConnectCache, encrypted session data"),
    ];

    /// <summary>
    /// Gets the data folders of Valve's client below a Wine user folder. They can hold more that signs in
    /// than the files above, such as the cookies of the client's browser, so a copy of a user folder
    /// leaves them out.
    /// </summary>
    public static IReadOnlyList<string> UserDataFolders { get; } =
        ["AppData/Local/Steam", "AppData/LocalLow/Steam", "AppData/Roaming/Steam"];

    /// <summary>
    /// Returns whether a path is one of <see cref="UserDataFolders"/> or lies in one, in whatever case, as
    /// Windows reads names.
    /// </summary>
    /// <param name="path">A path below a Wine user folder, with '/' between its names.</param>
    public static bool IsUserData(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return UserDataFolders.Any(folder =>
            path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            && (path.Length == folder.Length || path[folder.Length] == '/'));
    }
}

// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Files;

// What an export of the saves leaves in a title's folder for its name alone (docs/design/save-export.md
// section 9.2): logs, caches and the files of Valve's client. This is the one place for those names. A
// path is given as the keys of its names (PlaceRules.Key), so case does not matter.
internal static class WrittenRules
{
    // A folder that holds the program and one of the libraries is Valve's client. It keeps sign-ins and the
    // account's number in many files, and the games that it installed in one folder.
    private static readonly string s_clientProgram = PlaceRules.Key("steam.exe");
    private static readonly string[] s_clientLibraries =
        [PlaceRules.Key("steamclient.dll"), PlaceRules.Key("steamclient64.dll")];
    private static readonly string[] s_wayToClientGames = Keys("steamapps/common");

    // Ren'Py keeps compiled code in game/cache, beside its folder renpy. Other games may keep saves there.
    private static readonly string[] s_renPyCache = Keys("game/cache");
    private static readonly string s_renPy = PlaceRules.Key("renpy");

    // Folders that stay out as a whole. One with a slash is two names that stand in a row. The data
    // folders of Valve's client below a user folder are among them.
    private static readonly string[][] s_folders =
    [
        .. new[]
        {
            "Crashes", "Crashpad", "GPUCache", "Code Cache", "DawnCache", "GrShaderCache", "ShaderCache",
            "shader_cache", "com.unity.addressables", "Service Worker/CacheStorage",
        }
            .Concat(ValveCacheTable.UserDataFolders)
            .Select(Keys),
    ];

    private static readonly HashSet<string> s_names = new(
        new[] { "log.txt", "traceback.txt", "errors.txt", "output_log.txt", "steam_autocloud.vdf" }
            .Select(PlaceRules.Key),
        StringComparer.Ordinal);

    private static readonly string[] s_endings =
        [.. new[] { ".log", ".dmp", ".upipelinecache" }.Select(PlaceRules.Key)];

    // Whether a folder that holds files of these keys is Valve's client, of which nothing is taken.
    internal static bool IsValveClient(IReadOnlyCollection<string> files) =>
        files.Contains(s_clientProgram) && s_clientLibraries.Any(files.Contains);

    // The folders that lead from the client's own folder to its games, into which the walk still goes. The
    // client keeps files of its own beside them too, among them some with the account's number.
    internal static string[] WayToClientGames => s_wayToClientGames;

    // Whether a folder with this key makes the folder game beside it one of Ren'Py.
    internal static bool IsRenPyFolder(string name) => name == s_renPy;

    // Whether a folder with this path stays out with everything in it, wherever the names stand.
    // besideRenPy says of the folder above it that a folder of Ren'Py stands beside that one.
    internal static bool IsFolderOut(IReadOnlyList<string> path, bool besideRenPy) =>
        s_folders.Any(names => EndsWith(path, path.Count, names))
        || (besideRenPy && EndsWith(path, path.Count, s_renPyCache));

    // Whether a file with this path stays out. The folders above it are asked about on their own. One that may
    // have lost the folder above it stays out by its name alone where Valve's client keeps it in a folder.
    internal static bool IsFileOut(IReadOnlyList<string> path, bool mayLackFolder = false)
    {
        var name = path[^1];
        return s_names.Contains(name)
            || s_endings.Any(ending => name.EndsWith(ending, StringComparison.Ordinal))
            || ValveCacheTable.Entries.Any(entry => entry.NameMatches(name)
                && (entry.Folder.Length == 0 || mayLackFolder || EndsWith(path, path.Count - 1, Keys(entry.Folder))));
    }

    private static string[] Keys(string path) => [.. path.Split('/').Select(PlaceRules.Key)];

    // Whether the first count names of a path end in these names.
    private static bool EndsWith(IReadOnlyList<string> path, int count, string[] names)
    {
        if (count < names.Length)
        {
            return false;
        }

        for (var i = 0; i < names.Length; i++)
        {
            if (path[count - names.Length + i] != names[i])
            {
                return false;
            }
        }

        return true;
    }
}

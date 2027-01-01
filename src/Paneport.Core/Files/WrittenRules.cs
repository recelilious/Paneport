// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Files;

// What an export of the saves leaves in a title's folder for its name alone (docs/design/save-export.md
// section 9.2): logs, caches and the files of Valve's client. This is the one place for those names. A
// path is given as the keys of its names (PlaceRules.Key), so case does not matter.
internal static class WrittenRules
{
    // Folders that stay out as a whole. One with a slash is two names that stand in a row. The data
    // folders of Valve's client below a user folder are among them.
    private static readonly string[][] s_folders =
    [
        .. new[]
        {
            "Crashes", "Crashpad", "GPUCache", "Code Cache", "DawnCache", "GrShaderCache", "ShaderCache",
            "shader_cache", "com.unity.addressables", "Service Worker/CacheStorage", "game/cache",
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

    // Whether a folder with this path stays out with everything in it, wherever the names stand.
    internal static bool IsFolderOut(IReadOnlyList<string> path) =>
        s_folders.Any(names => EndsWith(path, path.Count, names));

    // Whether a file with this path stays out. The folders above it are asked about on their own.
    internal static bool IsFileOut(IReadOnlyList<string> path)
    {
        var name = path[^1];
        return s_names.Contains(name)
            || s_endings.Any(ending => name.EndsWith(ending, StringComparison.Ordinal))
            || ValveCacheTable.Entries.Any(entry => entry.NameMatches(name)
                && (entry.Folder.Length == 0 || EndsWith(path, path.Count - 1, Keys(entry.Folder))));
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

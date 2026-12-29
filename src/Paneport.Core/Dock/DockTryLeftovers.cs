// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;

namespace Paneport.Core.Dock;

// Names the files that Valve's library left in the client folder, relative to that folder. The walk and
// the masking are those of the lists of a prefix (PrefixFileLister, PrefixNameMask), with the names that the
// app knows, such as the device's.
internal static class DockTryLeftovers
{
    internal const int MaxNames = 300;

    // Where Valve's client keeps what belongs to an account, whether or not a package brought a file there.
    private static readonly string[] s_accountFolders = ["appcache", "userdata", "steamapps", "config", "logs", "depotcache"];

    // After a round with an account, a folder that the packages did not bring is named and nothing
    // of what is in it, not even how much: the files of a sign-in carry the account's number, and
    // their number says how many games it has. The same holds for the folders above.
    public static IReadOnlyList<string> Find(
        string clientFolder, IEnumerable<string> unpacked, PersonalDataRedactor redactor, PrefixKnownNames names,
        bool hidesNewFolders = false)
    {
        var known = unpacked.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new PrefixFileLister(TimeProvider.System).List(clientFolder, CancellationToken.None);
        var mask = new PrefixNameMask([list], redactor, names);
        var left = list.Files.Where(file => !known.Contains(file.Path));
        List<string> shown = [];
        if (hidesNewFolders)
        {
            var brought = known.SelectMany(Folders)
                .Where(folder => !s_accountFolders.Contains(folder.Split('/')[0], StringComparer.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool isBrought(string path) => Parent(path) is var parent && (parent.Length == 0 || brought.Contains(parent));
            shown.AddRange(list.Folders
                .Where(folder => !brought.Contains(folder) && isBrought(folder))
                .Select(folder => mask.Mask(folder, isLink: true) + "/: present")
                .Order(StringComparer.Ordinal));
            left = left.Where(file => isBrought(file.Path));
        }

        string[] files = [.. left.Select(mask.Mask)];
        shown.AddRange(files.Take(MaxNames));
        if (files.Length > MaxNames)
        {
            shown.Add($"and {files.Length - MaxNames} more");
        }

        if (list.State != PrefixFolderState.Missing && !list.IsWhole)
        {
            shown.Add("and files that could not be listed");
        }

        return shown;
    }

    private static string Parent(string path) => path.LastIndexOf('/') is var at and >= 0 ? path[..at] : string.Empty;

    // Every folder above a file.
    private static IEnumerable<string> Folders(string file)
    {
        for (var folder = Parent(file); folder.Length > 0; folder = Parent(folder))
        {
            yield return folder;
        }
    }
}

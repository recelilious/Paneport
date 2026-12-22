// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;

namespace Paneport.Core.Dock;

// Names the files that Valve's library left in the client folder, relative to that folder. The walk and
// the masking are those of the lists of a prefix (PrefixFileLister, PrefixNameMask).
internal static class DockTryLeftovers
{
    internal const int MaxNames = 300;

    public static IReadOnlyList<string> Find(string clientFolder, IEnumerable<string> unpacked)
    {
        var known = unpacked.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new PrefixFileLister(TimeProvider.System).List(clientFolder, CancellationToken.None);
        var mask = new PrefixNameMask([list], new PersonalDataRedactor([]), PrefixKnownNames.None);
        string[] names = [.. list.Files.Where(file => !known.Contains(file.Path)).Select(mask.Mask)];
        List<string> shown = [.. names.Take(MaxNames)];
        if (names.Length > MaxNames)
        {
            shown.Add($"and {names.Length - MaxNames} more");
        }

        if (list.State != PrefixFolderState.Missing && !list.IsWhole)
        {
            shown.Add("and files that could not be listed");
        }

        return shown;
    }
}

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

    public static IReadOnlyList<string> Find(
        string clientFolder, IEnumerable<string> unpacked, PersonalDataRedactor redactor, PrefixKnownNames names)
    {
        var known = unpacked.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new PrefixFileLister(TimeProvider.System).List(clientFolder, CancellationToken.None);
        var mask = new PrefixNameMask([list], redactor, names);
        string[] files = [.. list.Files.Where(file => !known.Contains(file.Path)).Select(mask.Mask)];
        List<string> shown = [.. files.Take(MaxNames)];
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
}

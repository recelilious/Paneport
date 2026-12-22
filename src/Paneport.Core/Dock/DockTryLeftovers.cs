// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.RegularExpressions;
using Paneport.Core.Sessions;

namespace Paneport.Core.Dock;

// Names the files that Valve's library left in the client folder, relative to that folder and without
// what could name an account or a machine: the digits of an ssfn file's name, the folder names below
// userdata, and whatever the redactor knows. It follows no link and opens no file.
internal static partial class DockTryLeftovers
{
    internal const int MaxNames = 300;

    private const string UserData = "userdata";
    private static readonly PersonalDataRedactor s_redactor = new([]);

    public static IReadOnlyList<string> Find(string clientFolder, IEnumerable<string> unpacked)
    {
        var known = unpacked.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> found = [];
        if (Directory.Exists(clientFolder))
        {
            Collect(new DirectoryInfo(clientFolder), string.Empty, known, found);
        }

        // Two files can get the same name here.
        string[] names = [.. found.Select(Mask)
            .GroupBy(name => name, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.Count() == 1 ? group.Key : $"{group.Key} ({group.Count()} files)")];
        return names.Length <= MaxNames ? names : [.. names[..MaxNames], $"and {names.Length - MaxNames} more"];
    }

    internal static string Mask(string path)
    {
        var names = path.Split('/');
        for (var index = 0; index < names.Length; index++)
        {
            if (index > 0 && index < names.Length - 1 && string.Equals(names[0], UserData, StringComparison.OrdinalIgnoreCase))
            {
                names[index] = "<id>";
            }
            else if (names[index].StartsWith("ssfn", StringComparison.OrdinalIgnoreCase))
            {
                names[index] = Digits().Replace(names[index], "<digits>");
            }
        }

        return s_redactor.Redact(string.Join('/', names));
    }

    private static void Collect(DirectoryInfo folder, string parent, HashSet<string> known, List<string> found)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            var path = parent + entry.Name;
            var isLink = entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
            if (entry is DirectoryInfo child && !isLink)
            {
                Collect(child, path + "/", known, found);
            }
            else if (!known.Contains(path))
            {
                found.Add(path);
            }
        }
    }

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();
}

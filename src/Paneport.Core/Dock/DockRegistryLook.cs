// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Downloads;

namespace Paneport.Core.Dock;

// Whether the registry of a prefix holds the value from which programs learn that Steam runs
// (docs/design/dock-interfaces.md section 12). Wine keeps the machine's part as text in system.reg, and the
// end of a session writes it (docs/design/single-process-wine.md), so this reads only while no session runs.
// Nothing of the value but its being there is ever read out.
internal static class DockRegistryLook
{
    internal const string FileName = "system.reg";

    internal const long MaxBytes = 64 << 20;

    // As in the file, where each backslash of a key's path is doubled.
    private const string Key = @"[Software\\Wow6432Node\\Valve\\Steam]";
    private const string Value = "\"SteamPID\"=";
    private const string FirstLine = "WINE REGISTRY Version 2";

    // Null when the file cannot be read or has another form.
    public static bool? HoldsSteamPid(string prefixFolder)
    {
        var path = Path.Combine(prefixFolder, FileName);
        try
        {
            if (SafeTree.IsLink(prefixFolder) || SafeTree.IsLink(path) || new FileInfo(path) is not { Exists: true, Length: <= MaxBytes })
            {
                return null;
            }

            using var reader = new StreamReader(path, Encoding.UTF8);
            if (reader.ReadLine() != FirstLine)
            {
                return null;
            }

            var isInKey = false;
            while (reader.ReadLine() is { } line)
            {
                if (line.StartsWith('['))
                {
                    // The time of the key's last change follows its path.
                    isInKey = line.StartsWith(Key, StringComparison.OrdinalIgnoreCase);
                }
                else if (isInKey && line.StartsWith(Value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string Describe(bool? holds) => holds switch
    {
        true => "present",
        false => "absent",
        null => "not known",
    };
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Tests.Launch;

// Finds files by a name pattern below a folder, the same way on every system: a name such as
// Steam_API64.DLL matches steam_api*.dll on Linux too, where the default matching is case sensitive.
internal static class FilesOf
{
    private static readonly EnumerationOptions s_options = new()
    {
        MatchCasing = MatchCasing.CaseInsensitive,
        RecurseSubdirectories = true,
    };

    public static string[] Matching(string folder, string pattern) =>
        [.. Directory.EnumerateFiles(folder, pattern, s_options).Order(StringComparer.Ordinal)];
}

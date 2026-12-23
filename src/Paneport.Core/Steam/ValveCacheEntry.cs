// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// One entry of the table of Valve's cached login state (<see cref="ValveCacheTable"/>). A file enters
/// the table only when a public source says that it can hold a credential, a token or a secret derived
/// from one.
/// </summary>
/// <param name="Name">The file's name, or the start of the names, ignoring case.</param>
/// <param name="NameIsPrefix">Whether <paramref name="Name"/> is the start of the names.</param>
/// <param name="Root">What <paramref name="Folder"/> is relative to.</param>
/// <param name="Folder">The folder of the file inside the root, with <c>/</c> between names, or empty.</param>
/// <param name="Holds">What the file may hold.</param>
public sealed record ValveCacheEntry(string Name, bool NameIsPrefix, ValveCacheRoot Root, string Folder, string Holds)
{
    /// <summary>Says whether the entry names a file of its folder.</summary>
    /// <param name="fileName">The file's name, without its folder.</param>
    /// <returns>Whether the name is the entry's, ignoring case.</returns>
    public bool NameMatches(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return NameIsPrefix
            ? fileName.StartsWith(Name, StringComparison.OrdinalIgnoreCase)
            : string.Equals(fileName, Name, StringComparison.OrdinalIgnoreCase);
    }
}

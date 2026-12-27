// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Files;

/// <summary>What a place of the file manager holds (C-0004 section 4, "File manager").</summary>
public enum FilePlaceKind
{
    /// <summary>The folder of an installed Steam title.</summary>
    SteamTitle,

    /// <summary>The folder of a title that the user added.</summary>
    AddedTitle,

    /// <summary>Drive C of a prefix.</summary>
    DriveC,

    /// <summary><c>Documents/Import/</c>.</summary>
    Imported,

    /// <summary><c>Documents/Saves/</c>.</summary>
    Exported,
}

/// <summary>A folder that the file manager shows, with everything below it.</summary>
public sealed record FilePlace
{
    internal FilePlace(FilePlaceKind kind, string id, string name, string root, IReadOnlyList<uint> appIds)
    {
        Kind = kind;
        Id = id;
        Name = name;
        Root = root;
        AppIds = appIds;
    }

    /// <summary>Gets what the place holds.</summary>
    public FilePlaceKind Kind { get; }

    /// <summary>Gets a text that names the place, which stays the same while the place is there.</summary>
    public string Id { get; }

    /// <summary>Gets the place's name for the user.</summary>
    public string Name { get; }

    // Only Core knows where the place lies.
    internal string Root { get; }

    // The Steam apps whose files the folder holds; none for another kind.
    internal IReadOnlyList<uint> AppIds { get; }

    // The title that the user added, or null for another kind.
    internal TitleId? Title { get; init; }
}

/// <summary>A file or a folder of a place.</summary>
/// <param name="Place">The place.</param>
/// <param name="Path">The path below the place with <c>/</c> between names; empty for the place itself.</param>
public sealed record FileLocation(FilePlace Place, string Path)
{
    /// <summary>Gets the location of a name in this folder.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The location.</returns>
    public FileLocation Child(string name) => this with { Path = Path.Length == 0 ? name : Path + "/" + name };
}

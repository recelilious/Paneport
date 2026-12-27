// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Files;

/// <summary>What an entry is, by whether it is a folder and by its extension.</summary>
public enum FileItemKind
{
    /// <summary>A folder.</summary>
    Folder,

    /// <summary>A program or a script that Windows runs.</summary>
    Program,

    /// <summary>An archive.</summary>
    Archive,

    /// <summary>A picture.</summary>
    Picture,

    /// <summary>A text file.</summary>
    Text,

    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>Whom an entry belongs to.</summary>
public enum FileOwner
{
    /// <summary>The user, or a title.</summary>
    User,

    /// <summary>Windows: its own folders of drive C and what lies in <c>windows</c>.</summary>
    Windows,

    /// <summary>Steam installed it, or a folder holds something that Steam installed.</summary>
    Steam,
}

/// <summary>What may be done with an entry.</summary>
[Flags]
public enum FileActions
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Copying it. <see cref="FileItem.StaysInApp"/> says where it cannot go.</summary>
    Copy = 1,

    /// <summary>Renaming it.</summary>
    Rename = 2,

    /// <summary>Moving it.</summary>
    Move = 4,

    /// <summary>Deleting it.</summary>
    Delete = 8,

    /// <summary>Replacing it with another file.</summary>
    Replace = 16,

    /// <summary>Handing it to another app.</summary>
    Share = 32,
}

/// <summary>An entry of a folder.</summary>
/// <param name="Location">Where it is.</param>
/// <param name="Name">Its name.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Size">A file's size in bytes, or the number of entries of a folder.</param>
/// <param name="Modified">The time of the last change, in UTC.</param>
/// <param name="Owner">Whom it belongs to.</param>
/// <param name="Allowed">What may be done with it now.</param>
public sealed record FileItem(
    FileLocation Location,
    string Name,
    FileItemKind Kind,
    long Size,
    DateTimeOffset Modified,
    FileOwner Owner,
    FileActions Allowed)
{
    /// <summary>Gets whether it, or something in it, cannot go into Imported or Exported.</summary>
    public bool StaysInApp { get; init; }

    /// <summary>Gets whether it is a folder that the app cannot look into, whose size says nothing.</summary>
    public bool IsUnreadable { get; init; }
}

/// <summary>What a folder holds.</summary>
/// <param name="Location">The folder.</param>
/// <param name="Items">The entries: folders first, then by name.</param>
/// <param name="Unchangeable">Why nothing can be changed in it now, or null.</param>
public sealed record FileListing(FileLocation Location, IReadOnlyList<FileItem> Items, FileRefusal? Unchangeable);

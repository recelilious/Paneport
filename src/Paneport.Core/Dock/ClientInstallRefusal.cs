// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// Why a client build is not ready in a prefix. Every refusal fails closed: no Dock session starts
/// (C-0007 section 6).
/// </summary>
public enum ClientInstallRefusal
{
    /// <summary>The pin table holds no build, or could not be loaded.</summary>
    NoSupportedBuild,

    /// <summary>The build is not in the pin table.</summary>
    UnknownBuild,

    /// <summary>The folder is no prefix under the prefixes folder.</summary>
    NotAPrefix,

    /// <summary>The prefix does not exist, or the prefix installer did not make it.</summary>
    PrefixNotManaged,

    /// <summary>The build is not unpacked in the prefix, or the unpacking did not finish.</summary>
    NotUnpacked,

    /// <summary>A symbolic link or another reparse point lies where a folder or file is needed.</summary>
    LinkInTheWay,

    /// <summary>A folder lies where a file is needed, or a file where a folder is needed.</summary>
    PlaceTaken,

    /// <summary>A package is not on storage.</summary>
    PackageMissing,

    /// <summary>A package on storage does not match its pin.</summary>
    PackageMismatch,

    /// <summary>A package is no zip file that can be read.</summary>
    PackageUnreadable,

    /// <summary>An entry has a name that could leave the client folder, or that Windows cannot hold.</summary>
    UnsafeName,

    /// <summary>Two entries have the same path, or paths that differ only in case, or one is a file where another needs a folder.</summary>
    NameClash,

    /// <summary>An entry is a link or another special file.</summary>
    SpecialFile,

    /// <summary>An entry's data does not have the size or the checksum that its header states.</summary>
    DamagedEntry,

    /// <summary>The packages hold too many entries, or too many bytes.</summary>
    TooLarge,

    /// <summary>The packages do not hold the pinned library.</summary>
    LibraryMissing,

    /// <summary>The unpacked library does not match its pin.</summary>
    LibraryMismatch,

    /// <summary>Reading or writing a file failed.</summary>
    StorageFailed,
}

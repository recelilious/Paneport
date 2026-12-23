// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

/// <summary>What a walk found where the prefix's folder should be.</summary>
public enum PrefixFolderState
{
    /// <summary>The folder, whose files are listed.</summary>
    Listed,

    /// <summary>Nothing.</summary>
    Missing,

    /// <summary>A link or a file, which the walk does not enter.</summary>
    NotAFolder,

    /// <summary>Something that could not be read, so nothing is known about its files.</summary>
    Unreadable,
}

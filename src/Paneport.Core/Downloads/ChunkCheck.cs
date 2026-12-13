// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>How a processed chunk compares with its manifest entry.</summary>
public enum ChunkCheck
{
    /// <summary>Its length and its SHA-1 hash match the entry.</summary>
    Matches,

    /// <summary>It is longer or shorter than the entry says.</summary>
    WrongLength,

    /// <summary>Its SHA-1 hash is not the entry's chunk ID.</summary>
    WrongHash,
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>Why the content of a download is refused before anything is written.</summary>
public enum DownloadRefusal
{
    /// <summary>A file or folder name is not one plain relative path.</summary>
    UnsafePath,

    /// <summary>One path is a file in one place and a folder in another.</summary>
    PathConflict,

    /// <summary>The pieces of a file leave a gap, overlap or pass its end.</summary>
    BadChunkLayout,

    /// <summary>A piece is larger than the limit.</summary>
    ChunkTooLarge,

    /// <summary>A size is more than this device can count.</summary>
    TooLarge,

    /// <summary>A path is too long for the device once the folder of the title is counted.</summary>
    PathTooLong,
}

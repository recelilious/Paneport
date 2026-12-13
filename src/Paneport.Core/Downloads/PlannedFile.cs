// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// A file that the plan writes: its checked relative path, its size and the chunks that make it, in
// the order of their offsets.
internal sealed class PlannedFile
{
    internal PlannedFile(int index, string path, long size, FilePiece[] pieces)
    {
        Index = index;
        Path = path;
        Size = size;
        Pieces = pieces;
    }

    internal int Index { get; }

    // The path with '/' between the parts, in the spelling that the plan chose.
    internal string Path { get; }

    internal long Size { get; }

    internal IReadOnlyList<FilePiece> Pieces { get; }
}

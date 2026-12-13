// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// One chunk of a file, as the file holds it.
internal readonly record struct FilePiece(int ChunkIndex, long Offset, int Length);

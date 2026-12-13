// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Where a chunk's content goes: a file of the plan, and the offset in it.
internal readonly record struct ChunkPlace(int FileIndex, long Offset);

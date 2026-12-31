// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What a claim of ClientPathClaims came to.
internal enum ClientPathClaim
{
    // The path is new.
    New,

    // The path came before, as the same folder or as a file with the same content.
    Again,

    // Another file has the path, or a file is where a folder is needed, or the other way round.
    Clash,
}

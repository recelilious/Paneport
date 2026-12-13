// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// A library snapshot that the cache gave back, with the UTC time of the sync that made it.
internal sealed record SteamLibraryCacheEntry(SteamLibrarySnapshot Snapshot, DateTimeOffset SyncedAt);

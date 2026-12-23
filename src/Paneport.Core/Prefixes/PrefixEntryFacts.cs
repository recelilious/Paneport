// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

// What the lister asks of an entry of a folder. A link is never a folder here.
internal readonly record struct PrefixEntryFacts(bool IsFolder, bool IsLink, long Size, DateTimeOffset LastWrite);

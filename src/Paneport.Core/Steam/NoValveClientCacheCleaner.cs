// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>The cleaner of a build that has no prefixes to clean: it does nothing.</summary>
public sealed class NoValveClientCacheCleaner : IValveClientCacheCleaner
{
    /// <inheritdoc />
    public ValveCacheCleanResult CleanAllPrefixes() => ValveCacheCleanResult.None;

    /// <inheritdoc />
    public ValveCacheCleanResult CleanPrefix(string prefixFolder) => ValveCacheCleanResult.None;
}

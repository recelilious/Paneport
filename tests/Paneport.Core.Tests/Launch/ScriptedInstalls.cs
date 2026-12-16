// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Paneport.Core.Launch;

namespace Paneport.Core.Tests.Launch;

// Install folders that a test sets, with a count of the searches for each title and a hook that runs
// inside a search, so that a test can hold a scan at its start or cancel it half way.
internal sealed class ScriptedInstalls : ISteamInstalls
{
    private readonly ConcurrentDictionary<uint, SteamInstall> _installs = new();
    private readonly ConcurrentDictionary<uint, int> _finds = new();

    // Runs inside every search with the title's app ID; null for none.
    public Func<uint, CancellationToken, Task>? Before { get; set; }

    public void Set(SteamInstall install) => _installs[install.AppId] = install;

    public void Remove(uint appId) => _installs.TryRemove(appId, out _);

    // How many searches this title had; a scan makes one.
    public int FindsOf(uint appId) => _finds.GetValueOrDefault(appId);

    public async Task<SteamInstall?> FindAsync(uint appId, CancellationToken cancellationToken)
    {
        _finds.AddOrUpdate(appId, 1, static (_, count) => count + 1);
        if (Before is { } before)
        {
            await before(appId, cancellationToken).ConfigureAwait(false);
        }

        return _installs.GetValueOrDefault(appId);
    }
}

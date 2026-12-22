// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Tests.Fakes;

// The library of an account as Steam would give it, made by the test. It counts the calls, can hold
// a sync open, and fails a call when a test says so.
internal sealed class FakeLibrarySource : ISteamLibrarySource
{
    private readonly Lock _lock = new();
    private List<SteamOwnedApp> _apps = [];
    private int _syncs;
    private int _appReads;

    public event EventHandler? LicensesChanged;

    // What the next sync returns. Setting it does not raise LicensesChanged.
    public IReadOnlyList<SteamOwnedApp> Apps
    {
        get
        {
            lock (_lock)
            {
                return [.. _apps];
            }
        }

        set
        {
            lock (_lock)
            {
                _apps = [.. value];
            }
        }
    }

    public int Unreadable { get; set; }

    // The apps that a sync cannot fetch; it leaves them out of the list and names them.
    public IReadOnlyList<uint> NotFetched { get; set; } = [];

    // A sync that is stopped on this task waits for it, and honors its cancellation.
    public TaskCompletionSource? SyncGate { get; set; }

    public Exception? SyncFailure { get; set; }

    public Exception? AppFailure { get; set; }

    // A read of one app that is stopped on this task waits for it, and honors its cancellation.
    public TaskCompletionSource? AppGate { get; set; }

    public int SyncCount => Volatile.Read(ref _syncs);

    public int AppReadCount => Volatile.Read(ref _appReads);

    // How many syncs are running now.
    public int SyncsRunning { get; private set; }

    // The synthetic app of a test, with the depots that a SyntheticDepot gives; its size is the sum
    // of the files' sizes.
    public static SteamOwnedApp App(uint appId, string name, string installFolder, uint buildId, params SyntheticDepot[] depots) =>
        new(
            appId,
            name,
            "game",
            installFolder,
            buildId,
            [.. depots.Select(depot => new SteamAppDepot(depot.DepotId, appId, depot.ManifestId, (ulong)depot.Manifest().Files.Sum(static file => (long)file.Size))
            {
                IsOwned = true,
                IsWindows = true,
            })]);

    public void RaiseLicensesChanged() => LicensesChanged?.Invoke(this, EventArgs.Empty);

    public async Task<SteamLibrarySnapshot> GetLibraryAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _syncs);
        lock (_lock)
        {
            SyncsRunning++;
        }

        try
        {
            if (SyncGate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (SyncFailure is { } failure)
            {
                throw failure;
            }

            var notFetched = NotFetched;
            return new SteamLibrarySnapshot([.. Apps.Where(app => !notFetched.Contains(app.AppId))], Unreadable) { NotFetched = notFetched };
        }
        finally
        {
            lock (_lock)
            {
                SyncsRunning--;
            }
        }
    }

    public async Task<SteamOwnedApp?> GetAppAsync(uint appId, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _appReads);
        cancellationToken.ThrowIfCancellationRequested();
        if (AppGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        if (AppFailure is { } failure)
        {
            throw failure;
        }

        return Apps.FirstOrDefault(app => app.AppId == appId);
    }
}

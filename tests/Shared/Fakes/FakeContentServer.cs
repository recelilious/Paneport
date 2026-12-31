// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Tests.Fakes;

// Steam's content servers over the SyntheticDepot data of a test. It serves manifests and chunks,
// counts every fetch, and goes wrong when a test says so: it fails after a number of calls, holds
// calls open (with or without honoring their cancellation), damages a chunk once or always,
// refuses a manifest, or loses the connection and gets it back. Calls are numbered in the order in
// which they begin, from 1.
internal sealed class FakeContentServer : IDepotContentSource
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(uint DepotId, ulong ManifestId), SyntheticDepot> _depots = [];
    private readonly Dictionary<string, byte[]> _chunks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _fetches = new(StringComparer.Ordinal);
    private readonly HashSet<string> _damageOnce = new(StringComparer.Ordinal);
    private readonly HashSet<string> _damageAlways = new(StringComparer.Ordinal);
    private readonly Dictionary<(uint DepotId, ulong ManifestId), DepotContentFailure> _refusedManifests = [];
    private readonly Dictionary<(uint DepotId, ulong ManifestId), int> _manifestFetches = [];
    private int _calls;
    private int _manifestCalls;
    private int _failAfterCalls = int.MaxValue;
    private int _failFirstCalls;
    private DepotContentFailure _failure = DepotContentFailure.ServersFailed;
    private bool _offline;
    private bool _cancelChunks;
    private ServerHold? _hold;

    public int ChunkCalls => Volatile.Read(ref _calls);

    public int ManifestCalls => Volatile.Read(ref _manifestCalls);

    // How often a manifest was asked for.
    public int ManifestCallsOf(uint depotId, ulong manifestId)
    {
        lock (_lock)
        {
            return _manifestFetches.GetValueOrDefault((depotId, manifestId));
        }
    }

    // The calls that returned content, in all.
    public int Served { get; private set; }

    public void Add(SyntheticDepot depot)
    {
        lock (_lock)
        {
            _depots[(depot.DepotId, depot.ManifestId)] = depot;
            foreach (var file in depot.Manifest().Files)
            {
                foreach (var chunk in file.Chunks)
                {
                    _chunks[chunk.IdText] = depot.ContentOf(chunk)!;
                }
            }
        }
    }

    // How often a chunk was asked for, by the hexadecimal text of its ID.
    public int FetchesOf(string idText)
    {
        lock (_lock)
        {
            return _fetches.GetValueOrDefault(idText);
        }
    }

    // The number of distinct chunks that were asked for at least once.
    public int DistinctFetched
    {
        get
        {
            lock (_lock)
            {
                return _fetches.Count;
            }
        }
    }

    public IReadOnlyDictionary<string, int> AllFetches
    {
        get
        {
            lock (_lock)
            {
                return new Dictionary<string, int>(_fetches);
            }
        }
    }

    // Calls after the first n fail with this failure. Pass int.MaxValue to stop failing.
    public void FailAfter(int calls, DepotContentFailure failure = DepotContentFailure.ServersFailed)
    {
        lock (_lock)
        {
            _failAfterCalls = calls;
            _failure = failure;
        }
    }

    // The first n calls fail with this failure, and the ones after them are served.
    public void FailFirst(int calls, DepotContentFailure failure = DepotContentFailure.ServersFailed)
    {
        lock (_lock)
        {
            _failFirstCalls = calls;
            _failure = failure;
        }
    }

    // Every call from number n on is held until Release; a held call that does not ignore its
    // cancellation ends when it is cancelled.
    public ServerHold HoldFrom(int call, bool ignoreCancellation = false)
    {
        var hold = new ServerHold(call, ignoreCancellation);
        lock (_lock)
        {
            _hold = hold;
        }

        return hold;
    }

    public void DamageOnce(string idText)
    {
        lock (_lock)
        {
            _damageOnce.Add(idText);
        }
    }

    public void DamageAlways(string idText)
    {
        lock (_lock)
        {
            _damageAlways.Add(idText);
        }
    }

    public void RefuseManifest(uint depotId, ulong manifestId, DepotContentFailure failure)
    {
        lock (_lock)
        {
            _refusedManifests[(depotId, manifestId)] = failure;
        }
    }

    // Every chunk call ends with a cancellation that nobody asked for, as a source does that lets
    // a timeout escape.
    public void CancelChunks()
    {
        lock (_lock)
        {
            _cancelChunks = true;
        }
    }

    public void GoOffline()
    {
        lock (_lock)
        {
            _offline = true;
        }
    }

    public void ComeBack()
    {
        lock (_lock)
        {
            _offline = false;
        }
    }

    public Task<DepotManifestData> GetManifestAsync(DepotVersion depot, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _manifestCalls);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            var key = (depot.DepotId, depot.ManifestId);
            _manifestFetches[key] = _manifestFetches.GetValueOrDefault(key) + 1;
            if (_offline)
            {
                throw new DepotContentException(DepotContentFailure.Offline);
            }

            if (_refusedManifests.TryGetValue((depot.DepotId, depot.ManifestId), out var failure))
            {
                throw new DepotContentException(failure);
            }

            return _depots.TryGetValue((depot.DepotId, depot.ManifestId), out var known)
                ? Task.FromResult(known.Manifest())
                : throw new DepotContentException(DepotContentFailure.NotGranted);
        }
    }

    public async Task<ReadOnlyMemory<byte>> GetChunkAsync(DepotVersion depot, ManifestChunk chunk, CancellationToken cancellationToken)
    {
        var call = Interlocked.Increment(ref _calls);
        ServerHold? hold;
        lock (_lock)
        {
            _fetches[chunk.IdText] = _fetches.GetValueOrDefault(chunk.IdText) + 1;
            hold = _hold;
        }

        if (hold is not null && call >= hold.FromCall)
        {
            await hold.EnterAsync(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            if (_cancelChunks)
            {
                throw new OperationCanceledException();
            }

            if (_offline)
            {
                throw new DepotContentException(DepotContentFailure.Offline);
            }

            if (call > _failAfterCalls || call <= _failFirstCalls)
            {
                throw new DepotContentException(_failure);
            }

            if (!_chunks.TryGetValue(chunk.IdText, out var content))
            {
                throw new DepotContentException(DepotContentFailure.NotGranted);
            }

            Served++;
            var copy = (byte[])content.Clone();
            if (_damageAlways.Contains(chunk.IdText) || _damageOnce.Remove(chunk.IdText))
            {
                copy[0] ^= 0xFF;
            }

            return copy;
        }
    }
}

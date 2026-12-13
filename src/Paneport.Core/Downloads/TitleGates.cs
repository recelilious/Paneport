// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;

namespace Paneport.Core.Downloads;

// One lock for each title, so that requests for the same title run one after the other: the later
// one sees what the earlier one did, and the files of one title are never saved from two places.
// Requests for different titles do not wait for each other.
internal sealed class TitleGates
{
    private readonly ConcurrentDictionary<uint, SemaphoreSlim> _gates = new();

    // Waits for the title's turn. Dispose the result to give the turn back.
    internal async Task<IDisposable> EnterAsync(uint appId, CancellationToken cancellationToken)
    {
        var gate = _gates.GetOrAdd(appId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Turn(gate);
    }

    private sealed class Turn(SemaphoreSlim gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                gate.Release();
            }
        }
    }
}

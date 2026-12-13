// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// A hold on the queue: while one exists, nothing downloads. Disposing it twice is harmless.
internal sealed class QueueHold(DownloadQueue queue, string reason) : IAsyncDisposable
{
    private int _released;

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
        {
            queue.ReleaseHold(reason);
        }

        return ValueTask.CompletedTask;
    }
}

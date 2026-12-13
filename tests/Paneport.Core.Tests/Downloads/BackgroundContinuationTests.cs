// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S7.1.4: the order of the snapshots that the continuation follows (section 13).
public sealed class BackgroundContinuationTests
{
    [Fact]
    public async Task EverySnapshotIsTakenWhileTheLockThatOrdersThemIsHeld()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        var task = new FakeBackgroundTask();
        BackgroundContinuation? continuation = null;
        var holdsLock = new List<bool>();
        continuation = new BackgroundContinuation(
            task,
            queue,
            harness.Clock,
            harness.Log,
            static () => { },
            () =>
            {
                holdsLock.Add(continuation!.HoldsLock);
                return [];
            });
        await using var _ = continuation;
        continuation.SetForeground(true);

        continuation.OnActive(RunHarness.AppId, startedByUser: true);
        continuation.OnQueueChanged();

        Assert.NotEmpty(holdsLock);
        Assert.All(holdsLock, Assert.True);
    }
}

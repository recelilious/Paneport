// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S7.1.4: the order of the snapshots that the continuation follows (section 13).
public sealed class BackgroundContinuationTests
{
    [Fact]
    public async Task TheTaskCountsTheReadBackAndTheTextOnlyTheBytesWritten()
    {
        using var harness = new RunHarness();
        await using var queue = new DownloadQueue(harness.Env);
        var task = new FakeBackgroundTask();
        var views = new List<EntryView> { View(RunHarness.AppId, written: 1000, readBack: 0) };
        await using var continuation = new BackgroundContinuation(
            task, queue, harness.Clock, harness.Log, static () => { }, () => [.. views]);
        continuation.SetForeground(true);
        continuation.OnActive(RunHarness.AppId, startedByUser: true);
        await task.WhenAsync(t => t.Reports.Count == 1, TestContext.Current.CancellationToken);

        views[0] = View(RunHarness.AppId, written: 1000, readBack: 400);
        continuation.OnQueueChanged();
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        await task.WhenAsync(t => t.Reports.Count == 2, TestContext.Current.CancellationToken);

        Assert.Equal((1400, 2000, "100%"), (task.Reports[1].Completed, task.Reports[1].Total, task.Reports[1].Subtitle));

        // A download that has finished keeps its share of both.
        views[0] = View(RunHarness.AppId, written: 1000, readBack: 1000);
        continuation.OnQueueChanged();
        views[0] = View(RunHarness.AppId + 1, written: 0, readBack: 0);
        continuation.OnQueueChanged();
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        await task.WhenAsync(t => t.Reports.Count == 3, TestContext.Current.CancellationToken);

        Assert.Equal((2000, 4000, "50%"), (task.Reports[2].Completed, task.Reports[2].Total, task.Reports[2].Subtitle));
    }

    private static EntryView View(uint appId, long written, long readBack) => new(
        appId, "Lantern Test App", EntryStatus.Active, false, true, DownloadPhase.Downloading, written, 1000, readBack, 0, null, false, 1000, 0, DownloadWait.None);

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

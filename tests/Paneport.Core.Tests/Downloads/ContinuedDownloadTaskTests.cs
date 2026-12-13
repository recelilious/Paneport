// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S7.1.4: the state of the continued task over a fake scheduler and a clock that a test moves.
public sealed class ContinuedDownloadTaskTests
{
    private readonly FakeContinuedTaskScheduler _scheduler = new();
    private readonly ManualClock _clock = new();
    private readonly RecordingLog _log = new();
    private readonly ContinuedDownloadTask _task;
    private readonly object _request = new();

    public ContinuedDownloadTaskTests() => _task = new ContinuedDownloadTask(_scheduler, _clock, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ARequestFailsWhenTheSchedulerIsNotRegistered()
    {
        _scheduler.IsRegistered = false;

        Assert.False(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        Assert.Equal(0, _scheduler.Submits);
    }

    [Fact]
    public void ARequestFailsWhenTheSystemRefusesOrThrows()
    {
        _scheduler.Accepts = false;
        Assert.False(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));

        _scheduler.Accepts = true;
        _scheduler.Throws = true;
        Assert.False(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        Assert.Contains(_log.Lines, line => line.Message.Contains("InvalidOperationException", StringComparison.Ordinal));

        // The failed requests left nothing behind.
        _scheduler.Throws = false;
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
    }

    [Fact]
    public void TheLatestProgressAndTextsGoToTheTaskWhenTheSystemStartsIt()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        _task.Report(10, 100, "Lantern Test App", "10%");
        _task.Report(50, 100, "Lantern Test App", "50%");

        var system = _scheduler.Start();

        Assert.Equal([("Lantern Test App", "50%")], system.Texts);
        Assert.Equal([(50L, 100L)], system.Progress);
        Assert.NotNull(system.ExpirationHandler);
    }

    [Fact]
    public void ATaskThatTheSystemStartsAtOnceGetsTheTextsOfTheRequest()
    {
        var system = new FakeContinuedTask();
        _scheduler.StartAtOnce = system;

        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));

        Assert.Equal([("Lantern Test App", "0%")], system.Texts);
        Assert.Equal([(0L, 1L)], system.Progress);
    }

    [Fact]
    public void AnUnknownTotalIsReportedAsZeroOfOne()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var system = _scheduler.Start();

        _task.Report(500, 0, "Lantern Test App", "0%");
        _task.Report(500, -3, "Lantern Test App", "0%");

        Assert.All(system.Progress, progress => Assert.Equal((0L, 1L), progress));
    }

    [Fact]
    public void ProgressAfterTheStartGoesOnToTheTask()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var system = _scheduler.Start();

        _task.Report(30, 60, "Lantern Test App", "50%");

        Assert.Equal((30L, 60L), system.Progress[^1]);
        Assert.Equal(("Lantern Test App", "50%"), system.Texts[^1]);
    }

    [Fact]
    public void FinishBeforeTheStartTakesTheRequestBack()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));

        _task.Finish(_request, succeeded: true);

        Assert.Equal(1, _scheduler.Cancels);
    }

    [Fact]
    public void ATaskThatTheSystemHandsOverAfterFinishIsCompletedAtOnceWithFailure()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        _task.Finish(_request, succeeded: true);

        var system = _scheduler.Start();

        Assert.Equal([false], system.Completions);
        Assert.Empty(system.Progress);
    }

    [Fact]
    public void FinishAfterTheStartCompletesTheTaskExactlyOnce()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var system = _scheduler.Start();

        _task.Finish(_request, succeeded: true);
        _task.Finish(_request, succeeded: false);

        Assert.Equal([true], system.Completions);
        Assert.Equal(0, _scheduler.Cancels);
    }

    [Fact]
    public void ReportAfterFinishDoesNothing()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var system = _scheduler.Start();
        _task.Finish(_request, succeeded: true);
        var before = system.Progress.Count;

        _task.Report(10, 20, "Lantern Test App", "50%");

        Assert.Equal(before, system.Progress.Count);
    }

    [Fact]
    public void ASecondRequestAfterFinishWorks()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var first = _scheduler.Start();
        _task.Finish(_request, succeeded: true);

        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var second = _scheduler.Start();
        _task.Report(1, 2, "Lantern Test App", "50%");

        Assert.Equal([true], first.Completions);
        Assert.Equal((1L, 2L), second.Progress[^1]);
        Assert.Empty(second.Completions);
    }

    [Fact]
    public void ARequestWhileAnotherIsOpenIsRefused()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));

        Assert.False(_task.TryBegin(_request, "Another Lantern", "0%", () => { }));
        Assert.Equal(1, _scheduler.Submits);
    }

    [Fact]
    public void ExpirationCallsTheCallerOnce()
    {
        var expired = 0;
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => expired++));
        var system = _scheduler.Start();

        system.ExpirationHandler!();
        system.ExpirationHandler!();

        Assert.Equal(1, expired);
    }

    [Fact]
    public void ATaskThatTheCallerDoesNotFinishEndsByItselfAfterTwoSeconds()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var system = _scheduler.Start();
        system.ExpirationHandler!();

        _clock.Advance(TimeSpan.FromMilliseconds(1999));
        Assert.Empty(system.Completions);
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal([false], system.Completions);

        // A late Finish finds nothing to complete.
        _task.Finish(_request, succeeded: true);
        Assert.Equal([false], system.Completions);
    }

    // B4: the answer to an old expiry comes after the two seconds, when a newer request is open.
    [Fact]
    public void ALateFinishOfAnEndedRequestLeavesANewerOneAlone()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        _scheduler.Start().ExpirationHandler!();
        _clock.Advance(TimeSpan.FromSeconds(2));
        var newer = new object();
        Assert.True(_task.TryBegin(newer, "Lantern Test App", "0%", () => { }));
        var system = _scheduler.Start();

        _task.Finish(_request, succeeded: false);

        Assert.Empty(system.Completions);
        Assert.True(_task.IsRunning);
        _task.Finish(newer, succeeded: true);
        Assert.Equal([true], system.Completions);
        Assert.False(_task.IsRunning);
    }

    // A7: between the end of a request and its way back to the system, a newer one is submitted.
    [Fact]
    public void TakingARequestBackNeverDropsANewerOne()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var newer = new object();
        _scheduler.OnCancel = () =>
        {
            _scheduler.OnCancel = null;
            Assert.True(_task.TryBegin(newer, "Second Test App", "0%", () => { }));
        };

        _task.Finish(_request, succeeded: false);

        Assert.Equal(0, _scheduler.Cancels);
        var system = _scheduler.Start();
        Assert.True(_task.IsRunning);
        Assert.Empty(system.Completions);
    }

    [Fact]
    public void ARequestRunsOnlyOnceTheSystemHasStartedIt()
    {
        Assert.False(_task.IsRunning);
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        Assert.False(_task.IsRunning);

        _scheduler.Start();

        Assert.True(_task.IsRunning);
    }

    [Fact]
    public void FinishWithinTwoSecondsOfAnExpirationCompletesOnlyOnce()
    {
        Assert.True(_task.TryBegin(_request, "Lantern Test App", "0%", () => { }));
        var system = _scheduler.Start();
        system.ExpirationHandler!();

        _task.Finish(_request, succeeded: false);
        _clock.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal([false], system.Completions);
    }

    [Fact]
    public async Task AnExpirationThatComesInsideTheRequestIsDeliveredAfterItReturned()
    {
        var delivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var system = new FakeContinuedTask();
        var scheduler = new ExpiringScheduler(system);
        var task = new ContinuedDownloadTask(scheduler, _clock, _log);
        var calls = 0;
        scheduler.CallsSoFar = () => Volatile.Read(ref calls);

        var accepted = task.TryBegin(_request, "Lantern Test App", "0%", () =>
        {
            Interlocked.Increment(ref calls);
            delivered.TrySetResult();
        });

        Assert.True(accepted);
        await delivered.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.Equal(1, Volatile.Read(ref calls));
        Assert.Equal(0, scheduler.CallsInsideSubmit);

        // The caller did not answer, so the two second rule ends the task.
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal([false], system.Completions);
    }

    // A scheduler whose system starts the task and ends it again inside Submit. The test reads
    // whether the caller was told already by the time Submit ends.
    private sealed class ExpiringScheduler(FakeContinuedTask system) : IContinuedTaskScheduler
    {
        public bool IsRegistered => true;

        public int CallsInsideSubmit { get; private set; }

        public Func<int>? CallsSoFar { get; set; }

        public bool Submit(string title, string subtitle, Action<IContinuedTask> started)
        {
            started(system);
            system.ExpirationHandler!();
            CallsInsideSubmit = CallsSoFar?.Invoke() ?? 0;
            return true;
        }

        public void Cancel(Action<IContinuedTask> started)
        {
        }
    }
}

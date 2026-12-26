// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Xunit;

namespace Paneport.Steam.Tests;

// The app logs every task whose exception nothing observed. On 2026-12-26 a sign-in page that was
// closed a second before the session gave up left one, which said nothing about a fault.
public sealed class SharedWaitsTests
{
    [Fact]
    public async Task ACallerThatStillWaitsGetsTheFailure()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = source.Task.WaitAsync(TestContext.Current.CancellationToken);

        SharedWaits.Fail(source, new ReadProbeException());

        await Assert.ThrowsAsync<ReadProbeException>(() => wait);
    }

    // The second task fails without the helper. Its report shows that the collections below reach
    // such tasks, so that the missing report of the first one means something.
    [Fact]
    public async Task AFailureThatNobodyWaitsForIsNotReported()
    {
        var reported = new ConcurrentQueue<Exception>();
        void report(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            foreach (var exception in e.Exception.InnerExceptions)
            {
                reported.Enqueue(exception);
            }
        }

        TaskScheduler.UnobservedTaskException += report;
        try
        {
            FailAGivenUpWait(SharedWaits.Fail, new ReadProbeException());
            FailAGivenUpWait(static (source, failure) => source.TrySetException(failure), new UnreadProbeException());

            // The report comes from the finalizer, and one collection may not be enough.
            var waited = Stopwatch.StartNew();
            while (!reported.OfType<UnreadProbeException>().Any() && waited.Elapsed < TimeSpan.FromSeconds(60))
            {
                Collect();
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }

            Collect();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= report;
        }

        Assert.Single(reported.OfType<UnreadProbeException>());
        Assert.Empty(reported.OfType<ReadProbeException>());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FailAGivenUpWait(Action<TaskCompletionSource, Exception> fail, Exception failure)
    {
        using var caller = new CancellationTokenSource();
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = source.Task.WaitAsync(caller.Token);
        caller.Cancel();
        Assert.True(wait.IsCanceled);
        fail(source, failure);
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    private sealed class ReadProbeException : Exception;

    private sealed class UnreadProbeException : Exception;
}

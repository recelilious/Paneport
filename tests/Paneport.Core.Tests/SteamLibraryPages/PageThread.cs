// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Tests.SteamLibraryPages;

// Stands in for the app's one UI thread. What a page goes on with after an await runs here one step at a
// time, in the order in which it became ready. On the threads of a test run two reads of a page could go on
// at once, and the older one could have the last word. Not a test.
internal sealed class PageThread : SynchronizationContext
{
    private readonly Lock _lock = new();
    private readonly Queue<(SendOrPostCallback Step, object? State)> _ready = new();
    private bool _running;

    public override void Post(SendOrPostCallback d, object? state)
    {
        lock (_lock)
        {
            _ready.Enqueue((d, state));
            if (_running)
            {
                return;
            }

            _running = true;
        }

        _ = Task.Run(RunAll);
    }

    // Runs work here, with everything that it starts.
    public Task RunAsync(Func<Task> work)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(
            async _ =>
            {
                try
                {
                    await work();
                    ended.SetResult();
                }
                catch (Exception exception)
                {
                    ended.SetException(exception);
                }
            },
            null);
        return ended.Task;
    }

    private void RunAll()
    {
        var before = Current;
        SetSynchronizationContext(this);
        try
        {
            while (Next() is { } next)
            {
                next.Step(next.State);
            }
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }

    private (SendOrPostCallback Step, object? State)? Next()
    {
        lock (_lock)
        {
            if (_ready.TryDequeue(out var next))
            {
                return next;
            }

            _running = false;
            return null;
        }
    }
}

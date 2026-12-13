// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Tests.Fakes;

// Calls of the fake content server that a test holds open, so that it decides what happens next.
internal sealed class ServerHold
{
    private readonly Lock _lock = new();
    private readonly bool _ignoreCancellation;
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<(int Needed, TaskCompletionSource Signal)> _waiters = [];
    private int _entered;

    internal ServerHold(int fromCall, bool ignoreCancellation)
    {
        FromCall = fromCall;
        _ignoreCancellation = ignoreCancellation;
    }

    // The number of the first call that is held.
    public int FromCall { get; }

    // The number of calls that are held now or were.
    public int Entered
    {
        get
        {
            lock (_lock)
            {
                return _entered;
            }
        }
    }

    // Lets every held call, and every later one, go on.
    public void Release() => _released.TrySetResult();

    // Completes when this many calls are held.
    public Task WhenEnteredAsync(int count, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_entered >= count)
            {
                return Task.CompletedTask;
            }

            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((count, signal));
            return signal.Task.WaitAsync(cancellationToken);
        }
    }

    internal Task EnterAsync(CancellationToken cancellationToken)
    {
        List<TaskCompletionSource> ready = [];
        lock (_lock)
        {
            _entered++;
            foreach (var waiter in _waiters.Where(w => w.Needed <= _entered).ToList())
            {
                ready.Add(waiter.Signal);
                _waiters.Remove(waiter);
            }
        }

        foreach (var signal in ready)
        {
            signal.TrySetResult();
        }

        return _ignoreCancellation ? _released.Task : _released.Task.WaitAsync(cancellationToken);
    }
}

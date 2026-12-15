// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;

namespace Paneport.Tests.Fakes;

// A classification that a test drives: it answers LatestOf with what the test set, records every
// ClassifyAsync, can hold a scan until the test lets it go, and raises Classified on any thread.
internal sealed class FakeSteamClassification : ISteamClassification
{
    private readonly Lock _lock = new();
    private readonly Dictionary<uint, SteamScan?> _latest = [];
    private readonly List<uint> _calls = [];
    private readonly HashSet<uint> _scanning = [];
    private EventHandler<uint>? _classified;
    private int _subscribers;
    private TaskCompletionSource? _hold;

    public event EventHandler<uint>? Classified
    {
        add
        {
            lock (_lock)
            {
                _classified += value;
                _subscribers++;
            }
        }

        remove
        {
            lock (_lock)
            {
                _classified -= value;
                _subscribers--;
            }
        }
    }

    public event EventHandler<uint>? ScanningChanged;

    // How many handlers listen to Classified now.
    public int Subscribers
    {
        get
        {
            lock (_lock)
            {
                return _subscribers;
            }
        }
    }

    // The app IDs of the ClassifyAsync calls, in order.
    public IReadOnlyList<uint> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    // Runs inside ClassifyAsync, after the hold; a test changes the device entry here.
    public Func<uint, Task>? OnClassify { get; set; }

    // What ClassifyAsync throws, or null.
    public Exception? Failure { get; set; }

    // Completes when a ClassifyAsync has begun and, with a hold, waits.
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The token of the latest ClassifyAsync, so that a test sees whether it was cancelled.
    public CancellationToken LastToken { get; private set; }

    // How many LatestOf calls were made, to show that a page does not read when it should not.
    public int Reads { get; private set; }

    public void SetLatest(uint appId, SteamScan? scan)
    {
        lock (_lock)
        {
            _latest[appId] = scan;
        }
    }

    // Makes the next ClassifyAsync wait until the returned source is completed.
    public TaskCompletionSource Hold()
    {
        _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _hold;
    }

    public SteamScan? LatestOf(uint appId)
    {
        lock (_lock)
        {
            Reads++;
            return _latest.GetValueOrDefault(appId);
        }
    }

    public async Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _calls.Add(appId);
            LastToken = cancellationToken;
        }

        Entered.TrySetResult();
        if (_hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        if (OnClassify is { } onClassify)
        {
            await onClassify(appId).ConfigureAwait(false);
        }

        return LatestOf(appId);
    }

    public bool IsScanning(uint appId)
    {
        lock (_lock)
        {
            return _scanning.Contains(appId);
        }
    }

    // Says that a scan of the title waits or runs, or does not any more, and raises ScanningChanged.
    public void SetScanning(uint appId, bool scanning)
    {
        lock (_lock)
        {
            _ = scanning ? _scanning.Add(appId) : _scanning.Remove(appId);
        }

        ScanningChanged?.Invoke(this, appId);
    }

    // How many handlers listen to ScanningChanged now.
    public int ScanningSubscribers => ScanningChanged?.GetInvocationList().Length ?? 0;

    // Raises Classified on the caller's thread.
    public void Raise(uint appId)
    {
        EventHandler<uint>? handler;
        lock (_lock)
        {
            handler = _classified;
        }

        handler?.Invoke(this, appId);
    }

    // Raises Classified on a thread of the pool and returns when it was raised.
    public void RaiseOffThread(uint appId) => Task.Run(() => Raise(appId)).GetAwaiter().GetResult();
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// Lets a publication that comes often happen at most once in an interval by the clock, and never
// loses the last one: a request inside the interval is kept and made when the interval has passed.
internal sealed class ProgressThrottle : IDisposable
{
    private readonly Lock _lock = new();
    private readonly TimeProvider _time;
    private readonly TimeSpan _interval;
    private readonly Action _publish;
    private ITimer? _timer;
    private long _last;
    private bool _hasLast;
    private bool _pending;
    private bool _disposed;

    internal ProgressThrottle(TimeProvider time, TimeSpan interval, Action publish)
    {
        _time = time;
        _interval = interval;
        _publish = publish;
    }

    // Publishes now when the interval has passed since the last publication; otherwise later.
    internal void Request()
    {
        var publishNow = false;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            var now = _time.GetTimestamp();
            var elapsed = _hasLast ? _time.GetElapsedTime(_last, now) : _interval;
            if (elapsed >= _interval)
            {
                _last = now;
                _hasLast = true;
                _pending = false;
                publishNow = true;
            }
            else if (!_pending)
            {
                _pending = true;
                var remaining = _interval - elapsed;
                _timer ??= _time.CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                _timer.Change(remaining, Timeout.InfiniteTimeSpan);
            }
        }

        if (publishNow)
        {
            _publish();
        }
    }

    // A publication that was made for another reason counts as the last one.
    internal void Published()
    {
        lock (_lock)
        {
            _last = _time.GetTimestamp();
            _hasLast = true;
            _pending = false;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _pending = false;
        }

        _timer?.Dispose();
    }

    private void OnTimer(object? state)
    {
        lock (_lock)
        {
            if (!_pending || _disposed)
            {
                return;
            }

            _pending = false;
            _last = _time.GetTimestamp();
            _hasLast = true;
        }

        _publish();
    }
}

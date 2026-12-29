// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// Presses keys one after another, slowly enough for a game that looks at the keyboard once a frame
/// (docs/design/input.md section 7.1). Used from one thread, on which the delayed actions run too.
/// </summary>
public sealed class KeySender
{
    /// <summary>The most keys that wait at a time.</summary>
    public const int MaxWaiting = 128;

    /// <summary>
    /// How long a key stays down: one and a half frames at 30 frames per second, so that a frame that
    /// comes late still sees it, and far less than the 250 ms after which a held key repeats.
    /// </summary>
    public static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(50);

    /// <summary>How long all keys stay up before the next one, so that a doubled letter is two presses.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(50);

    private readonly Action<UsKey, bool> _press;
    private readonly Func<TimeSpan, Action, IDisposable> _runLater;
    private readonly Queue<UsKey> _waiting = [];
    private UsKey? _down;
    private IDisposable? _timer;

    /// <summary>Creates the sender.</summary>
    /// <param name="press">Takes a key and whether it goes down.</param>
    /// <param name="runLater">Runs an action after a delay; disposing what it returns cancels it.</param>
    public KeySender(Action<UsKey, bool> press, Func<TimeSpan, Action, IDisposable> runLater)
    {
        ArgumentNullException.ThrowIfNull(press);
        ArgumentNullException.ThrowIfNull(runLater);
        _press = press;
        _runLater = runLater;
    }

    /// <summary>Gets whether a key is down or waits, or the pause after the last one still runs.</summary>
    public bool IsBusy => _timer is not null;

    /// <summary>Queues keys, all of them or none.</summary>
    /// <param name="keys">The keys, in order.</param>
    /// <returns>False when more than <see cref="MaxWaiting"/> would wait.</returns>
    public bool TrySend(IReadOnlyCollection<UsKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (_waiting.Count + keys.Count > MaxWaiting)
        {
            return false;
        }

        foreach (var key in keys)
        {
            _waiting.Enqueue(key);
        }

        if (_timer is null)
        {
            PressNext();
        }

        return true;
    }

    /// <summary>Forgets the keys that wait, and lets go of the one that is down.</summary>
    public void Drop()
    {
        _waiting.Clear();
        _timer?.Dispose();
        _timer = null;
        Release();
    }

    private void PressNext()
    {
        _timer = null;
        if (_waiting.TryDequeue(out var key))
        {
            _down = key;
            _press(key, true);
            _timer = _runLater(Hold, ReleaseAndWait);
        }
    }

    private void ReleaseAndWait()
    {
        Release();
        _timer = _runLater(Gap, PressNext);
    }

    private void Release()
    {
        if (_down is { } key)
        {
            _down = null;
            _press(key, false);
        }
    }
}

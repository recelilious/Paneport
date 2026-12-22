// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;

namespace Paneport.Core.Display;

/// <summary>
/// Keeps the screen on for as long as anyone needs it. The system has one switch for the whole app,
/// and a running game and a copy of a game's files can need it at the same time, so each takes a hold
/// of its own and the switch goes back once the last hold is released.
/// </summary>
public sealed class KeepAwake
{
    private readonly IUiDispatcher _dispatcher;
    private readonly Action<bool> _apply;
    private int _holds;

    /// <summary>Creates the counter.</summary>
    /// <param name="dispatcher">Runs <paramref name="apply"/> on the UI thread.</param>
    /// <param name="apply">Sets the system's switch: true keeps the screen on.</param>
    public KeepAwake(IUiDispatcher dispatcher, Action<bool> apply)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(apply);
        _dispatcher = dispatcher;
        _apply = apply;
    }

    /// <summary>Keeps the screen on until the result is disposed. Any thread.</summary>
    /// <returns>The hold. Disposing it again does nothing.</returns>
    public IDisposable Hold()
    {
        Change(1);
        return new ReleaseOnce(() => Change(-1));
    }

    // The posted work reads the count when it runs, so the last one to run always sets what holds then,
    // whatever the order in which threads took and released their holds.
    private void Change(int by)
    {
        Interlocked.Add(ref _holds, by);
        _dispatcher.Post(() => _apply(Volatile.Read(ref _holds) > 0));
    }
}

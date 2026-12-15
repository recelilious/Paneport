// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;

namespace Paneport.Core.ViewModels;

// Brings the changes of a source that raises its events on any thread to the UI thread, and only
// while a page is shown. Many events before the UI thread runs make one refresh, which reads the
// source afresh, so a fast stream of progress never queues a refresh for each step.
internal sealed class SteamFollower
{
    private readonly IUiDispatcher _dispatcher;
    private readonly Action _refresh;
    private int _pending;
    private volatile bool _active;

    public SteamFollower(IUiDispatcher dispatcher, Action refresh)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(refresh);
        _dispatcher = dispatcher;
        _refresh = refresh;
        Handler = OnChanged;
    }

    // Subscribe this to the sources' events; it is the same delegate each time, so that it can be
    // unsubscribed.
    public EventHandler Handler { get; }

    public void Activate() => _active = true;

    public void Deactivate() => _active = false;

    private void OnChanged(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _pending, 1) == 1)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            Volatile.Write(ref _pending, 0);
            if (_active)
            {
                _refresh();
            }
        });
    }
}

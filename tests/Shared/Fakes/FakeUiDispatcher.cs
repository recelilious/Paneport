// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Paneport.Core.Hosting;

namespace Paneport.Tests.Fakes;

// A UI dispatcher that queues work from any thread until the test runs it on its own thread, which
// then stands in for the UI thread.
internal sealed class FakeUiDispatcher : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();

    public int Pending => _queue.Count;

    // Whether what the work awaits goes on here too, as on the app's UI thread. Otherwise it goes on beside
    // the test, on another thread.
    public bool KeepsAwaits { get; set; }

    // How many of the posts were background ones; both kinds run in the order of their posts.
    public int BackgroundPosts { get; private set; }

    public void Post(Action action) => _queue.Enqueue(action);

    public void PostBackground(Action action)
    {
        BackgroundPosts++;
        _queue.Enqueue(action);
    }

    public int RunPending()
    {
        var count = 0;
        var before = SynchronizationContext.Current;
        if (KeepsAwaits)
        {
            SynchronizationContext.SetSynchronizationContext(new Context(this));
        }

        try
        {
            while (_queue.TryDequeue(out var action))
            {
                action();
                count++;
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }

        return count;
    }

    private sealed class Context(FakeUiDispatcher dispatcher) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => dispatcher.Post(() => d(state));

        public override SynchronizationContext CreateCopy() => this;
    }
}

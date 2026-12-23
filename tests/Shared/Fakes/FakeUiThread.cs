// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Tests.Fakes;

// Makes the test's own thread the UI thread, as the app has one: what the code awaits resumes there, in
// one queue with the posts to the dispatcher. Without it an await resumes on a thread of the pool, beside
// the posts that the test runs, and the two can write over each other as they never do in the app.
internal sealed class FakeUiThread(FakeUiDispatcher dispatcher) : SynchronizationContext
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(20);

    public override void Post(SendOrPostCallback d, object? state) => dispatcher.Post(() => d(state));

    public override void Send(SendOrPostCallback d, object? state) =>
        throw new NotSupportedException("Nothing in a test may block another thread on the UI thread.");

    public override SynchronizationContext CreateCopy() => this;

    // Starts work as a tap on the UI thread would.
    public Task Begin(Func<Task> start) => OnThisThread(start);

    // Runs the UI thread until the condition holds. It never awaits, so the test stays on its thread.
    public void RunUntil(Func<bool> condition, CancellationToken cancellationToken) => OnThisThread(() =>
    {
        var began = TimeProvider.System.GetTimestamp();
        while (!condition())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (dispatcher.RunPending() > 0)
            {
                continue;
            }

            if (TimeProvider.System.GetElapsedTime(began) > s_limit)
            {
                throw new TimeoutException("The UI thread waited too long for the condition.");
            }

            Thread.Sleep(1);
        }

        return Task.CompletedTask;
    });

    private Task OnThisThread(Func<Task> work)
    {
        var previous = Current;
        SetSynchronizationContext(this);
        try
        {
            return work();
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }
}

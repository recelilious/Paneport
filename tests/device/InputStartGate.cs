// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// How the Input page starts: the first questions to GameController are asked on another thread, and the
// rest of the start runs on the UI thread only when they are answered. Pure: the question, the post to the
// UI thread and the one-shot timer are given, so Paneport.Core.Tests compiles and tests it. Begin and
// Cancel are for the UI thread, and so is everything that the gate calls back except the question itself.
//
// A page that is left (Cancel) has a newer generation, and the late answer of an older start does nothing.
// One question is out at a time: a page that is opened again while it is out waits for the same one, so
// that a service that never answers holds one thread and not one for each visit. Two starts that wait for
// one answer both get it, and only the newer one goes on.
internal sealed class InputStartGate
{
    // How long the question may be out before the page says that it waits for the system.
    public static readonly TimeSpan SlowAfter = TimeSpan.FromSeconds(5);

    private readonly Func<Task> _ask;
    private readonly Action<Action> _post;
    private readonly Func<TimeSpan, Action, IDisposable> _after;
    private readonly Action<string> _logHandOverFailure;
    private IDisposable? _slowTimer;
    private Task? _asking;
    private int _generation;

    // ask starts the question and returns its task (the page runs it on the pool); post runs an action on
    // the UI thread; after runs an action once on the UI thread when the delay has passed, and the
    // returned object cancels it; logHandOverFailure gets the exception type of a failed post.
    public InputStartGate(
        Func<Task> ask, Action<Action> post, Func<TimeSpan, Action, IDisposable> after, Action<string> logHandOverFailure)
    {
        _ask = ask;
        _post = post;
        _after = after;
        _logHandOverFailure = logHandOverFailure;
    }

    // Whether a question to the system is out and not yet answered.
    public bool IsAsking => _asking is not null;

    // Starts one start: slow runs when the question has been out for SlowAfter, and ready runs when it is
    // answered, unless Cancel or another Begin came first.
    public void Begin(Action slow, Action ready)
    {
        Cancel();
        var generation = _generation;
        _slowTimer = _after(SlowAfter, () =>
        {
            if (generation == _generation)
            {
                slow();
            }
        });
        var asking = _asking ??= _ask();
        _ = asking.ContinueWith(
            _ =>
            {
                try
                {
                    _post(() => Answered(asking, generation, ready));
                }
                catch (Exception exception)
                {
                    _logHandOverFailure(exception.GetType().Name);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    // Leaves the start that waits, if any: its answer will do nothing.
    public void Cancel()
    {
        _generation++;
        _slowTimer?.Dispose();
        _slowTimer = null;
    }

    private void Answered(Task asking, int generation, Action ready)
    {
        if (ReferenceEquals(_asking, asking))
        {
            _asking = null;
        }

        if (generation != _generation)
        {
            return;
        }

        _slowTimer?.Dispose();
        _slowTimer = null;
        ready();
    }
}

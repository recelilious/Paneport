// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// How a page that reads the input itself starts (docs/design/input.md section 11): the first
/// questions to GameController are asked on another thread, and the rest of the start runs on the UI
/// thread only when they are answered. The question, the post to the UI thread and the one-shot timer
/// are given. <see cref="Begin"/> and <see cref="Cancel"/> are for the UI thread, and so is everything
/// that the gate calls back except the question itself.
/// </summary>
/// <remarks>
/// A page that is left (<see cref="Cancel"/>) has a newer generation, and the late answer of an older
/// start does nothing. One question is out at a time: a page that is opened again while it is out waits
/// for the same one, so that a service that never answers holds one thread and not one for each visit.
/// That holds for the visits to one page object. Where each visit makes a new one, with a gate of its own,
/// whoever asks must keep the question, as the source of the Input check page does
/// (<see cref="IInputCheckSource.PrepareAsync"/>).
/// Two starts that wait for one answer both get it, and only the newer one goes on.
/// </remarks>
public sealed class InputStartGate
{
    /// <summary>How long the question may be out before the page says that it waits for the system.</summary>
    public static readonly TimeSpan SlowAfter = TimeSpan.FromSeconds(5);

    private readonly Func<Task> _ask;
    private readonly Action<Action> _post;
    private readonly Func<TimeSpan, Action, IDisposable> _after;
    private readonly Action<string> _logHandOverFailure;
    private IDisposable? _slowTimer;
    private Task? _asking;
    private int _generation;

    /// <summary>Creates the gate.</summary>
    /// <param name="ask">Starts the question and returns its task, which runs on the pool.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    /// <param name="after">
    /// Runs an action once on the UI thread when the delay has passed; the returned object cancels it.
    /// </param>
    /// <param name="logHandOverFailure">Gets the exception type of a failed post.</param>
    public InputStartGate(
        Func<Task> ask, Action<Action> post, Func<TimeSpan, Action, IDisposable> after, Action<string> logHandOverFailure)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(post);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(logHandOverFailure);
        _ask = ask;
        _post = post;
        _after = after;
        _logHandOverFailure = logHandOverFailure;
    }

    /// <summary>Gets whether a question to the system is out and not yet answered.</summary>
    public bool IsAsking => _asking is not null;

    /// <summary>Starts one start.</summary>
    /// <param name="slow">Runs when the question has been out for <see cref="SlowAfter"/>.</param>
    /// <param name="ready">Runs when the question is answered, unless <see cref="Cancel"/> or another start came first.</param>
    public void Begin(Action slow, Action ready)
    {
        ArgumentNullException.ThrowIfNull(slow);
        ArgumentNullException.ThrowIfNull(ready);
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

    /// <summary>Leaves the start that waits, if any: its answer will do nothing.</summary>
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

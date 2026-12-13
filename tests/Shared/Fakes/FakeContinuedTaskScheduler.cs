// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Tests.Fakes;

// The system's scheduler of continued tasks. A test decides whether it is registered, whether it
// accepts a request and when it starts the task.
internal sealed class FakeContinuedTaskScheduler : IContinuedTaskScheduler
{
    private Action<IContinuedTask>? _started;

    public bool IsRegistered { get; set; } = true;

    public bool Accepts { get; set; } = true;

    // Makes Submit throw, which the adapter must never do.
    public bool Throws { get; set; }

    // Starts the task from inside Submit, as the system may.
    public FakeContinuedTask? StartAtOnce { get; set; }

    public int Submits { get; private set; }

    public int Cancels { get; private set; }

    public string? SubmittedTitle { get; private set; }

    public string? SubmittedSubtitle { get; private set; }

    public bool Submit(string title, string subtitle, Action<IContinuedTask> started)
    {
        Submits++;
        SubmittedTitle = title;
        SubmittedSubtitle = subtitle;
        if (Throws)
        {
            throw new InvalidOperationException("The system refused.");
        }

        if (!Accepts)
        {
            return false;
        }

        _started = started;
        if (StartAtOnce is { } task)
        {
            started(task);
        }

        return true;
    }

    public void Cancel() => Cancels++;

    // Plays the system starting the task of the latest accepted request.
    public FakeContinuedTask Start()
    {
        var task = new FakeContinuedTask();
        _started!(task);
        return task;
    }

    // Plays the system starting the task of an earlier request, which was handed to the test.
    public Action<IContinuedTask> Callback => _started!;
}

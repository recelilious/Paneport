// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// Plays the macros that the controls of one owner start (docs/design/control-presets.md). Each thing that starts one,
// a control on the screen or a part of a real controller, has one run at a time. What the steps press goes to the
// output that the owner names, which also keeps the shortest press. Used from the main thread.
internal sealed class MacroPlayer(
    TimeProvider time, Func<TimeSpan, Action, IDisposable> runLater, Func<ControlAction, ControlOutput> outputOf,
    Action<ControlAction>? pressing = null, Action? changed = null)
{
    private static readonly TimeSpan s_shortest = TimeSpan.FromMilliseconds(ControlPresetRules.ShortestPressMilliseconds);
    private static readonly TimeSpan s_longest = TimeSpan.FromMilliseconds(ControlPresetRules.MaxRunMilliseconds);

    private readonly Dictionary<int, Run> _runs = [];
    private readonly Dictionary<int, long> _ended = [];

    public bool IsAnyRunning => _runs.Count > 0;

    public bool IsRunning(int starter) => _runs.ContainsKey(starter);

    // What starts a macro was pressed.
    public void Press(int starter, ControlMacro macro)
    {
        if (_runs.TryGetValue(starter, out var running))
        {
            if (running.Macro.Play == MacroPlay.UntilNextTouch)
            {
                End(running);
            }

            return;
        }

        var run = new Run(starter, macro);
        _runs.Add(starter, run);
        changed?.Invoke();
        var wait = _ended.TryGetValue(starter, out var at) ? s_shortest - time.GetElapsedTime(at) : TimeSpan.Zero;
        if (wait > TimeSpan.Zero)
        {
            Later(run, wait);
        }
        else
        {
            Go(run);
        }
    }

    // What started it was let go.
    public void Lift(int starter)
    {
        if (_runs.TryGetValue(starter, out var run) && run.Macro.Play == MacroPlay.WhileHeld)
        {
            End(run);
        }
    }

    // Ends every macro and forgets what is left. What they held is given back to the caller, who lets it go.
    public IReadOnlyList<ControlAction> Stop()
    {
        List<ControlAction> held = [];
        foreach (var run in _runs.Values)
        {
            run.IsOver = true;
            run.Timer?.Dispose();
            held.AddRange(run.Held.Keys);
            run.Held.Clear();
        }

        _runs.Clear();
        _ended.Clear();
        return held;
    }

    private void Later(Run run, TimeSpan wait) => run.Timer = runLater(wait, () =>
    {
        if (!run.IsOver)
        {
            Go(run);
        }
    });

    // Runs the steps up to the next one that takes time.
    private void Go(Run run)
    {
        run.Timer?.Dispose();
        run.Timer = null;
        run.StartedAt ??= time.GetTimestamp();
        while (!run.IsOver)
        {
            if (time.GetElapsedTime(run.StartedAt.Value) > s_longest)
            {
                Finish(run);
                return;
            }

            if (run.Tapped is { } tapped)
            {
                if (RestOfPress(run, tapped) is var rest && rest > TimeSpan.Zero)
                {
                    Later(run, rest);
                    return;
                }

                run.Tapped = null;
                run.Next++;
                Release(run, tapped);
                continue;
            }

            if (run.Next >= run.Macro.Steps.Count)
            {
                var rest = run.Held.Keys.Select(action => RestOfPress(run, action)).Append(TimeSpan.Zero).Max();
                if (rest > TimeSpan.Zero)
                {
                    Later(run, rest);
                }
                else
                {
                    Finish(run);
                }

                return;
            }

            var step = run.Macro.Steps[run.Next];
            switch (step.Kind)
            {
                case MacroStepKind.Wait:
                    run.Next++;
                    Later(run, TimeSpan.FromMilliseconds(step.Milliseconds));
                    return;
                case MacroStepKind.Down when run.Held.ContainsKey(step.Action):
                case MacroStepKind.Up when !run.Held.ContainsKey(step.Action):
                    run.Next++;
                    break;
                case MacroStepKind.Up:
                    if (RestOfPress(run, step.Action) is var stays && stays > TimeSpan.Zero)
                    {
                        Later(run, stays);
                        return;
                    }

                    run.Next++;
                    Release(run, step.Action);
                    break;
                default:
                    // What went up a moment ago waits, and what comes after it with it, so that the order stays.
                    if (outputOf(step.Action).TimeToPress(step.Action) is var wait && wait > TimeSpan.Zero)
                    {
                        Later(run, wait);
                        return;
                    }

                    if (step.Kind == MacroStepKind.Down)
                    {
                        run.Next++;
                        Hold(run, step.Action);
                    }
                    else if (run.Held.ContainsKey(step.Action))
                    {
                        // A tap of what the run holds down takes its time and changes nothing.
                        run.Next++;
                        Later(run, s_shortest);
                        return;
                    }
                    else
                    {
                        run.Tapped = step.Action;
                        Hold(run, step.Action);
                    }

                    break;
            }
        }
    }

    private TimeSpan RestOfPress(Run run, ControlAction action)
    {
        var rest = s_shortest - time.GetElapsedTime(run.Held[action]);
        return rest > TimeSpan.Zero ? rest : TimeSpan.Zero;
    }

    // Whoever hears of the press may stop every macro, so the run knows of it first.
    private void Hold(Run run, ControlAction action)
    {
        run.Held[action] = time.GetTimestamp();
        pressing?.Invoke(action);
        outputOf(action).Press(action);
    }

    private void Release(Run run, ControlAction action)
    {
        run.Held.Remove(action);
        outputOf(action).Release(action);
    }

    // The end of one run; what comes again does so after a pause.
    private void Finish(Run run)
    {
        if (run.Macro.Play == MacroPlay.Once)
        {
            End(run);
            return;
        }

        LetGoOfHeld(run);
        if (run.IsOver)
        {
            return;
        }

        (run.Next, run.Tapped, run.StartedAt) = (0, null, null);
        Later(run, s_shortest);
    }

    private void End(Run run)
    {
        run.IsOver = true;
        run.Timer?.Dispose();
        _runs.Remove(run.Starter);
        _ended[run.Starter] = time.GetTimestamp();
        LetGoOfHeld(run);
        changed?.Invoke();
    }

    private void LetGoOfHeld(Run run)
    {
        ControlAction[] held = [.. run.Held.Keys];
        run.Held.Clear();
        foreach (var action in held)
        {
            outputOf(action).Release(action);
        }
    }

    private sealed class Run(int starter, ControlMacro macro)
    {
        public int Starter { get; } = starter;

        public ControlMacro Macro { get; } = macro;

        public int Next { get; set; }

        // What is down for a tap that is not over yet.
        public ControlAction? Tapped { get; set; }

        // What the run holds, and since when.
        public Dictionary<ControlAction, long> Held { get; } = [];

        public long? StartedAt { get; set; }

        public IDisposable? Timer { get; set; }

        public bool IsOver { get; set; }
    }
}

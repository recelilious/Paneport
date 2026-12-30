// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// What the player presses on the page of the keys, as steps of a macro (docs/design/control-presets.md). A key that
// is pressed alone and shortly is a tap; one during which another goes down is kept down around it. With pauses, the
// time between two steps becomes a wait, and a key that is held alone for long is kept down as well. Which a key is
// shows only as it goes on, so the steps are made anew from all presses each time. Used from one thread.
internal sealed class MacroRecording(TimeProvider time, bool pauses)
{
    private const int LongestTap = 250;
    private const int LeastPause = 30;

    // A step of waiting takes no longer, so a longer pause becomes several.
    private const int LongestWait = 5000;

    private readonly long _start = time.GetTimestamp();
    private readonly List<Press> _presses = [];
    private int _order;

    public bool IsAnyDown => _presses.Exists(press => press.Up is null);

    // A key or button went down. One that is down already stays as it is: null then.
    public Press? Down(ControlAction action)
    {
        if (_presses.Exists(press => press.Up is null && press.Action == action))
        {
            return null;
        }

        var down = new Press(action, Now, _order++);
        foreach (var held in _presses.Where(press => press.Up is null))
        {
            down.Marked.Add((held, held.IsAround));
            held.IsAround = true;
        }

        _presses.Add(down);
        return down;
    }

    public void Up(Press press)
    {
        press.Up = Now;
        press.UpOrder = _order++;
    }

    // Lets these keys go that long after what came before them, for where now is too late for the macro.
    public void Hurry(IReadOnlyList<Press> presses, int milliseconds)
    {
        var last = _presses.Aggregate(
            0.0, (last, press) => Math.Max(last, presses.Contains(press) ? press.At : press.Up ?? press.At));
        foreach (var press in presses)
        {
            press.Up = last + milliseconds;
        }
    }

    // Takes the latest press back, which did not fit.
    public void Drop(Press press)
    {
        _presses.Remove(press);
        foreach (var (held, was) in press.Marked)
        {
            held.IsAround = was;
        }
    }

    public IReadOnlyList<Press> Held => [.. _presses.Where(press => press.Up is null)];

    // The steps so far. Where asked, keys that are down count as let go now.
    public List<MacroStep> Steps(bool closed)
    {
        List<(double At, int Order, MacroStep Step)> events = [];
        foreach (var press in _presses)
        {
            var up = press.Up ?? (closed ? Now : null);
            if (!press.IsAround)
            {
                if (up is { } lifted)
                {
                    if (!pauses || lifted - press.At <= LongestTap)
                    {
                        events.Add((press.At, press.Order, MacroStep.Tap(press.Action)));
                        continue;
                    }
                }
                else
                {
                    continue;
                }
            }

            events.Add((press.At, press.Order, MacroStep.Down(press.Action)));
            if (up is { } end)
            {
                events.Add((end, press.Up is null ? int.MaxValue : press.UpOrder, MacroStep.Up(press.Action)));
            }
        }

        List<MacroStep> steps = [];
        double? done = null;
        foreach (var (at, _, step) in events.OrderBy(one => one.At).ThenBy(one => one.Order))
        {
            if (pauses && done is { } before && at - before >= LeastPause)
            {
                var rounded = (int)Math.Round((at - before) / 10, MidpointRounding.AwayFromZero) * 10;
                for (var left = rounded; left > 0; left -= LongestWait)
                {
                    steps.Add(MacroStep.Wait(Math.Min(left, LongestWait)));
                }
            }

            steps.Add(step);

            // A tap takes its own time, which is no pause.
            done = at + (step.Kind == MacroStepKind.Tap ? ControlPresetRules.ShortestPressMilliseconds : 0);
        }

        return steps;
    }

    private double Now => time.GetElapsedTime(_start).TotalMilliseconds;

    internal sealed class Press(ControlAction action, double at, int order)
    {
        public ControlAction Action { get; } = action;

        public double At { get; } = at;

        public int Order { get; } = order;

        public double? Up { get; set; }

        public int UpOrder { get; set; }

        // Whether another key went down while this one was down.
        public bool IsAround { get; set; }

        // The presses that were down as this one went down, and what they were then.
        public List<(Press Press, bool Was)> Marked { get; } = [];
    }
}

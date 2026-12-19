// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// The calls of a developer page that leave the process or may wait, which the UI thread marks while it is
// in one. The heartbeat names the mark in its line, so that a walk whose UI thread stopped says in which
// call it stood (the walk's stall of 684 s in run 50369015209 left no stack).
internal enum WalkStep
{
    None = 0,
    ConsumeInput,
    CaptureEnable,
    RouterOn,
    CaptureStop,
    RouterOff,
    ConsumeRelease,
}

// Where the UI thread stands in a marked call, and whether a question to the system is out on another
// thread, for the heartbeat to read. Pure. Every field is written and read with Volatile and there is
// no lock, so the heartbeat thread never waits on the UI thread, and a mark costs a write. The marks
// say nothing about which thread set them; the Input page sets them on the UI thread (steps) and on the
// pool thread that asks GameController (the question).
internal sealed class WalkMarks
{
    private int _step;
    private long _prepareStartTicks;

    // The marks that the app's one heartbeat reads.
    public static WalkMarks Shared { get; } = new();

    public WalkStep Step => (WalkStep)Volatile.Read(ref _step);

    // The UTC ticks at which the question went out, or 0 when none is out.
    public long PrepareStartTicks => Volatile.Read(ref _prepareStartTicks);

    // The fixed name of a step in the heartbeat's line: lower case ASCII and hyphens, "" for none.
    public static string Name(WalkStep step) => step switch
    {
        WalkStep.ConsumeInput => "consume-input",
        WalkStep.CaptureEnable => "capture-enable",
        WalkStep.RouterOn => "router-on",
        WalkStep.CaptureStop => "capture-stop",
        WalkStep.RouterOff => "router-off",
        WalkStep.ConsumeRelease => "consume-release",
        _ => string.Empty,
    };

    // Marks the step, runs the work and clears the mark, also when the work throws.
    public void Run(WalkStep step, Action work)
    {
        Volatile.Write(ref _step, (int)step);
        try
        {
            work();
        }
        finally
        {
            Volatile.Write(ref _step, (int)WalkStep.None);
        }
    }

    public T Run<T>(WalkStep step, Func<T> work)
    {
        Volatile.Write(ref _step, (int)step);
        try
        {
            return work();
        }
        finally
        {
            Volatile.Write(ref _step, (int)WalkStep.None);
        }
    }

    public void PrepareOut(DateTimeOffset now) => Volatile.Write(ref _prepareStartTicks, Math.Max(1, now.UtcTicks));

    public void PrepareDone() => Volatile.Write(ref _prepareStartTicks, 0);
}

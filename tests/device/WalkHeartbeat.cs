// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.DeviceTest;

// What the heartbeat reads of the runtime at each beat: the collections of generations 0 to 2, the
// managed heap and the working set, in bytes.
internal readonly record struct WalkHeartbeatReading(int Gen0, int Gen1, int Gen2, long ManagedBytes, long WorkingSetBytes);

// The line that the simulator walk's heartbeat writes each second (WalkHeartbeatThread), and the
// bookkeeping of its ping. Pure: the clock, the reading of the runtime, the post to the UI thread and
// the sink of the lines are given, so Paneport.Core.Tests compiles and tests it.
//
// A walk that stops leaves the question of what the UI thread was doing. The lines answer it from the
// outside: the age of the last ping that the UI thread ran grows while it is blocked or runs away, the
// collection counts show a runaway that allocates or a collection that never ends, and the memory
// figures show growth. The ping is posted only when the one before it has run, so a blocked UI thread
// does not queue hundreds of them.
//
// The line also says where the UI thread stands when a page marked it (WalkMarks): ui-step= names the call
// that it is in, and input-prepare= tells that the Input page's question to GameController is out. The
// marks are read without a lock, so they cost the heartbeat nothing that the UI thread could hold.
//
// Tick runs on the heartbeat's own thread and takes no lock, so that nothing the UI thread or the host
// holds can stop it. Nothing it does may end the app: a failure of the post, of the reading or of the
// sink is kept and shown in a later line (write-failures=), never thrown.
internal sealed class WalkHeartbeat
{
    private const long BytesPerMegabyte = 1024 * 1024;

    private readonly Func<DateTimeOffset> _clock;
    private readonly Action<string> _sink;
    private readonly Func<WalkHeartbeatReading> _read;
    private readonly Action<Action> _post;
    private readonly WalkMarks? _marks;
    private long _lastRanTicks;
    private int _pending;
    private int _writeFailures;

    public WalkHeartbeat(
        Func<DateTimeOffset> clock, Action<string> sink, Func<WalkHeartbeatReading> read, Action<Action> post,
        WalkMarks? marks = null)
    {
        _marks = marks;
        _clock = clock;
        _sink = sink;
        _read = read;
        _post = post;
        _lastRanTicks = clock().UtcTicks;
    }

    // How many beats could not be written, which the next line that is written tells.
    public int WriteFailures => Volatile.Read(ref _writeFailures);

    // One beat: posts the ping when the last one has run, and writes the line.
    public void Tick()
    {
        DateTimeOffset now;
        string line;
        try
        {
            now = _clock();
            PostPing();
            var age = TimeSpan.FromTicks(Math.Max(0, now.UtcTicks - Interlocked.Read(ref _lastRanTicks)));
            var (step, prepareAge) = ReadMarks(now);
            line = Format(now, age, _read(), WriteFailures, step, prepareAge);
        }
        catch (Exception exception)
        {
            line = string.Create(CultureInfo.InvariantCulture, $"{SafeNow().UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff}Z heartbeat-error={exception.GetType().Name}");
        }

        try
        {
            _sink(line);
        }
        catch (Exception)
        {
            _ = Interlocked.Increment(ref _writeFailures);
        }
    }

    private void PostPing()
    {
        if (Interlocked.CompareExchange(ref _pending, 1, 0) != 0)
        {
            return;
        }

        try
        {
            _post(Ran);
        }
        catch (Exception)
        {
            // The ping did not go: the next beat tries again.
            Volatile.Write(ref _pending, 0);
            throw;
        }
    }

    // The ping, on the UI thread: it only stores the time and frees the next ping.
    private void Ran()
    {
        _ = Interlocked.Exchange(ref _lastRanTicks, _clock().UtcTicks);
        Volatile.Write(ref _pending, 0);
    }

    // The marks of the page, read without a lock: a field read each, so a UI thread that is blocked in a marked
    // call cannot hold the heartbeat up.
    private (WalkStep Step, TimeSpan? PrepareAge) ReadMarks(DateTimeOffset now)
    {
        if (_marks is null)
        {
            return (WalkStep.None, null);
        }

        var started = _marks.PrepareStartTicks;
        return (_marks.Step, started == 0 ? null : TimeSpan.FromTicks(Math.Max(0, now.UtcTicks - started)));
    }

    private DateTimeOffset SafeNow()
    {
        try
        {
            return _clock();
        }
        catch (Exception)
        {
            return DateTimeOffset.UnixEpoch;
        }
    }

    // The beats of the heartbeat's thread, on the clock so that the time each one takes does not drift
    // them. The thread has written beat number "beat" (0 at the start of the run) and "elapsed" has passed
    // since that start. It returns the number to write next and how long to wait for it. After a stall of
    // more than an interval the missed beats are skipped, not written in a burst: the number jumps to the
    // beat last due (the wait is zero, so one line is written at once) and the one after it is due on the
    // clock again. A clock that stands still or runs back never skips; an interval of zero or less never
    // waits. Never throws, at any values.
    public static (long NextBeat, TimeSpan Wait, bool Skipped) NextBeat(long beat, TimeSpan interval, TimeSpan elapsed)
    {
        if (interval <= TimeSpan.Zero)
        {
            return (beat, TimeSpan.Zero, false);
        }

        var next = beat == long.MaxValue ? beat : beat + 1;
        var wait = Subtract(Multiply(interval.Ticks, next), elapsed.Ticks);
        if (wait >= -interval.Ticks)
        {
            return (next, TimeSpan.FromTicks(Math.Max(0, wait)), false);
        }

        var due = Math.Max(0, elapsed.Ticks / interval.Ticks);
        var late = Subtract(Multiply(interval.Ticks, due), elapsed.Ticks);
        return (due, TimeSpan.FromTicks(Math.Max(0, late)), true);
    }

    private static long Multiply(long a, long b)
    {
        try
        {
            return checked(a * b);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }

    private static long Subtract(long a, long b)
    {
        try
        {
            return checked(a - b);
        }
        catch (OverflowException)
        {
            return a < 0 ? long.MinValue : long.MaxValue;
        }
    }

    // For example "2026-12-18T01:58:52.123Z ui-age=0.0s gc=12/3/1 managed=45MB ws=312MB". The working
    // set may be 0 where iOS reports none. Only when set, "ui-step=<name>" (the marked call that the UI
    // thread is in, WalkMarks) and "input-prepare=<seconds>s" (the Input page's question to
    // GameController has been out that long) follow the working set; write-failures stays last.
    public static string Format(
        DateTimeOffset time,
        TimeSpan uiAge,
        WalkHeartbeatReading reading,
        int writeFailures,
        WalkStep uiStep = WalkStep.None,
        TimeSpan? inputPrepareAge = null)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{time.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff}Z ui-age={uiAge.TotalSeconds:F1}s "
            + $"gc={reading.Gen0}/{reading.Gen1}/{reading.Gen2} "
            + $"managed={reading.ManagedBytes / BytesPerMegabyte}MB ws={reading.WorkingSetBytes / BytesPerMegabyte}MB");
        var step = WalkMarks.Name(uiStep);
        if (step.Length > 0)
        {
            line += " ui-step=" + step;
        }

        if (inputPrepareAge is { } prepare)
        {
            line += string.Create(CultureInfo.InvariantCulture, $" input-prepare={prepare.TotalSeconds:F1}s");
        }

        return writeFailures > 0 ? line + $" write-failures={writeFailures}" : line;
    }
}

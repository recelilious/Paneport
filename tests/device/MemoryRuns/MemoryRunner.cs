// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// Runs one plan of the memory page on the thread that calls it, and writes each reading, each pressure
// report and each note to the record as it happens. It never throws, and it frees what it wrote before it
// returns, unless iOS closes the app first.
internal sealed class MemoryRunner(IMemoryRunDevice device, MemoryRecordFile record, TimeProvider time)
{
    public const string NoLimit = "Not run: iOS reports no memory limit here, as in the simulator.";

    private const double BytesPerMebibyte = 1024 * 1024;

    // The wait of a fill between two looks at the clock. Even the fastest rate then writes in pieces of 2 MiB.
    private static readonly TimeSpan s_fillWait = TimeSpan.FromMilliseconds(1);

    private readonly long _start = time.GetTimestamp();
    private volatile string? _stop;
    private volatile bool _began;
    private volatile bool _freed;

    // Whether the run has given back what it wrote and only reads on.
    public bool HasFreed => _freed;

    // Ends the run after its current step, for the reason that the record gives. Any thread.
    public void Stop(string reason) => _stop ??= reason;

    // A line in the record beside the readings, such as a trip to the background. Any thread. Before the run
    // has its first line there is nothing that it could belong to.
    public void Note(string text)
    {
        if (_began)
        {
            record.Append(MemoryRunRecord.NoteLine(Milliseconds(), text));
        }
    }

    // Returns what the page says about the end.
    public string Run(MemoryRunPlan plan, string build, Action<MemoryRunReading> progress)
    {
        string end;
        try
        {
            if (Read(0).AvailableMebibytes <= 0)
            {
                return NoLimit;
            }

            record.Begin(MemoryRunRecord.RunLine(plan.Id, time.GetUtcNow(), build));
            _began = true;
            using (device.FollowPressure(
                value => record.Append(MemoryRunRecord.ReportLine(Milliseconds(), value)),
                () => Note("UIKit gave a memory warning")))
            {
                end = Measure(plan, progress);
            }
        }
        catch (Exception exception)
        {
            // The type only: a message may hold a local path.
            end = $"failed with {exception.GetType().Name}";
        }
        finally
        {
            device.Free();
        }

        // Without a first line of its own, an end line would end the run before it in the record.
        if (_began)
        {
            record.Append(MemoryRunRecord.EndLine(Milliseconds(), end));
        }

        return record.Failed ? "The run ended: its record could not be written." : $"The run ended: {end}.";
    }

    private string Measure(MemoryRunPlan plan, Action<MemoryRunReading> progress)
    {
        var canary = plan.Kind == MemoryRunKind.TierCanary ? device.RunTierCanaryAsync() : null;
        try
        {
            return Measure(plan, canary, progress);
        }
        finally
        {
            // The canary cannot be stopped, and the next run must not start beside it.
            _ = canary is null ? 0 : Task.WaitAny(canary);
        }
    }

    private string Measure(MemoryRunPlan plan, Task<string>? canary, Action<MemoryRunReading> progress)
    {
        var course = new MemoryRunCourse(plan);
        var pace = new FillPace(plan.MebibytesPerSecond);
        var written = 0L;
        var nextReading = 0.0;
        while (true)
        {
            if (Milliseconds() >= nextReading)
            {
                var phase = course.Phase;
                var reading = Read(written);
                nextReading = reading.Milliseconds + course.ReadingInterval.TotalMilliseconds;
                record.Append(MemoryRunRecord.ReadingLine(reading));
                progress(reading);
                if (record.Failed)
                {
                    return "the record could not be written";
                }

                if (course.Take(reading) is { } end)
                {
                    return end;
                }

                if (course.Phase != phase)
                {
                    EnterPhase(course.Phase);
                }
            }

            // The canary owns the tier until it returns, so a stop waits for it.
            if (canary is { IsCompleted: true })
            {
                Note(canary.GetAwaiter().GetResult());
                return "the canary ended";
            }

            if (canary is null && _stop is { } reason)
            {
                return reason;
            }

            for (var due = course.Phase == MemoryRunPhase.Filling ? pace.Due(Elapsed(), written) : 0; due > 0 && Milliseconds() < nextReading; due--)
            {
                device.WriteMebibyte();
                written++;
            }

            var untilReading = TimeSpan.FromMilliseconds(Math.Max(0, nextReading - Milliseconds()));
            device.Wait(course.Phase == MemoryRunPhase.Filling && untilReading > s_fillWait ? s_fillWait : untilReading);
        }
    }

    private void EnterPhase(MemoryRunPhase phase)
    {
        if (phase == MemoryRunPhase.Holding)
        {
            Note("at 90 % of the limit; the memory stays for 5 s");
        }
        else if (phase == MemoryRunPhase.Freed)
        {
            device.Free();
            _freed = true;
            Note("the memory is freed; the readings go on for 5 minutes");
        }
    }

    private MemoryRunReading Read(long written)
    {
        var before = time.GetTimestamp();
        var status = device.ReadStatus();
        var cost = time.GetElapsedTime(before);
        return new MemoryRunReading(
            Milliseconds(),
            status.Budget.FootprintBytes / BytesPerMebibyte,
            status.Budget.AvailableBytes / BytesPerMebibyte,
            written,
            cost.TotalMicroseconds,
            status.Pressure,
            status.Thermal);
    }

    private TimeSpan Elapsed() => time.GetElapsedTime(_start);

    private double Milliseconds() => Elapsed().TotalMilliseconds;
}

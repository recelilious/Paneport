// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// The course of a run: its phase and its stop conditions, decided from its readings alone. A stop by the
// tester and the end of the canary are the runner's.
internal sealed class MemoryRunCourse(MemoryRunPlan plan)
{
    // The run that frees its memory stops at 90 % of the limit: past the kernel's warning at 80 %.
    public const double KeptShareOfLimit = 0.1;

    // What a fill may write beyond the limit before it says that iOS does not close the app.
    public const double WrittenBeyondLimit = 1024;

    // At 90 % the run waits, so that a report that comes late still comes before the memory goes.
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(5);

    // How long the readings go on after the memory went, for a report that the pressure is normal again.
    public static readonly TimeSpan FreedTime = TimeSpan.FromMinutes(5);

    // A forgotten watch ends itself, so that its record stays small enough to read.
    public static readonly TimeSpan WatchTime = TimeSpan.FromMinutes(30);

    // After the memory went, the governor's own fast wait is enough.
    private static readonly TimeSpan s_freedInterval = TimeSpan.FromMilliseconds(250);

    private double _phaseStart;
    private double _limit;

    public MemoryRunPhase Phase { get; private set; } = plan.Fills ? MemoryRunPhase.Filling : MemoryRunPhase.Reading;

    public TimeSpan ReadingInterval => Phase == MemoryRunPhase.Freed ? s_freedInterval : plan.ReadingInterval;

    // Takes a reading, may change the phase, and returns why the run ends here, or null when it goes on.
    public string? Take(MemoryRunReading reading)
    {
        var inPhase = TimeSpan.FromMilliseconds(reading.Milliseconds - _phaseStart);
        switch (Phase)
        {
            case MemoryRunPhase.Filling when plan.Kind == MemoryRunKind.FillAndFree:
                if (reading.AvailableMebibytes <= KeptShareOfLimit * reading.LimitMebibytes)
                {
                    Enter(MemoryRunPhase.Holding, reading);
                }

                return null;
            case MemoryRunPhase.Filling:
                // A reading over the limit has no available memory, so its sum is the footprint and grows with
                // it. The highest sum that had some left is the limit that counts.
                _limit = reading.AvailableMebibytes > 0 ? Math.Max(_limit, reading.LimitMebibytes) : _limit;
                return reading.WrittenMebibytes > _limit + WrittenBeyondLimit ? "iOS did not close the app at its limit" : null;
            case MemoryRunPhase.Holding:
                if (inPhase >= HoldTime)
                {
                    Enter(MemoryRunPhase.Freed, reading);
                }

                return null;
            case MemoryRunPhase.Freed:
                return inPhase >= FreedTime ? "done" : null;
            default:
                return plan.Kind == MemoryRunKind.Watch && inPhase >= WatchTime ? "done after 30 minutes" : null;
        }
    }

    private void Enter(MemoryRunPhase phase, MemoryRunReading reading)
    {
        Phase = phase;
        _phaseStart = reading.Milliseconds;
    }
}

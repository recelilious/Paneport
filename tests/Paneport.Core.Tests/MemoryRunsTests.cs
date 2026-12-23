// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Memory;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// The runs of the memory page (tests/device/MemoryRuns/, docs/design/memory.md section 11): the rate of a
// fill, the course of each run, the record with what the page reads from it, and the page itself. A fake
// device keeps the count of the memory and moves a clock when the run waits, so no test writes the memory
// or waits for it.
public sealed class MemoryRunsTests : IDisposable
{
    private const double Limit = 8192;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "paneport-memory-runs-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new();
    private readonly FakeDevice _device;
    private readonly MemoryRecordFile _record;
    private bool _programRuns;

    public MemoryRunsTests()
    {
        _device = new FakeDevice(_clock);
        _record = new MemoryRecordFile(Path.Combine(_folder, MemoryRecordFile.FileName));
    }

    public void Dispose()
    {
        _record.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static MemoryRunPlan Plan(string id) => MemoryRunPlan.All.Single(plan => plan.Id == id);

    private static MemoryRunReading Reading(double milliseconds, double footprint, long written = 0, double limit = Limit, double cost = 5) =>
        new(milliseconds, footprint, Math.Max(0, limit - footprint), written, cost, MemoryPressure.Normal, ThermalState.Nominal);

    private string Run(MemoryRunPlan plan, Action<MemoryRunner, MemoryRunReading>? progress = null)
    {
        MemoryRunner? runner = null;
        runner = new MemoryRunner(_device, _record, _clock);
        return runner.Run(plan, "abc1234", reading => progress?.Invoke(runner, reading));
    }

    // ---- the rate ----

    [Theory]
    [InlineData(100, 10, 0, 1)]
    [InlineData(2000, 10, 0, 20)]
    [InlineData(2000, 1000, 1990, 10)]
    [InlineData(500, 1000, 500, 0)]
    public void AFillWritesWhatItsRateAsksForByNow(int rate, int milliseconds, long written, int expected) =>
        Assert.Equal(expected, new FillPace(rate).Due(TimeSpan.FromMilliseconds(milliseconds), written));

    [Fact]
    public void AFillThatWasHeldUpDoesNotCatchUpInABurst()
    {
        var pace = new FillPace(1000);

        // Two seconds late: a tenth of a second is written, and the rest is dropped for good.
        Assert.Equal(100, pace.Due(TimeSpan.FromSeconds(2), 0));
        Assert.Equal(10, pace.Due(TimeSpan.FromSeconds(2.0105), 100));
    }

    // ---- the course ----

    [Fact]
    public void TheFreeingRunHoldsAtNinetyPercentAndThenFrees()
    {
        var course = new MemoryRunCourse(Plan("fill-free"));

        Assert.Null(course.Take(Reading(0, Limit * 0.85)));
        Assert.Equal(MemoryRunPhase.Filling, course.Phase);
        Assert.Null(course.Take(Reading(1000, Limit * 0.9)));
        Assert.Equal(MemoryRunPhase.Holding, course.Phase);
        Assert.Null(course.Take(Reading(5999, Limit * 0.9)));
        Assert.Equal(MemoryRunPhase.Holding, course.Phase);
        Assert.Null(course.Take(Reading(6000, Limit * 0.9)));
        Assert.Equal(MemoryRunPhase.Freed, course.Phase);
        Assert.Equal(TimeSpan.FromMilliseconds(250), course.ReadingInterval);
        Assert.Null(course.Take(Reading(305_999, 100)));
        Assert.Equal("done", course.Take(Reading(306_000, 100)));
    }

    [Fact]
    public void TheFreeingRunFollowsALimitThatFalls()
    {
        var course = new MemoryRunCourse(Plan("fill-free"));

        Assert.Null(course.Take(Reading(0, 5600)));
        Assert.Equal(MemoryRunPhase.Filling, course.Phase);
        Assert.Null(course.Take(Reading(10, 5600, limit: 6144)));
        Assert.Equal(MemoryRunPhase.Holding, course.Phase);
    }

    [Fact]
    public void AFillGoesOnPastTheLimitAndGivesUpOneGibibyteLater()
    {
        var course = new MemoryRunCourse(Plan("fill-500"));

        Assert.Null(course.Take(Reading(0, 100)));
        Assert.Null(course.Take(Reading(1000, 9000, written: 8900)));
        Assert.Equal(MemoryRunPhase.Filling, course.Phase);
        Assert.Equal("iOS did not close the app at its limit", course.Take(Reading(1100, 9400, written: 9217)));
    }

    // ---- the runner ----

    [Fact]
    public void AFillReachesNinetyPercentAtItsRateFreesAndReadsOn()
    {
        var end = Run(Plan("fill-free"));

        Assert.Equal("The run ended: done.", end);
        Assert.Equal(0, _device.Written);
        var run = Assert.Single(_record.Read());
        Assert.Equal("abc1234", run.Build);
        Assert.Equal("done", run.End?.Text);
        Assert.Equal(2, run.Notes.Count);
        var most = run.Readings.MaxBy(reading => reading.WrittenMebibytes);
        Assert.InRange(most.AvailableMebibytes, (Limit * 0.1) - 10, Limit * 0.1);
        Assert.InRange(most.WrittenMebibytes * 1000 / most.Milliseconds, 490, 505);
        Assert.Equal(FakeDevice.Base, run.Readings[^1].FootprintMebibytes, 1.0);
        Assert.InRange(run.LargestGrowth(250), 120, 130);
    }

    [Fact]
    public void AStopFreesTheMemoryAndSaysWhy()
    {
        var end = Run(Plan("fill-2000"), (runner, reading) =>
        {
            if (reading.WrittenMebibytes > 1000)
            {
                runner.Stop("stopped by the tester");
                runner.Stop("a later reason");
            }
        });

        Assert.Equal("The run ended: stopped by the tester.", end);
        Assert.Equal(0, _device.Written);
        Assert.Equal("stopped by the tester", Assert.Single(_record.Read()).End?.Text);
    }

    [Fact]
    public void AFailureEndsTheRunByItsTypeAndFreesTheMemory()
    {
        _device.FailAfter = 300;

        Assert.Equal("The run ended: failed with InvalidOperationException.", Run(Plan("fill-100")));
        Assert.Equal(0, _device.Written);
    }

    [Fact]
    public void ARunWithoutALimitIsRefusedAndNotRecorded()
    {
        _device.Limit = 0;

        Assert.Equal(MemoryRunner.NoLimit, Run(Plan("fill-100")));
        Assert.Empty(_record.Read());
    }

    [Fact]
    public void ARecordThatCannotBeWrittenEndsTheRun()
    {
        Directory.CreateDirectory(_record.Path);

        Assert.Equal("The run ended: its record could not be written.", Run(Plan("fill-100")));
        Assert.Equal(0, _device.Written);
    }

    [Fact]
    public void ReportsNotesAndTheCanaryGoIntoTheRecord()
    {
        var calls = 0;
        _ = Run(Plan("canary"), (runner, _) =>
        {
            switch (++calls)
            {
                case 1:
                    _device.Report(4);
                    break;
                case 2:
                    _device.Warn();
                    runner.Stop("a stop waits for the canary");
                    break;
                case 3:
                    _device.Canary.SetResult("PASS: 512 MiB");
                    break;
                default:
                    break;
            }
        });

        var run = Assert.Single(_record.Read());
        Assert.Equal(4U, Assert.Single(run.Reports).Value);
        Assert.Equal(["UIKit gave a memory warning", "PASS: 512 MiB"], run.Notes.Select(note => note.Text));
        Assert.Equal("the canary ended", run.End?.Text);
        Assert.False(_device.Followed);
    }

    // ---- the record ----

    [Fact]
    public void ARunThatEndedTheAppSaysWhatItsLastReadingHad()
    {
        MemoryRunReading[] readings =
        [
            Reading(0, 200, 0, cost: 4),
            Reading(1000, 6500, 6300, cost: 6),
            Reading(1250, 6600, 6400, cost: 5),
            Reading(1500, 7200, 7000, cost: 90),
            Reading(1750, 7700, 7500, cost: 5),
            Reading(2000, 8150, 7950, cost: 5),
        ];
        List<string> lines = [MemoryRunRecord.RunLine("fill-2000", new DateTimeOffset(2026, 12, 22, 14, 5, 9, TimeSpan.Zero), "abc1234")];
        lines.AddRange(readings.Select(MemoryRunRecord.ReadingLine));
        lines.Insert(5, MemoryRunRecord.ReportLine(1260, 4));
        lines.Add("r 2010.0 81");

        var run = Assert.Single(MemoryRunRecord.Read(lines));

        Assert.Null(run.End);
        Assert.Equal(readings, run.Readings);
        Assert.Equal(600, run.LargestGrowth(250));
        Assert.Equal(
            """
            Fill at 2000 MiB/s until iOS closes the app, 2026-12-22 14:05:09 UTC, build abc1234
            The app ended during this run. The last reading, at 2.00 s, had a footprint of 8150 MiB and 42 MiB left.
            Limit: 8192 MiB.
            Written: 7950 MiB, 3975 MiB/s on average.
            Passed 80 % of the limit at 1.25 s, 0.75 s before the last reading.
            Passed 1639 MiB left at 1.25 s, 0.75 s before the last reading.
            Passed 1024 MiB left at 1.50 s, 0.50 s before the last reading.
            Passed 512 MiB left at 1.75 s, 0.25 s before the last reading.
            Largest growth: 600 MiB within 250 ms, 7950 MiB within 2000 ms.
            One reading takes 5 us, at most 90 us (6 readings).
            Pressure report 4 (critical) at 1.26 s, with 1592 MiB left.
            """.ReplaceLineEndings("\n"),
            run.Describe());
    }

    [Fact]
    public void ALimitThatMovesIsNamedWithItsTime()
    {
        var lines = new[]
        {
            MemoryRunRecord.RunLine("watch", DateTimeOffset.UnixEpoch, "abc1234"),
            MemoryRunRecord.ReadingLine(Reading(0, 200, limit: 6144)),
            MemoryRunRecord.ReadingLine(Reading(3200, 200)),
            MemoryRunRecord.ReadingLine(Reading(3250, 210)),
            MemoryRunRecord.EndLine(3300, "stopped by the tester"),
        };

        var text = Assert.Single(MemoryRunRecord.Read(lines)).Describe();

        Assert.Contains("Ended after 3.30 s: stopped by the tester.", text, StringComparison.Ordinal);
        Assert.Contains("Limit: 6144 MiB, then 8192 MiB from 3.20 s.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Written:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Passed", text, StringComparison.Ordinal);
        Assert.EndsWith("No pressure report.", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "normal")]
    [InlineData(2, "warning")]
    [InlineData(6, "warning and critical")]
    [InlineData(64, "unknown")]
    public void AReportIsNamedByItsFlags(uint value, string name) => Assert.Equal(name, MemoryRunRecord.NameOf(value));

    [Fact]
    public void TheRunOfALocalBuildIsReadBack()
    {
        const string Stamp = "Not recorded: a local build";
        var run = Assert.Single(MemoryRunRecord.Read([MemoryRunRecord.RunLine("watch", DateTimeOffset.UnixEpoch, Stamp)]));

        Assert.Equal(Stamp, run.Build);
    }

    [Fact]
    public void ARunThatFailsBeforeItsFirstLineLeavesTheRunBeforeItAlone()
    {
        _record.Begin(MemoryRunRecord.RunLine("fill-500", DateTimeOffset.UnixEpoch, "abc1234"));
        _device.OnRead = _ => throw new InvalidOperationException();

        Assert.Equal("The run ended: failed with InvalidOperationException.", Run(Plan("fill-100")));
        Assert.Null(Assert.Single(_record.Read()).End);
    }

    [Fact]
    public void ARunAfterACutOffLineStartsOnALineOfItsOwn()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_record.Path, MemoryRunRecord.RunLine("fill-100", DateTimeOffset.UnixEpoch, "abc1234") + "\nr 10.0 2");

        _record.Begin(MemoryRunRecord.RunLine("fill-500", DateTimeOffset.UnixEpoch, "abc1234"));

        Assert.Equal(["fill-100", "fill-500"], _record.Read().Select(run => run.Id));
    }

    // ---- the page ----

    [Fact]
    public async Task ThePageStartsNothingAndShowsTheRunThatEndedTheApp()
    {
        _record.Begin(MemoryRunRecord.RunLine("fill-500", DateTimeOffset.UnixEpoch, "abc1234"));
        _record.Append(MemoryRunRecord.ReadingLine(Reading(10, 300)));
        var page = Page(out _, out _);

        await page.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Nothing runs.", page.Status);
        Assert.Contains("The app ended during this run.", page.Results, StringComparison.Ordinal);
        Assert.Equal(0, _device.Reads);
    }

    [Fact]
    public async Task ARunKeepsTheScreenOnThenShowsItsRecordAndCanBeExported()
    {
        var page = Page(out var screen, out var shared);
        await page.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal("No run recorded yet.", page.Results);
        await page.ExportCommand.ExecuteAsync(null);
        Assert.Empty(shared);

        await page.StartCommand.ExecuteAsync(Plan("fill-free"));

        Assert.Equal("The run ended: done.", page.Status);
        Assert.StartsWith("Fill to 90 %, then free", page.Results, StringComparison.Ordinal);
        Assert.Equal([true, false], screen);
        Assert.False(page.StopCommand.CanExecute(null));
        await page.ExportCommand.ExecuteAsync(null);
        Assert.Equal([_record.Path], shared);
    }

    [Fact]
    public async Task AFillEndsWhenTheAppLeavesTheScreenAndAWatchOnlyNotesIt()
    {
        var page = Page(out _, out _);
        _device.OnRead = reads =>
        {
            if (reads == 5)
            {
                page.EnteredBackground();
            }
        };

        await page.StartCommand.ExecuteAsync(Plan("fill-100"));

        Assert.Equal("The run ended: the app left the screen.", page.Status);

        // The run that frees its memory goes on through a trip to the background once the memory is gone.
        var filled = false;
        var left = false;
        _device.OnRead = _ =>
        {
            filled |= _device.Written > 0;
            if (filled && _device.Written == 0 && !left)
            {
                left = true;
                page.EnteredBackground();
            }
        };
        await page.StartCommand.ExecuteAsync(Plan("fill-free"));

        Assert.True(left);
        Assert.Equal("The run ended: done.", page.Status);

        var watched = _device.Reads;
        _device.OnRead = reads =>
        {
            if (reads == watched + 20)
            {
                page.EnteredBackground();
                page.EnteredForeground();
            }
        };
        await page.StartCommand.ExecuteAsync(Plan("watch"));

        Assert.Equal("The run ended: done after 30 minutes.", page.Status);
        Assert.Equal(["the app entered the background", "the app came back to the foreground"], _record.Read()[^1].Notes.Select(note => note.Text));
    }

    [Fact]
    public async Task OnlyTheWatchStartsBesideAWindowsProgram()
    {
        var page = Page(out var screen, out _);
        _programRuns = true;

        await page.StartCommand.ExecuteAsync(Plan("fill-100"));

        Assert.StartsWith("Not started: a Windows program is running", page.Status, StringComparison.Ordinal);
        Assert.Equal(0, _device.Reads);
        Assert.Empty(screen);

        await page.StartCommand.ExecuteAsync(Plan("watch"));

        Assert.Equal("watch", Assert.Single(_record.Read()).Id);
    }

    private MemoryViewModel Page(out List<bool> screen, out List<string> shared)
    {
        var screenCalls = new List<bool>();
        var sharedPaths = new List<string>();
        screen = screenCalls;
        shared = sharedPaths;
        return new MemoryViewModel(
            _device,
            _record,
            "abc1234567",
            _clock,
            new FakeUiDispatcher(),
            path =>
            {
                sharedPaths.Add(path);
                return Task.CompletedTask;
            },
            screenCalls.Add,
            () => _programRuns,
            new RecordingLog());
    }

    // The memory as a count, under a limit that nothing enforces.
    private sealed class FakeDevice(ManualClock clock) : IMemoryRunDevice
    {
        public const double Base = 200;

        private const ulong Mebibyte = 1024 * 1024;

        private Action<uint>? _reported;
        private Action? _warned;

        public double Limit { get; set; } = MemoryRunsTests.Limit;

        public int? FailAfter { get; set; }

        public Action<int>? OnRead { get; set; }

        public long Written { get; private set; }

        public int Reads { get; private set; }

        public bool Followed => _reported is not null;

        public TaskCompletionSource<string> Canary { get; } = new();

        public MemoryStatus ReadStatus()
        {
            OnRead?.Invoke(++Reads);
            var footprint = Base + Written;
            var available = Math.Max(0, Limit - footprint);
            return new MemoryStatus(
                new MemoryBudget((ulong)(footprint + available) * Mebibyte, (ulong)available * Mebibyte, (ulong)footprint * Mebibyte, false),
                0,
                0,
                0,
                0,
                MemoryPressure.Normal,
                ThermalState.Nominal);
        }

        public void WriteMebibyte()
        {
            if (Written == FailAfter)
            {
                throw new InvalidOperationException();
            }

            Written++;
        }

        public void Free() => Written = 0;

        public void Wait(TimeSpan time) => clock.Advance(time);

        public Task<string> RunTierCanaryAsync() => Canary.Task;

        public IDisposable FollowPressure(Action<uint> reported, Action warned)
        {
            _reported = reported;
            _warned = warned;
            return new Following(this);
        }

        public void Report(uint value) => _reported!(value);

        public void Warn() => _warned!();

        private sealed class Following(FakeDevice device) : IDisposable
        {
            public void Dispose() => device._reported = null;
        }
    }
}

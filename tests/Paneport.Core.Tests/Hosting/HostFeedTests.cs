// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Hosting;

// The queue between the host event thread and the UI thread: order, the bound on lines, the reports
// of gaps, one posted drain at a time and at most 512 items for each.
public sealed class HostFeedTests
{
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly List<string> _seen = [];
    private readonly List<HostLogEntry> _lines = [];
    private readonly List<int> _batchSizes = [];
    private readonly HostFeed _feed;

    public HostFeedTests()
    {
        _feed = new HostFeed(
            _dispatcher,
            batch =>
            {
                _batchSizes.Add(batch.Count);
                foreach (var line in batch)
                {
                    _lines.Add(line);
                    _seen.Add(line.DroppedLines > 0 ? $"report:{line.Source}:{line.DroppedLines}" : $"line:{line.Text}");
                }
            },
            hostEvent => _seen.Add($"event:{hostEvent.Kind}"));
    }

    [Fact]
    public void LinesAndEventsArriveInTheOrderTheHostSentThem()
    {
        _feed.AddLine(Line("a"));
        _feed.AddLine(Line("b"));
        _feed.AddEvent(new HostEventInfo(3, 0, 1, 0));
        _feed.AddLine(Line("c"));
        _feed.AddEvent(new HostEventInfo(4, 0, 1, 0));

        _dispatcher.RunPending();

        Assert.Equal(["line:a", "line:b", "event:3", "line:c", "event:4"], _seen);
        Assert.Equal([2, 1], _batchSizes);
    }

    [Fact]
    public void NothingIsDeliveredUntilTheUiThreadRunsTheDrain()
    {
        _feed.AddLine(Line("a"));
        _feed.AddEvent(new HostEventInfo(3, 0, 1, 0));

        Assert.Empty(_seen);
        Assert.Equal(1, _dispatcher.Pending);
        Assert.Equal(1, _dispatcher.BackgroundPosts);
    }

    [Fact]
    public void OnlyOneDrainIsPostedWhileItWaits()
    {
        for (var index = 0; index < 1_000; index++)
        {
            _feed.AddLine(Line($"{index}"));
        }

        _feed.AddEvent(new HostEventInfo(3, 0, 1, 0));

        Assert.Equal(1, _dispatcher.Pending);
    }

    [Fact]
    public void ADrainTakesAtMost512ItemsAndPostsAgainForTheRest()
    {
        var queue = new OneAtATimeDispatcher();
        var delivered = new List<int>();
        var feed = new HostFeed(queue, batch => delivered.Add(batch.Count), _ => delivered.Add(-1));
        for (var index = 0; index < 1_300; index++)
        {
            feed.AddLine(Line($"{index}"));
        }

        Assert.Equal(1, queue.Pending);
        queue.RunOne();
        Assert.Equal([512], delivered);
        Assert.Equal(1, queue.Pending);
        queue.RunOne();
        queue.RunOne();
        Assert.Equal([512, 512, 276], delivered);
        Assert.Equal(0, queue.Pending);

        // A new item after the queue ran dry posts a new drain.
        feed.AddLine(Line("later"));
        Assert.Equal(1, queue.Pending);
    }

    [Fact]
    public void ManyItemsKeepTheirOrderAcrossDrains()
    {
        var next = 0;
        for (var round = 0; round < 10; round++)
        {
            for (var index = 0; index < 1_500; index++)
            {
                _feed.AddLine(Line($"{next++}"));
            }

            _dispatcher.RunPending();
        }

        Assert.Equal(15_000, _lines.Count);
        Assert.Equal(Enumerable.Range(0, 15_000).Select(index => $"{index}"), _lines.Select(line => line.Text));
    }

    [Fact]
    public void ALineOverTheBoundIsDroppedAndTheGapIsReportedBeforeTheNextAcceptedLineOfItsSource()
    {
        for (var index = 0; index < HostFeed.LineLimit; index++)
        {
            _feed.AddLine(Line($"{index}"));
        }

        // Five lines of a program's errors find the queue full.
        for (var index = 0; index < 5; index++)
        {
            _feed.AddLine(Line("lost", HostLineSource.GuestErrors, process: 9));
        }

        _dispatcher.RunPending();
        Assert.Equal(HostFeed.LineLimit, _lines.Count);
        Assert.DoesNotContain(_lines, line => line.DroppedLines > 0);

        // Room again: the errors' next line is preceded by its report, and another source's line is not.
        _feed.AddLine(Line("guest", HostLineSource.GuestOutput));
        _feed.AddLine(Line("errors", HostLineSource.GuestErrors, process: 9));
        _dispatcher.RunPending();

        Assert.Equal(["line:guest", "report:GuestErrors:5", "line:errors"], _seen.Skip(HostFeed.LineLimit));
        var report = _lines[HostFeed.LineLimit + 1];
        Assert.Equal("5 lines dropped", report.Text);
        Assert.Equal(LogLevel.Warning, report.Level);
        Assert.Equal(HostLineSource.GuestErrors, report.Source);
        Assert.Equal(9UL, report.Process);
        Assert.Equal(5UL, report.DroppedLines);
    }

    // The native host's own report of 700 lines is worth 700 when it finds the queue full.
    [Fact]
    public void AReportThatFindsTheQueueFullAddsItsCount()
    {
        for (var index = 0; index < HostFeed.LineLimit; index++)
        {
            _feed.AddLine(Line($"{index}", HostLineSource.GuestOutput));
        }

        _feed.AddLine(Line("lost", HostLineSource.GuestOutput));
        _feed.AddLine(Line("700 lines dropped", HostLineSource.GuestOutput) with { DroppedLines = 700 });
        _feed.AddEvent(new HostEventInfo(4, 0, 1, 0));
        _dispatcher.RunPending();

        Assert.Equal(["report:GuestOutput:701", "event:4"], _seen.Skip(HostFeed.LineLimit));
    }

    // A program that floods its output cannot push out the lines that say what went wrong.
    [Fact]
    public void TheHostAndTheRuntimeHaveAReserveAboveTheProgramsBound()
    {
        for (var index = 0; index < HostFeed.LineLimit + 10; index++)
        {
            _feed.AddLine(Line($"{index}", HostLineSource.GuestOutput));
        }

        _feed.AddLine(Line("wine failed", HostLineSource.Runtime));
        _feed.AddEvent(new HostEventInfo(4, 0, 1, 0));
        _dispatcher.RunPending();

        Assert.Equal(["line:wine failed", "report:GuestOutput:10", "event:4"], _seen.Skip(HostFeed.LineLimit));
    }

    [Fact]
    public void AnEventIsPrecededByTheReportsOfEverySourceThatLostLines()
    {
        for (var index = 0; index < HostFeed.LineLimit; index++)
        {
            _feed.AddLine(Line($"{index}"));
        }

        _feed.AddLine(Line("x", HostLineSource.GuestErrors));
        _feed.AddLine(Line("y", HostLineSource.GuestOutput));
        _feed.AddLine(Line("z", HostLineSource.GuestOutput));
        _feed.AddEvent(new HostEventInfo(4, 0, 1, 0));
        _feed.AddEvent(new HostEventInfo(2, 0, 0, 0));

        _dispatcher.RunPending();

        Assert.Equal(["report:GuestOutput:2", "report:GuestErrors:1", "event:4", "event:2"], _seen.Skip(HostFeed.LineLimit));
    }

    [Fact]
    public void EventsAreNeverDropped()
    {
        for (var index = 0; index < HostFeed.LineLimit + 100; index++)
        {
            _feed.AddLine(Line($"{index}"));
            if (index % 500 == 0)
            {
                _feed.AddEvent(new HostEventInfo(3, index, 1, 0));
            }
        }

        for (var index = 0; index < 50; index++)
        {
            _feed.AddEvent(new HostEventInfo(4, index, 1, 0));
        }

        _dispatcher.RunPending();

        Assert.Equal(5 + 50, _seen.Count(item => item.StartsWith("event:", StringComparison.Ordinal)));
    }

    [Fact]
    public void DrainingMakesRoomForMoreLines()
    {
        for (var round = 0; round < 3; round++)
        {
            for (var index = 0; index < HostFeed.LineLimit; index++)
            {
                _feed.AddLine(Line($"{round}-{index}"));
            }

            _dispatcher.RunPending();
        }

        Assert.Equal(3 * HostFeed.LineLimit, _lines.Count);
        Assert.DoesNotContain(_lines, line => line.DroppedLines > 0);
    }

    // A subscriber that throws must not take the rest of the drain with it. The first exception goes
    // on to the dispatcher, which records it, as before; the items after it are delivered first.
    [Fact]
    public void AThrowingLinesCallbackStillDeliversTheItemsAfterIt()
    {
        var seen = new List<string>();
        var first = true;
        var feed = new HostFeed(
            _dispatcher,
            batch =>
            {
                seen.AddRange(batch.Select(line => $"lines:{line.Text}"));
                if (first)
                {
                    first = false;
                    throw new InvalidOperationException("lines");
                }
            },
            hostEvent => seen.Add($"event:{hostEvent.Kind}"));
        feed.AddLine(Line("a"));
        feed.AddLine(Line("b"));
        feed.AddEvent(new HostEventInfo(3, 0, 1, 0));
        feed.AddLine(Line("c"));
        feed.AddEvent(new HostEventInfo(4, 0, 1, 0));

        var thrown = Assert.Throws<InvalidOperationException>(() => _dispatcher.RunPending());

        Assert.Equal("lines", thrown.Message);
        Assert.Equal(["lines:a", "lines:b", "event:3", "lines:c", "event:4"], seen);
        Assert.Equal(0, _dispatcher.Pending);
    }

    [Fact]
    public void AThrowingEventCallbackStillDeliversTheItemsAfterIt()
    {
        var seen = new List<string>();
        var feed = new HostFeed(
            _dispatcher,
            batch => seen.AddRange(batch.Select(line => $"lines:{line.Text}")),
            hostEvent =>
            {
                seen.Add($"event:{hostEvent.Kind}");
                if (hostEvent.Kind == 3)
                {
                    throw new InvalidOperationException("event");
                }
            });
        feed.AddLine(Line("a"));
        feed.AddEvent(new HostEventInfo(3, 0, 1, 0));
        feed.AddLine(Line("b"));
        feed.AddEvent(new HostEventInfo(4, 0, 1, 0));
        feed.AddLine(Line("c"));

        var thrown = Assert.Throws<InvalidOperationException>(() => _dispatcher.RunPending());

        Assert.Equal("event", thrown.Message);
        Assert.Equal(["lines:a", "event:3", "lines:b", "event:4", "lines:c"], seen);
    }

    // Only the first exception of a drain goes on; the later ones do not hide it.
    [Fact]
    public void ADrainThatSeesTwoFailuresRaisesTheFirstAndStillDeliversEverything()
    {
        var seen = new List<string>();
        var feed = new HostFeed(
            _dispatcher,
            batch => seen.AddRange(batch.Select(line => line.Text)),
            hostEvent =>
            {
                seen.Add($"event:{hostEvent.Kind}");
                throw new InvalidOperationException($"event {hostEvent.Kind}");
            });
        feed.AddEvent(new HostEventInfo(3, 0, 1, 0));
        feed.AddLine(Line("a"));
        feed.AddEvent(new HostEventInfo(4, 0, 1, 0));

        var thrown = Assert.Throws<InvalidOperationException>(() => _dispatcher.RunPending());

        Assert.Equal("event 3", thrown.Message);
        Assert.Equal(["event:3", "a", "event:4"], seen);
    }

    // A drain that was cut at the limit and posted again: the failure in the first drain loses nothing
    // of its own rest, and the next drain still runs with the items it was left.
    [Fact]
    public void AFailureInALongDrainKeepsTheRestOfItAndTheNextDrain()
    {
        var queue = new OneAtATimeDispatcher();
        var delivered = new List<string>();
        var first = true;
        var feed = new HostFeed(
            queue,
            batch =>
            {
                delivered.AddRange(batch.Select(line => line.Text));
                if (first)
                {
                    first = false;
                    throw new InvalidOperationException("lines");
                }
            },
            hostEvent => delivered.Add($"event:{hostEvent.Kind}"));
        for (var index = 0; index < HostFeed.DrainLimit - 1; index++)
        {
            feed.AddLine(Line($"{index}"));
        }

        feed.AddEvent(new HostEventInfo(3, 0, 1, 0));
        for (var index = 0; index < 100; index++)
        {
            feed.AddLine(Line($"later{index}"));
        }

        // The first drain's only batch throws; the event after it in the same drain still arrives.
        Assert.Throws<InvalidOperationException>(queue.RunOne);
        Assert.Equal(HostFeed.DrainLimit - 1, delivered.Count - 1);
        Assert.Equal("event:3", delivered[^1]);
        Assert.Equal(1, queue.Pending);

        queue.RunOne();
        Assert.Equal(0, queue.Pending);
        var expected = Enumerable.Range(0, HostFeed.DrainLimit - 1).Select(index => $"{index}")
            .Append("event:3")
            .Concat(Enumerable.Range(0, 100).Select(index => $"later{index}"));
        Assert.Equal(expected, delivered);
    }

    // A producer thread sends numbered lines while the test drains as the UI thread does. Whatever
    // the timing, the lines that arrive are in order, and the lines that arrived plus the ones that
    // the reports count are all the lines that were sent.
    [Fact]
    public void AProducerOnAnotherThreadLosesNothingThatIsNotReported()
    {
        const int Total = 200_000;
        var done = false;
        var producer = new Thread(() =>
        {
            for (var index = 0; index < Total; index++)
            {
                _feed.AddLine(Line($"{index}"));
            }

            Volatile.Write(ref done, true);
        });
        producer.Start();

        while (!Volatile.Read(ref done) || _dispatcher.Pending > 0)
        {
            _dispatcher.RunPending();
        }

        producer.Join();
        _feed.AddEvent(new HostEventInfo(2, 0, 0, 0));
        _dispatcher.RunPending();

        var numbers = _lines.Where(line => line.DroppedLines == 0).Select(line => int.Parse(line.Text, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var dropped = _lines.Where(line => line.DroppedLines > 0).Sum(line => (long)line.DroppedLines);
        Assert.Equal(numbers.OrderBy(number => number), numbers);
        Assert.Equal(Total, numbers.Count + dropped);
    }

    private static HostLogEntry Line(string text, HostLineSource source = HostLineSource.Host, ulong process = 0) =>
        new(LogLevel.Information, 1, text, source, process);

    // A dispatcher that runs one posted action at a time, to see what a single drain does.
    private sealed class OneAtATimeDispatcher : IUiDispatcher
    {
        private readonly Queue<Action> _queue = new();

        public int Pending => _queue.Count;

        public void Post(Action action) => _queue.Enqueue(action);

        public void PostBackground(Action action) => _queue.Enqueue(action);

        public void RunOne() => _queue.Dequeue()();
    }
}

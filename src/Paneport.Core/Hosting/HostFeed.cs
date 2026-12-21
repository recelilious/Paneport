// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Runtime.ExceptionServices;
using Paneport.Core.Logging;

namespace Paneport.Core.Hosting;

/// <summary>
/// The queue between the host event thread and the UI thread: the host's log lines and events in
/// the order the host delivered them, handed to the UI thread in batches.
/// </summary>
/// <remarks>
/// <para>
/// The host event thread adds with <see cref="AddLine"/> and <see cref="AddEvent"/>, which never
/// block for the UI thread. One drain at a time is posted to the UI thread. It takes at most
/// <see cref="DrainLimit"/> items and posts itself again while items are left. Drains are background
/// work of the UI thread, so input and rendering go before the next one even in a flood of lines.
/// </para>
/// <para>
/// The lines waiting are bounded by <see cref="LineLimit"/>, and for lines of the host and the runtime
/// by <see cref="ReserveLines"/> more, so that a program's flood does not hide them. A line over the bound is dropped and
/// counted for its source, and one entry reports the gap where it was: before the next line of that
/// source that is accepted, and before the next event for every source. Events are never dropped.
/// </para>
/// <para>
/// A callback that throws does not lose the rest of its drain: every item is delivered, in order,
/// and then the first exception goes on to the dispatcher, which records it.
/// Later exceptions of the same drain are not raised.
/// </para>
/// </remarks>
internal sealed class HostFeed
{
    /// <summary>The most lines that wait for the UI thread.</summary>
    internal const int LineLimit = 2048;

    /// <summary>How many more lines of the host and the runtime may wait.</summary>
    internal const int ReserveLines = 512;

    /// <summary>The most items that one drain hands over.</summary>
    internal const int DrainLimit = 512;

    private const int SourceCount = 4;

    private readonly IUiDispatcher _dispatcher;
    private readonly Action<IReadOnlyList<HostLogEntry>> _onLines;
    private readonly Action<HostEventInfo> _onEvent;
    private readonly Lock _lock = new();
    private readonly Queue<Item> _items = new();
    private readonly ulong[] _dropped = new ulong[SourceCount];
    private readonly ulong[] _droppedProcess = new ulong[SourceCount];
    private int _waitingLines;
    private bool _scheduled;

    /// <summary>Creates the queue.</summary>
    /// <param name="dispatcher">Runs the drains on the UI thread.</param>
    /// <param name="onLines">Gets a batch of lines, on the UI thread.</param>
    /// <param name="onEvent">Gets an event, on the UI thread.</param>
    internal HostFeed(IUiDispatcher dispatcher, Action<IReadOnlyList<HostLogEntry>> onLines, Action<HostEventInfo> onEvent)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(onLines);
        ArgumentNullException.ThrowIfNull(onEvent);
        _dispatcher = dispatcher;
        _onLines = onLines;
        _onEvent = onEvent;
    }

    /// <summary>Adds a line, or drops it when too many wait. Host event thread.</summary>
    /// <param name="line">The line.</param>
    internal void AddLine(HostLogEntry line)
    {
        var post = false;
        lock (_lock)
        {
            var source = SlotOf(line.Source);
            var guest = line.Source is HostLineSource.GuestOutput or HostLineSource.GuestErrors;
            if (_waitingLines >= (guest ? LineLimit : LineLimit + ReserveLines))
            {
                // A report of the host's own stands for the lines that it counts.
                _dropped[source] += Math.Max(line.DroppedLines, 1UL);
                _droppedProcess[source] = line.Process;
                return;
            }

            // The report goes before the first line that comes after the gap.
            if (_dropped[source] > 0)
            {
                _items.Enqueue(new Item(false, true, ReportOf(source), default));
            }

            _items.Enqueue(new Item(false, false, line, default));
            _waitingLines++;
            post = Schedule();
        }

        if (post)
        {
            _dispatcher.PostBackground(Drain);
        }
    }

    /// <summary>Adds an event, after the reports of the gaps before it. Host event thread.</summary>
    /// <param name="hostEvent">The event.</param>
    internal void AddEvent(HostEventInfo hostEvent)
    {
        bool post;
        lock (_lock)
        {
            for (var source = 0; source < SourceCount; source++)
            {
                if (_dropped[source] > 0)
                {
                    _items.Enqueue(new Item(false, true, ReportOf(source), default));
                }
            }

            _items.Enqueue(new Item(true, false, default, hostEvent));
            post = Schedule();
        }

        if (post)
        {
            _dispatcher.PostBackground(Drain);
        }
    }

    private static int SlotOf(HostLineSource source) =>
        (int)source is >= 0 and < SourceCount ? (int)source : (int)HostLineSource.Host;

    // Called with the lock held. True when the caller must post a drain: none is scheduled yet.
    private bool Schedule()
    {
        if (_scheduled)
        {
            return false;
        }

        _scheduled = true;
        return true;
    }

    // Called with the lock held; takes the count of the source.
    private HostLogEntry ReportOf(int source)
    {
        var count = _dropped[source];
        var process = _droppedProcess[source];
        _dropped[source] = 0;
        _droppedProcess[source] = 0;
        return new HostLogEntry(
            LogLevel.Warning,
            0,
            string.Create(CultureInfo.InvariantCulture, $"{count} lines dropped"),
            (HostLineSource)source,
            process,
            false,
            count);
    }

    // Runs on the UI thread.
    private void Drain()
    {
        List<Item> taken = [];
        bool again;
        lock (_lock)
        {
            while (taken.Count < DrainLimit && _items.TryDequeue(out var item))
            {
                if (!item.IsEvent && !item.IsReport)
                {
                    _waitingLines--;
                }

                taken.Add(item);
            }

            again = _items.Count > 0;
            _scheduled = again;
        }

        if (again)
        {
            _dispatcher.PostBackground(Drain);
        }

        // Consecutive lines go out as one batch; an event ends the batch, so the order holds.
        // A callback that throws does not take the rest of the drain with it: the items are no longer
        // in the queue, so each is still delivered, and the first exception goes on to the
        // dispatcher once the drain is done.
        List<HostLogEntry> batch = [];
        ExceptionDispatchInfo? failure = null;
        foreach (var item in taken)
        {
            if (!item.IsEvent)
            {
                batch.Add(item.Line);
                continue;
            }

            Flush(batch, ref failure);
            try
            {
                _onEvent(item.Event);
            }
            catch (Exception exception)
            {
                failure ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        Flush(batch, ref failure);
        failure?.Throw();
    }

    private void Flush(List<HostLogEntry> batch, ref ExceptionDispatchInfo? failure)
    {
        if (batch.Count == 0)
        {
            return;
        }

        var lines = batch.ToArray();
        batch.Clear();
        try
        {
            _onLines(lines);
        }
        catch (Exception exception)
        {
            failure ??= ExceptionDispatchInfo.Capture(exception);
        }
    }

    private readonly record struct Item(bool IsEvent, bool IsReport, HostLogEntry Line, HostEventInfo Event);
}

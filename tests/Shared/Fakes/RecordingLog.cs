// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Tests.Fakes;

// A log that records its lines, so that a test can check what was written and what was not. It
// records the bound of each flush too, and what the flush gives back.
internal sealed class RecordingLog : IFlushableLog
{
    private readonly Lock _lock = new();
    private readonly List<LogLine> _lines = [];
    private readonly List<TimeSpan> _flushBounds = [];

    public IReadOnlyList<LogLine> Lines
    {
        get
        {
            lock (_lock)
            {
                return [.. _lines];
            }
        }
    }

    public IReadOnlyList<TimeSpan> FlushBounds
    {
        get
        {
            lock (_lock)
            {
                return [.. _flushBounds];
            }
        }
    }

    // What Flush returns.
    public bool FlushResult { get; set; } = true;

    public void Write(LogLevel level, string source, string message)
    {
        lock (_lock)
        {
            _lines.Add(new LogLine(level, source, message));
        }
    }

    public bool Flush(TimeSpan bound)
    {
        lock (_lock)
        {
            _flushBounds.Add(bound);
        }

        return FlushResult;
    }
}

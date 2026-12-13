// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.DeviceTest;

// The last few input events that the host gave back on the Input page, and how many its full queue
// dropped (docs/design/input.md section 11). Pure, which Paneport.Core.Tests compiles too.
internal sealed class InputEventLog
{
    public const int Capacity = 12;

    private readonly InputEvent[] _ring = new InputEvent[Capacity];
    private int _next;
    private int _count;

    public long Dropped { get; private set; }

    public int Count => _count;

    // Keeps the event, and forgets the oldest one when twelve are kept.
    public void Add(InputEvent inputEvent)
    {
        _ring[_next] = inputEvent;
        _next = (_next + 1) % Capacity;
        _count = Math.Min(_count + 1, Capacity);
    }

    // Counts the events that the host's queue dropped since the last read.
    public void AddDropped(uint lost) => Dropped += lost;

    // The kept events, the newest first.
    public IReadOnlyList<InputEvent> Newest()
    {
        var events = new List<InputEvent>(_count);
        for (var back = 1; back <= _count; back++)
        {
            events.Add(_ring[(_next - back + Capacity) % Capacity]);
        }

        return events;
    }

    public void Clear()
    {
        _next = 0;
        _count = 0;
        Dropped = 0;
    }
}

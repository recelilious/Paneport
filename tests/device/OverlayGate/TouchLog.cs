// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.DeviceTest;

// The touch log of the gate page: one line for each touch, with its number, its owner and its
// latest phase, newest touch first, and no more lines than the capacity (L2 steps 6 to 9).
internal sealed class TouchLog
{
    private readonly List<Entry> _entries = [];
    private int _capacity;
    private IReadOnlyList<string> _lines = [];

    public TouchLog(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
    }

    public int Capacity
    {
        get => _capacity;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _capacity = value;
            if (_entries.Count > value)
            {
                _entries.RemoveRange(value, _entries.Count - value);
                Rebuild();
            }
        }
    }

    public IReadOnlyList<string> Lines => _lines;

    // Records a report of a touch. Returns true when the lines changed: a drag's many moved
    // reports change nothing after the first.
    public bool Update(long id, TouchOwner owner, TouchPhase phase)
    {
        var line = Describe(id, owner, phase);
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Id != id)
            {
                continue;
            }

            if (_entries[i].Line == line)
            {
                return false;
            }

            _entries[i] = new Entry(id, line);
            Rebuild();
            return true;
        }

        _entries.Insert(0, new Entry(id, line));
        if (_entries.Count > _capacity)
        {
            _entries.RemoveAt(_entries.Count - 1);
        }

        Rebuild();
        return true;
    }

    public void Clear()
    {
        _entries.Clear();
        Rebuild();
    }

    public static string Describe(long id, TouchOwner owner, TouchPhase phase) =>
        $"#{id} {(owner == TouchOwner.GameView ? "game view" : "overlay")} {phase}";

    private void Rebuild() => _lines = [.. _entries.Select(entry => entry.Line)];

    private readonly record struct Entry(long Id, string Line);
}

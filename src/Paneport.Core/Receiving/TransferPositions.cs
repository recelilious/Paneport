// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Receiving;

// How much of each file of a list has arrived. The files laid end to end make one line of bytes; At is the place
// of the next missing byte in it, and Until how far parts may go from there without meeting a file that has
// something. The sums are kept up by each write, so that a list of many files costs no time while it arrives.
internal sealed class TransferPositions
{
    private readonly long[] _starts;
    private readonly long[] _have;

    // The length on the disk, which is more than what has arrived where bytes are taken again.
    private readonly long[] _held;

    // The first file that misses something, and the first one behind it that has something.
    private int _current;
    private int _end;
    private long _heldSum;

    internal TransferPositions(TransferList list)
    {
        List = list;
        var count = list.Files.Count;
        _starts = new long[count + 1];
        for (var i = 0; i < count; i++)
        {
            _starts[i + 1] = _starts[i] + list.Files[i].Size;
        }

        _have = new long[count];
        _held = new long[count];
        Refresh();
    }

    internal TransferList List { get; }

    internal long Total => _starts[^1];

    internal long Have { get; private set; }

    internal long At => _current < _have.Length ? _starts[_current] + _have[_current] : Total;

    internal long Until => _current < _have.Length ? _starts[_end] : Total;

    // The bytes that take room on the phone once they arrive.
    internal long Unwritten => Total - _heldSum;

    // The files with bytes that are not on the disk yet.
    internal int Absent { get; private set; }

    // Not a byte of any file is on the disk. Have can be 0 without that, where bytes are taken again.
    internal bool HoldsNothing => _heldSum == 0;

    internal long StartOf(int index) => _starts[index];

    internal long HaveOf(int index) => _have[index];

    // The file that holds a place of the line. Empty files hold none.
    internal int FileAt(long position)
    {
        var index = Array.BinarySearch(_starts, position);
        if (index < 0)
        {
            return ~index - 1;
        }

        while (_starts[index + 1] == position)
        {
            index++;
        }

        return index;
    }

    // Says what is there of a file. Refresh has to follow.
    internal void Set(int index, long have, long held)
    {
        _have[index] = have;
        _held[index] = held;
    }

    internal void Refresh()
    {
        Have = 0;
        _heldSum = 0;
        Absent = 0;
        for (var i = 0; i < _have.Length; i++)
        {
            Have += _have[i];
            _heldSum += _held[i];
            if (_held[i] == 0 && List.Files[i].Size > 0)
            {
                Absent++;
            }
        }

        _current = 0;
        _end = 0;
        Settle();
    }

    // A write reached this place of a file.
    internal void Wrote(int index, long end)
    {
        Have += end - _have[index];
        _have[index] = end;
        if (end > _held[index])
        {
            if (_held[index] == 0)
            {
                Absent--;
            }

            _heldSum += end - _held[index];
            _held[index] = end;
        }

        Settle();
    }

    // Takes the last bytes of the files as missing, the newest file first. Nothing on the disk changes.
    internal void TakeAgain(IEnumerable<int> newestFirst, long bytes)
    {
        foreach (var index in newestFirst)
        {
            if (bytes <= 0)
            {
                break;
            }

            var taken = Math.Min(bytes, _have[index]);
            bytes -= taken;
            _have[index] -= taken;
        }

        Refresh();
    }

    // Moves At on to the next byte that is missing.
    private void Settle()
    {
        while (_current < _have.Length && _have[_current] >= List.Files[_current].Size)
        {
            _current++;
        }

        // Within the run of files that At was in, Until stays where it is.
        if (_current >= _end)
        {
            _end = Math.Min(_current + 1, _have.Length);
            while (_end < _have.Length && _have[_end] == 0)
            {
                _end++;
            }
        }
    }
}

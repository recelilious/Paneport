// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// How many MiB a fill has to write now to keep its rate. A fill that fell behind, because the system
// held it up, does not catch up in a burst above its rate: what is late by more than a tenth of a second
// is dropped, and the record shows the rate that was reached.
internal sealed class FillPace(int mebibytesPerSecond)
{
    private const double MaxLateSeconds = 0.1;

    private readonly double _maxLate = Math.Max(1, mebibytesPerSecond * MaxLateSeconds);
    private double _dropped;

    public int Due(TimeSpan elapsed, long written)
    {
        var late = (mebibytesPerSecond * elapsed.TotalSeconds) - _dropped - written;
        if (late > _maxLate)
        {
            _dropped += late - _maxLate;
            late = _maxLate;
        }

        return Math.Max(0, (int)late);
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Sessions;

namespace Paneport.DeviceTest.NativePages;

// A game of the samples draws 60 frames a second, by the clock that the samples put forward.
internal sealed class SampleFrames(SamplePhone phone) : IFrameSource
{
    private const int Rate = 60;
    private readonly long _start = phone.GetTimestamp();

    public FrameRead Read(ulong from, ulong[] timesNs)
    {
        var total = (ulong)(phone.GetElapsedTime(_start).TotalSeconds * Rate);
        var first = Math.Min(from, total);
        var count = (int)Math.Min(total - first, (ulong)timesNs.Length);
        for (var index = 0; index < count; index++)
        {
            timesNs[index] = (first + (ulong)index) * 1_000_000_000 / Rate;
        }

        return new FrameRead(count, first, total);
    }

    public FrameLimit ReadLimit() => phone.Limit;

    public void SetHeatCaps(HeatCaps caps)
    {
    }
}

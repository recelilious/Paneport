// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Sessions;

namespace Paneport.Tests.Fakes;

// The host's ring of present times as a list that a test appends to. It keeps the last Capacity
// times, as the host does.
internal sealed class FakeFrameSource : IFrameSource
{
    private readonly List<ulong> _times = [];
    private ulong _clock = 1_000_000_000;

    public int Capacity { get; set; } = 8192;

    public string? Failure { get; set; }

    public FrameLimit Limit { get; set; }

    public string? LimitFailure { get; set; }

    public FrameLimit ReadLimit() =>
        LimitFailure is null ? Limit : throw new NativeHostException(LimitFailure, "The test fails the call.", null);

    // Every table of heat caps that was set, the newest last.
    public List<HeatCaps> HeatCaps { get; } = [];

    public string? HeatFailure { get; set; }

    public void SetHeatCaps(HeatCaps caps)
    {
        if (HeatFailure is not null)
        {
            throw new NativeHostException(HeatFailure, "The test fails the call.", null);
        }

        HeatCaps.Add(caps);
    }

    // Presents one frame after each of the intervals, in milliseconds.
    public void Present(params double[] milliseconds)
    {
        foreach (var interval in milliseconds)
        {
            _clock += (ulong)Math.Round(interval * 1_000_000);
            _times.Add(_clock);
        }
    }

    public void PresentMany(int count, double milliseconds)
    {
        for (var index = 0; index < count; index++)
        {
            Present(milliseconds);
        }
    }

    public FrameRead Read(ulong from, ulong[] timesNs)
    {
        if (Failure is not null)
        {
            throw new NativeHostException(Failure, "The test fails the call.", null);
        }

        var total = (ulong)_times.Count;
        var oldest = total > (ulong)Capacity ? total - (ulong)Capacity : 0;
        var first = Math.Max(from, oldest);
        var count = 0;
        for (var number = first; number < total && count < timesNs.Length; number++)
        {
            timesNs[count++] = _times[(int)number];
        }

        return new FrameRead(count, first, total);
    }
}

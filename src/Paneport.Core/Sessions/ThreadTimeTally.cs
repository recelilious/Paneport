// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// Takes readings of the threads' processor times one after the other and gives the time that each
/// group used between two of them.
/// </summary>
public sealed class ThreadTimeTally
{
    // The time of each thread of the last reading; null before the baseline.
    private Dictionary<ulong, ulong>? _last;

    /// <summary>Forgets the last reading, so that the next one is a baseline.</summary>
    public void Reset() => _last = null;

    /// <summary>
    /// Takes a reading. A thread that the reading before did not have started since then, so all its time
    /// counts. A thread that is gone counts nothing, and so does a time that fell.
    /// </summary>
    /// <param name="reading">The threads as they are now.</param>
    /// <returns>What the groups used since the reading before, or null for the baseline.</returns>
    public ThreadTimeUse? Add(IReadOnlyList<ThreadTime> reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var times = new Dictionary<ulong, ulong>(reading.Count);
        var groups = new ulong[(int)ThreadTimeGroup.Host + 1];
        ulong busiest = 0;
        foreach (var thread in reading)
        {
            times[thread.Thread] = thread.CpuNs;
            if (_last is null)
            {
                continue;
            }

            var before = _last.GetValueOrDefault(thread.Thread);
            var used = thread.CpuNs > before ? thread.CpuNs - before : 0;
            var group = Enum.IsDefined(thread.Group) ? thread.Group : ThreadTimeGroup.Other;
            groups[(int)group] += used;
            if (group is ThreadTimeGroup.GuestHighest or ThreadTimeGroup.Guest)
            {
                busiest = Math.Max(busiest, used);
            }
        }

        var baseline = _last is null;
        _last = times;
        return baseline
            ? null
            : new ThreadTimeUse(
                groups[(int)ThreadTimeGroup.Wineserver],
                groups[(int)ThreadTimeGroup.DxmtEncode],
                groups[(int)ThreadTimeGroup.DxmtFinish],
                groups[(int)ThreadTimeGroup.GuestHighest],
                groups[(int)ThreadTimeGroup.Guest],
                busiest,
                groups[(int)ThreadTimeGroup.Main],
                groups[(int)ThreadTimeGroup.Host],
                groups[(int)ThreadTimeGroup.Other]);
    }
}

/// <summary>The processor time that each group used between two readings, in nanoseconds.</summary>
/// <param name="Server">The wineserver's thread.</param>
/// <param name="Encode">DXMT's encode thread.</param>
/// <param name="Finish">DXMT's finish thread.</param>
/// <param name="GuestHighest">The other guest threads of the highest class of service.</param>
/// <param name="Guest">All other guest threads.</param>
/// <param name="Busiest">
/// The single thread of <paramref name="GuestHighest"/> and <paramref name="Guest"/> that used the most. Its
/// time is in its group's too.
/// </param>
/// <param name="Main">The main thread.</param>
/// <param name="Host">The host's other threads.</param>
/// <param name="Other">The rest.</param>
public readonly record struct ThreadTimeUse(
    ulong Server,
    ulong Encode,
    ulong Finish,
    ulong GuestHighest,
    ulong Guest,
    ulong Busiest,
    ulong Main,
    ulong Host,
    ulong Other);

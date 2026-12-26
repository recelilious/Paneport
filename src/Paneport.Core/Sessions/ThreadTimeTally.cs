// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// Takes readings of the threads' processor times one after the other and gives the time that each
/// group used between two of them.
/// </summary>
public sealed class ThreadTimeTally
{
    private const int TopThreads = 5;

    // Less would be written as 0 milliseconds.
    private const ulong LeastListedNs = 50_000;

    // The number of each thread that was ever listed, by the system's identifier.
    private readonly Dictionary<ulong, int> _numbers = [];

    // The time of each thread of the last reading; null before the baseline.
    private Dictionary<ulong, ulong>? _last;

    /// <summary>
    /// Forgets the last reading, so that the next one is a baseline. The threads keep their numbers; a new
    /// session takes a new tally.
    /// </summary>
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
        var guests = new List<(ulong Used, ulong Thread, string Name)>();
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
                if (used >= LeastListedNs)
                {
                    guests.Add((used, thread.Thread, thread.Name));
                }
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
                groups[(int)ThreadTimeGroup.Other],
                Top(guests));
    }

    // The busiest of the guest threads, most time first and the older thread first among equals. A thread
    // gets its number when it is first listed here.
    private List<BusyThread> Top(List<(ulong Used, ulong Thread, string Name)> guests)
    {
        var top = new List<BusyThread>(TopThreads);
        foreach (var (used, thread, name) in guests.OrderByDescending(guest => guest.Used).ThenBy(guest => guest.Thread).Take(TopThreads))
        {
            if (!_numbers.TryGetValue(thread, out var number))
            {
                number = _numbers.Count + 1;
                _numbers.Add(thread, number);
            }

            top.Add(new BusyThread(number, name, used));
        }

        return top;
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
/// <param name="Top">
/// Up to five threads of <paramref name="GuestHighest"/> and <paramref name="Guest"/> one by one, the busiest
/// first; their time is in their group's too.
/// </param>
public readonly record struct ThreadTimeUse(
    ulong Server,
    ulong Encode,
    ulong Finish,
    ulong GuestHighest,
    ulong Guest,
    ulong Busiest,
    ulong Main,
    ulong Host,
    ulong Other,
    IReadOnlyList<BusyThread> Top);

/// <summary>The processor time of one guest thread between two readings.</summary>
/// <param name="Number">The thread's number in this session, from 1, which it keeps.</param>
/// <param name="Name">The thread's name, or empty when it has none that may be recorded.</param>
/// <param name="CpuNs">The time that the thread used, in nanoseconds.</param>
public readonly record struct BusyThread(int Number, string Name, ulong CpuNs);

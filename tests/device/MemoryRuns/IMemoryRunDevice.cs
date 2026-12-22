// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Memory;

namespace Paneport.DeviceTest;

// What a run asks of the device. The tests stand in for it.
internal interface IMemoryRunDevice
{
    // The governor's reading (pp_memory_get_status).
    MemoryStatus ReadStatus();

    // Writes one MiB of memory that was not written before.
    void WriteMebibyte();

    // Gives back everything that was written.
    void Free();

    void Wait(TimeSpan time);

    // Runs the canary of the memory tier on another thread, and returns its result as one line.
    Task<string> RunTierCanaryAsync();

    // Reports, on any thread, each value of libdispatch's memory pressure source, and each memory warning
    // of UIKit, until the returned object is disposed.
    IDisposable FollowPressure(Action<uint> reported, Action warned);
}

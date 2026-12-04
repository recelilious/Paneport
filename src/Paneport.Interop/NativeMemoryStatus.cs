// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_memory_status_t of paneport/memory.h.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeMemoryStatus
{
    public uint StructSize;
    public byte GameModeLevelReached;
    public uint PressureLevel;
    public uint ThermalState;
    public uint SampleIntervalMs;
    public uint SampleCount;
    public ulong LimitBytes;
    public ulong AvailableBytes;
    public ulong FootprintBytes;
    public ulong PeakFootprintBytes;
    public ulong HighestLimitBytes;
    public ulong JitPoolBytes;
    public ulong PhysicalMemoryBytes;
}

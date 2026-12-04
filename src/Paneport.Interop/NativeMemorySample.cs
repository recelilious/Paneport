// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_memory_sample_t of paneport/memory.h.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeMemorySample
{
    public uint StructSize;
    public uint PressureLevel;
    public uint ThermalState;
    public byte GameModeLevelReached;
    public ulong ElapsedMs;
    public ulong LimitBytes;
    public ulong AvailableBytes;
    public ulong FootprintBytes;
}

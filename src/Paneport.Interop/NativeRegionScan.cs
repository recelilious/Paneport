// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_test_region_scan_t of paneport/testing.h.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeRegionScan
{
    public uint StructSize;
    public uint Kept;
    public ulong Regions;
    public ulong Findings;
    public ulong MaxBothRegions;
    public ulong MaxBothBytes;
}

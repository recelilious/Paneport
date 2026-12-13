// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_test_region_range_t of paneport/testing.h.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeRegionRange
{
    public uint StructSize;
    public uint Protection;
    public uint MaxProtection;
    public uint Reserved;
    public ulong Start;
    public ulong Size;
}

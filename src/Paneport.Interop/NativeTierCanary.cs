// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_test_memory_tier_canary_t of paneport/testing.h, which version 1.11 added.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeTierCanary
{
    public uint StructSize;
    public uint Commits;
    public ulong Bytes;
    public ulong MismatchedPages;
    public ulong FootprintBeforeBytes;
    public ulong FootprintFilledBytes;
    public ulong FootprintAfterBytes;
    public ulong AllocatedBytes;
    public ulong MappedAfterBytes;
}

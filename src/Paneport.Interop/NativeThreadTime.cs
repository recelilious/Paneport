// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_thread_time_t of paneport/threads.h.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeThreadTime
{
    public uint StructSize;
    public uint Group;
    public ulong Thread;
    public ulong CpuNs;

    // Version 1.26 appended this.
    public ThreadNameBytes Name;
}

// The char name[PP_THREAD_TIME_NAME_SIZE] of pp_thread_time_t: UTF-8, NUL-terminated.
[InlineArray(Size)]
internal struct ThreadNameBytes
{
    public const int Size = 40;

    private byte _first;
}

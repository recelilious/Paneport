// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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
}

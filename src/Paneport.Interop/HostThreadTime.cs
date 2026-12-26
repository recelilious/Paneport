// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The processor time of one thread of the process (<c>pp_thread_time_t</c>). Version 1.24 of the
/// interface added it.
/// </summary>
/// <param name="Group">The group of the thread. A group that these bindings do not know is <see cref="HostThreadGroup.Other"/>.</param>
/// <param name="Thread">The system's identifier of the thread, which is never reused while the process runs.</param>
/// <param name="CpuNs">The user and system time of the thread since it started, in nanoseconds.</param>
/// <param name="Name">
/// The name of a guest or translator thread when it is on the host's fixed list of the names that the threads of
/// Wine, its bundled libraries and DXMT give themselves, which version 1.26 added; otherwise empty. A program's own
/// names never cross.
/// </param>
public readonly record struct HostThreadTime(HostThreadGroup Group, ulong Thread, ulong CpuNs, string Name);

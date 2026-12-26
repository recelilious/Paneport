// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// The processor time that each thread of the process has used (<c>pp_threads_read_times</c>). The
/// iOS head implements it over Paneport.Interop.
/// </summary>
public interface IThreadTimeSource
{
    /// <summary>Reads every thread once.</summary>
    /// <returns>One entry for each thread, in no particular order.</returns>
    /// <exception cref="Hosting.NativeHostException">The host refused the call, or is too old for it.</exception>
    IReadOnlyList<ThreadTime> Read();
}

/// <summary>The group of a thread of the process (docs/design/native-host.md section 13).</summary>
public enum ThreadTimeGroup
{
    /// <summary>No group knows the thread.</summary>
    Other,

    /// <summary>The wineserver's thread.</summary>
    Wineserver,

    /// <summary>DXMT's thread that encodes the frames.</summary>
    DxmtEncode,

    /// <summary>DXMT's thread that finishes the frames.</summary>
    DxmtFinish,

    /// <summary>Another guest thread of the highest class of service.</summary>
    GuestHighest,

    /// <summary>Every other guest thread.</summary>
    Guest,

    /// <summary>The process's main thread.</summary>
    Main,

    /// <summary>A thread that the host itself started, except the wineserver's.</summary>
    Host,
}

/// <summary>The processor time of one thread.</summary>
/// <param name="Group">The group of the thread.</param>
/// <param name="Thread">The thread's identifier, which is never used again while the process runs.</param>
/// <param name="CpuNs">The time that the thread has used since it started, in nanoseconds.</param>
/// <param name="Name">
/// The name of a guest thread when it is one that the threads of Wine, its bundled libraries and DXMT
/// give themselves; otherwise empty.
/// </param>
public readonly record struct ThreadTime(ThreadTimeGroup Group, ulong Thread, ulong CpuNs, string Name = "");

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The group of a thread of the process (<c>PP_THREAD_GROUP_</c> values of
/// <c>paneport/threads.h</c>). Version 1.24 of the interface added it.
/// </summary>
public enum HostThreadGroup
{
    /// <summary>No group knows the thread: threads of .NET, of Metal and of libdispatch, for example.</summary>
    Other = 0,

    /// <summary>The wineserver's thread.</summary>
    Wineserver = 1,

    /// <summary>DXMT's thread that encodes the frames.</summary>
    DxmtEncode = 2,

    /// <summary>DXMT's thread that finishes the frames.</summary>
    DxmtFinish = 3,

    /// <summary>Another guest thread of the highest class of service.</summary>
    GuestHighest = 4,

    /// <summary>Every other guest thread.</summary>
    Guest = 5,

    /// <summary>The process's main thread.</summary>
    Main = 6,

    /// <summary>A thread that the host itself started, except the wineserver's.</summary>
    Host = 7,
}

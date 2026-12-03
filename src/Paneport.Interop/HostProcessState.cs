// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>The states of a process of the session (<c>PP_PROCESS_</c> values of <c>paneport/session.h</c>).</summary>
public enum HostProcessState
{
    /// <summary>The launch is starting the process; the program has not run yet (<c>PP_PROCESS_STARTING</c>).</summary>
    Starting = 1,

    /// <summary>The program runs (<c>PP_PROCESS_RUNNING</c>).</summary>
    Running = 2,

    /// <summary>The process ended, and the exit code is set (<c>PP_PROCESS_EXITED</c>).</summary>
    Exited = 3,
}

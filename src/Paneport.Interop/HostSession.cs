// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The session and process groups of the host interface (<c>paneport/session.h</c>, C-0005
/// section 2): the launch's one Wine session, the Windows program that the host launches in it, and
/// since version 1.23 the programs that its processes start. A launch runs at most one session, and
/// a session that ended cannot start again. Each call turns a failed status into a
/// <see cref="HostException"/>.
/// </summary>
/// <remarks>
/// There is no session-started event: the session runs once <see cref="Start"/> returned. The
/// process's standard output and standard error, line by line, and the runtime's own lines
/// arrive through the log handler of <see cref="NativeHost.SetLogHandler"/>, with the sources
/// <see cref="HostLogSource.GuestOutput"/>, <see cref="HostLogSource.GuestErrors"/> and
/// <see cref="HostLogSource.Runtime"/>. The events below arrive through the event handler of
/// the host, on its event thread. The end of the launched program is not the end of the session
/// when that program started another one: the session goes on until its last program that is
/// neither a helper nor the Dock host has ended, and <see cref="SessionEndedEvent"/> says so.
/// </remarks>
public static class HostSession
{
    /// <summary>
    /// The kind of the event that reports the end of the session (<c>PP_EVENT_SESSION_ENDED</c>).
    /// Its handle is 0, its code is 0, or the negative status that ended the session, and
    /// <see cref="HostEvent.LeftBehind"/> counts the processes that were left behind. It comes once,
    /// after the events of every process.
    /// </summary>
    public const uint SessionEndedEvent = 2;

    /// <summary>
    /// The kind of the event that reports that a process finished its start and runs the program
    /// (<c>PP_EVENT_PROCESS_STARTED</c>). Its handle names the process, and
    /// <see cref="HostEvent.Parent"/> the process that started it, or 0 for the one that
    /// <see cref="Launch"/> returned.
    /// </summary>
    public const uint ProcessStartedEvent = 3;

    /// <summary>
    /// The kind of the event that reports that a process ended, or failed to start
    /// (<c>PP_EVENT_PROCESS_EXITED</c>). Its handle names the process, <see cref="HostEvent.Parent"/>
    /// the process that started it, or 0, and its code is the process's exit code. The launched
    /// program's output lines arrive before its event; once a program has started another one, which
    /// can write into the same output, lines can also arrive after it.
    /// </summary>
    public const uint ProcessExitedEvent = 4;

    /// <summary>
    /// Starts the launch's Wine session (<c>pp_session_start</c>). Thread rule: main thread. A
    /// start that fails after the host began to load the runtime ends the session, and another
    /// start needs a relaunch.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <exception cref="ArgumentNullException">A required value is null.</exception>
    /// <exception cref="ArgumentException">An environment name is malformed, or a string holds a NUL character.</exception>
    /// <exception cref="HostException">The host refused the start.</exception>
    public static void Start(HostSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        SessionCalls.Start(options);
    }

    /// <summary>
    /// Launches the session's first Windows program (<c>pp_process_launch</c>), and returns its
    /// handle once it finished its start. The host launches one program per session; those that the
    /// program starts need no call. Thread rule: any thread, but the call can block for up to 120 s,
    /// so not the UI thread. The process-started event follows, and the process-exited event when it
    /// ends.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The process's handle, which is never 0.</returns>
    /// <exception cref="ArgumentNullException">A required value is null.</exception>
    /// <exception cref="ArgumentException">An argument is empty, or a string holds a NUL character.</exception>
    /// <exception cref="HostException">
    /// The host refused the launch. <see cref="HostException.Process"/> is not 0 when the host
    /// had given the process a handle; its process-exited event then follows.
    /// </exception>
    public static ulong Launch(HostProcessOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return SessionCalls.Launch(options);
    }

    /// <summary>Reads the state of a process, also after the session ended (<c>pp_process_get_state</c>). Thread rule: any thread.</summary>
    /// <param name="process">A handle that <see cref="Launch"/> returned or an event named.</param>
    /// <returns>The state, and the exit code once the process ended.</returns>
    /// <exception cref="HostException">
    /// The handle names no process of this launch, or one whose record the host gave up: it keeps the
    /// launched program's and those of 127 others, and drops the one that ended first for a new one.
    /// </exception>
    public static HostProcessStatus GetState(ulong process)
    {
        var (state, exitCode) = SessionCalls.GetState(process);
        return new HostProcessStatus((HostProcessState)state, exitCode);
    }

    /// <summary>
    /// Terminates a process, as <c>TerminateProcess</c> does (<c>pp_process_terminate</c>). It
    /// returns once the termination is under way; the process-exited event says when it is done. The
    /// processes that this one started go on. Thread rule: any thread.
    /// </summary>
    /// <param name="process">A handle that <see cref="Launch"/> returned or an event named.</param>
    /// <param name="exitCode">The exit code that the process gets.</param>
    /// <exception cref="HostException">The handle names no process whose record the host has, or the runtime refused.</exception>
    public static void Terminate(ulong process, uint exitCode) => SessionCalls.Terminate(process, exitCode);

    /// <summary>
    /// Begins to end the session and returns at once (<c>pp_session_begin_stop</c>). From then on no
    /// program starts, and every process is terminated but the Dock host, which gets its short time to
    /// end by itself. <see cref="SessionEndedEvent"/> follows once all have ended, and
    /// <see cref="Stop"/> then only joins what ended. A call for a session that already ends or has
    /// ended does nothing. Thread rule: any thread.
    /// </summary>
    /// <exception cref="HostException">
    /// No session has started, or <see cref="Start"/> still runs, after which the call can be repeated
    /// (<see cref="HostStatus.Busy"/>).
    /// </exception>
    public static void BeginStop() => SessionCalls.BeginStop();

    /// <summary>
    /// Stops the session (<c>pp_session_stop</c>): begins its end unless <see cref="BeginStop"/> did,
    /// waits for it, and collects what ended. The processes are terminated, the Dock host only after
    /// its short time to end by itself. Thread rule: main thread. It blocks the main thread, for 30 s or
    /// more at worst, so a caller shows that it stops the session before the call. The session-ended
    /// event follows unless the session had already ended.
    /// </summary>
    /// <exception cref="HostException">No session has started.</exception>
    public static void Stop() => SessionCalls.Stop();
}

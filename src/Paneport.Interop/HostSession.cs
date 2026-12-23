// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The session and process groups of the host interface (<c>paneport/session.h</c>, C-0005
/// section 2): the launch's one Wine session, and the Windows program that it runs. A launch
/// runs at most one session, a session that ended cannot start again, and in this version it
/// runs one process. Each call turns a failed status into a <see cref="HostException"/>.
/// </summary>
/// <remarks>
/// There is no session-started event: the session runs once <see cref="Start"/> returned. The
/// process's standard output and standard error, line by line, and the runtime's own lines
/// arrive through the log handler of <see cref="NativeHost.SetLogHandler"/>, with the sources
/// <see cref="HostLogSource.GuestOutput"/>, <see cref="HostLogSource.GuestErrors"/> and
/// <see cref="HostLogSource.Runtime"/>. The events below arrive through the event handler of
/// the host, on its event thread.
/// </remarks>
public static class HostSession
{
    /// <summary>
    /// The kind of the event that reports the end of the session (<c>PP_EVENT_SESSION_ENDED</c>).
    /// Its handle is 0, and its code is 0, or the negative status that ended the session. It
    /// comes once, after the session's last thread ended.
    /// </summary>
    public const uint SessionEndedEvent = 2;

    /// <summary>
    /// The kind of the event that reports that a process finished its start and runs the program
    /// (<c>PP_EVENT_PROCESS_STARTED</c>). Its handle names the process, which
    /// <see cref="Launch"/> returned.
    /// </summary>
    public const uint ProcessStartedEvent = 3;

    /// <summary>
    /// The kind of the event that reports that a process ended, or failed to start
    /// (<c>PP_EVENT_PROCESS_EXITED</c>). Its handle names the process, and its code is the
    /// process's exit code. A program's output lines arrive before it.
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
        SessionCalls.Start(
            (uint)options.Architecture,
            options.PrefixFolder,
            options.RuntimeFolder,
            options.Environment,
            options.ShaderCacheFolder);
    }

    /// <summary>
    /// Launches a Windows program as the session's process (<c>pp_process_launch</c>), and
    /// returns its handle once it finished its start. Thread rule: any thread, but the call can
    /// block for up to 120 s, so not the UI thread. The process-started event follows, and the
    /// process-exited event when it ends.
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
        return SessionCalls.Launch(
            options.ProgramFolder, options.Program, options.Arguments, options.WorkingFolder, options.CaptureOutput);
    }

    /// <summary>Reads the state of a process, also after the session ended (<c>pp_process_get_state</c>). Thread rule: any thread.</summary>
    /// <param name="process">A handle that <see cref="Launch"/> returned.</param>
    /// <returns>The state, and the exit code once the process ended.</returns>
    /// <exception cref="HostException">The handle names no process of this launch.</exception>
    public static HostProcessStatus GetState(ulong process)
    {
        var (state, exitCode) = SessionCalls.GetState(process);
        return new HostProcessStatus((HostProcessState)state, exitCode);
    }

    /// <summary>
    /// Terminates a process, as <c>TerminateProcess</c> does (<c>pp_process_terminate</c>). It
    /// returns once the termination is under way; the process-exited event says when it is done.
    /// Thread rule: any thread.
    /// </summary>
    /// <param name="process">A handle that <see cref="Launch"/> returned.</param>
    /// <param name="exitCode">The exit code that the process gets.</param>
    /// <exception cref="HostException">The handle names no process of this launch, or the runtime refused.</exception>
    public static void Terminate(ulong process, uint exitCode) => SessionCalls.Terminate(process, exitCode);

    /// <summary>
    /// Stops the session (<c>pp_session_stop</c>): terminates its processes and stops its
    /// wineserver. Thread rule: main thread. It blocks the main thread, for 30 s or more at
    /// worst, so a caller shows that it stops the session before the call. The session-ended event follows unless the session had
    /// already ended.
    /// </summary>
    /// <exception cref="HostException">No session has started.</exception>
    public static void Stop() => SessionCalls.Stop();
}

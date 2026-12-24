// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The session and process groups of the host interface (C-0005 section 2): starting and
 * stopping the launch's one Wine session, launching its first Windows program, and following and
 * terminating that program and those that the session's programs start. Version 1.4 of the
 * interface added them, and version 1.23 the programs that a program starts.
 *
 * A launch of the app runs at most one session, and a session that ended cannot start again:
 * switching games needs a relaunch (C-0004 section 1). A session runs the program that
 * pp_process_launch starts and the programs that its processes start, such as the game that a
 * launcher starts. A program is not started when the session refuses it (blocked_programs) or
 * when there is no room for it, in the JIT pool or among the session's processes: the program
 * that asked for it gets a failure, and the session goes on.
 *
 * The session's end: a session begins to end when its last process that is neither a helper
 * (helper_programs) nor the Dock host (PP_PROGRAM_DOCK_HOST) has ended, or, when none such has run,
 * when the launched program has ended; pp_session_begin_stop and pp_session_stop begin it as well.
 * The processes that still run are then ended at once, except the Dock host: it is told, gets a
 * short, bounded time to end by itself, which the runtime sets, and is ended after it. A session
 * that fails gives it no such time. The session has ended only when all its processes have ended,
 * the Dock host among them, or when the runtime's bounded wait for them is over. Wherever this
 * interface says that a session ended, it means that moment (C-0005 section 2).
 *
 * A process was left behind when one of its threads had still not ended after that wait. For
 * Windows the process has ended, but such a thread may still finish a call that it had started, and
 * in rare cases it may still run code of the program. The memory of the process stays in use until
 * the app restarts.
 *
 * Handles: each process of the session has a handle, which is never 0 and never given out twice.
 * The host keeps the record of the launched program until the app ends, and has room for the
 * records of 127 other processes. When it needs more, it gives up the record of the process whose
 * process-exited event came first, and that handle names no process any more.
 *
 * Events: PP_EVENT_PROCESS_STARTED and PP_EVENT_PROCESS_EXITED name the process in the event's
 * handle, in parent the process that started it, or 0 for the launched program, and in role what
 * it is to the session (PP_PROGRAM_TITLE and the values after it).
 * PP_EVENT_PROCESS_EXITED carries the exit code in code. A process that another one tried to
 * start and that never started has a process-exited event alone, with exit code 1.
 * PP_EVENT_SESSION_ENDED comes once, when the session has ended, with 0 in code, or the negative
 * status that ended the session, and in left_behind the number of processes that were left behind.
 * Events arrive only on the host event thread.
 *
 * Output: a program launched with capture_output set writes its standard output and standard
 * error into pipes that the host reads. Each line reaches the log callback as a pp_log_line_t
 * of the source PP_LOG_SOURCE_GUEST_OUTPUT or PP_LOG_SOURCE_GUEST_ERRORS, with the program's
 * handle, at the level PP_LOG_INFO, without its line break; a line longer than a log line holds
 * arrives as several. A program that inherits the launched program's standard handles writes into
 * the same pipes, and its lines carry the launched program's handle too. The runtime's own
 * diagnostics arrive with the source PP_LOG_SOURCE_RUNTIME.
 *
 * Order: as long as no program of the session has started another one, the launched program's
 * lines arrive before its process-exited event. The host posts the event once the reader of the
 * output queued the program's last line, and the host event thread delivers each event after the
 * lines whose posts returned before its post. The one exception is a thread that stays inside its
 * post of a line for more than 100 ms, such as a producer that the system preempts there: the
 * event then goes before that thread's line and every line queued behind it, the program's among
 * them (docs/design/native-host.md section 5).
 *
 * A program that another one started can hold the launched program's output open for as long as it
 * runs. So once a program of the session has started another one, the launched program's
 * process-exited event no longer waits for the end of the output: the reader queues what the pipes
 * hold when the runtime reports the program's end, a last line without its line break too, the
 * event follows, and the reader reads on, so that later lines arrive after the event. The rest of
 * a line whose beginning went out that way is marked as its continuation
 * (PP_LOG_FLAG_CONTINUATION). The event still comes after the process-started event of every
 * process that the launched program started, or after the process-exited event of one that never
 * started. The process-exited event of another process waits for nothing. The session-ended event
 * comes last, after every process-exited event and every line of a program.
 */

#ifndef PP_SESSION_H
#define PP_SESSION_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/** The status codes of the session and process groups. */
enum {
    /** pp_session_start needs the JIT state ready (C-0006 sections 3 and 5). */
    PP_E_JIT_NOT_READY = -11,
    /** A session has already run in this process; another needs a relaunch (C-0004 section 1). */
    PP_E_SESSION_EXISTS = -12,
    /** The call needs a running session. */
    PP_E_NO_SESSION = -13,
};

/** The architecture of the Windows programs that a session runs. */
enum {
    /** 64-bit x86 programs, translated by the FEX fork's ARM64EC module. */
    PP_ARCHITECTURE_X86_64 = 1,
    /**
     * 32-bit x86 programs, translated by the FEX fork's WoW64 module. Each gets 4 GiB of
     * addresses at a multiple of 4 GiB, and does not start when none are free.
     */
    PP_ARCHITECTURE_I686 = 2,
};

/** The kinds of event that the session and process groups report, in pp_event_t's kind. */
enum {
    /** The session ended: code is 0, or the negative status that ended it, and left_behind counts
     * the processes that were left behind. */
    PP_EVENT_SESSION_ENDED = 2,
    /** A process finished its start and runs the program: handle names it, and parent the process
     * that started it, or 0. */
    PP_EVENT_PROCESS_STARTED = 3,
    /** A process ended, or failed to start: handle names it, parent the process that started it,
     * or 0, and code is its exit code. */
    PP_EVENT_PROCESS_EXITED = 4,
};

/**
 * What a program is to the session: the launched one as pp_process_config_t says, and every one as
 * the events of its process say (pp_event_t's role). Version 1.23 added it.
 */
enum {
    /**
     * A program of the title, such as the game or its launcher, which keeps the session. Every
     * program that another one starts is one, unless it is a helper.
     */
    PP_PROGRAM_TITLE = 0,
    /** The Dock host, which starts the title's program and does not keep the session. */
    PP_PROGRAM_DOCK_HOST = 1,
    /**
     * A helper, which helper_programs names and which does not keep the session. No launch takes
     * it, since the launched program is never a helper.
     */
    PP_PROGRAM_HELPER = 2,
};

/**
 * How large a share of the JIT pool a program gets for its generated code (C-0006 section 3, step
 * 8), in pp_session_config_t. The room of a share is kept free for its program, which may take more
 * while there is room that is kept for no other. When a share does not fit, the program gets a
 * smaller one, and when the smallest does not fit, it does not start. Version 1.23 added it.
 */
enum {
    /** The runtime's own choice for the kind of program. */
    PP_CODE_SHARE_DEFAULT = 0,
    /** 4 MiB. */
    PP_CODE_SHARE_TINY = 1,
    /** 16 MiB. */
    PP_CODE_SHARE_SMALL = 2,
    /** 52 MiB. */
    PP_CODE_SHARE_MEDIUM = 3,
    /** 100 MiB. */
    PP_CODE_SHARE_LARGE = 4,
};

/** The states of a process, in pp_process_state_t. */
enum {
    /** pp_process_launch or another process is starting it; the program has not run yet. */
    PP_PROCESS_STARTING = 1,
    /** The program runs. */
    PP_PROCESS_RUNNING = 2,
    /** The process ended, and exit_code holds its exit code. */
    PP_PROCESS_EXITED = 3,
};

/** The settings of pp_session_start. */
typedef struct pp_session_config_t {
    /** sizeof(pp_session_config_t) as the caller knows it. Members past it count as unset. */
    uint32_t struct_size;
    /** One of the PP_ARCHITECTURE_ values. */
    uint32_t architecture;
    /**
     * The absolute path of the Wine prefix's folder, UTF-8 and NUL-terminated: an existing
     * folder made from the template prefix (plan section 7.4), such as one in
     * Library/Application Support/Paneport/prefixes/. The host copies it.
     */
    const char *prefix_folder;
    /**
     * The absolute path of the folder that holds the Wine fork's runtime, in one of two layouts.
     * In the app's, it is the bundle's wine/ folder, with aarch64-windows/ and nls/ in it and
     * the Frameworks/ folder beside it, whose wine_ntdll.framework holds the runtime's library.
     * In the other, it is a Wine install, as its build installs it, with
     * lib/wine/aarch64-unix/ntdll.so and the folders of the Windows modules beside it. The host
     * looks for the first layout first. The host copies the path.
     */
    const char *runtime_folder;
    /**
     * The session's environment variables, as a block of "NAME=value" strings, each
     * NUL-terminated, ending with an empty string, UTF-8; or NULL for none. A name holds
     * capital letters, digits and underscores, and does not start with a digit. The host copies
     * the block. At most 64 KiB. The host adds USER=paneport, the user of the template prefix
     * (docs/design/runtime-ios.md section 7), unless the block names USER itself. The host
     * decides DXMT_SHADER_CACHE and DXMT_SHADER_CACHE_PATH (see shader_cache_folder) and drops
     * the block's entries of both names, since a title's environment never sets them.
     */
    const char *environment;
    /**
     * The absolute path of the folder for the graphics layer's shader cache, UTF-8 and
     * NUL-terminated, such as a folder below Library/Caches/Paneport/ (C-0004 section 4); or NULL
     * for no shader cache. With a folder, the host adds DXMT_SHADER_CACHE=1 and
     * DXMT_SHADER_CACHE_PATH=<folder> to the session's environment, and without one
     * DXMT_SHADER_CACHE=0. The host creates nothing and copies the path; the graphics layer
     * creates the folder. Shorter than PATH_MAX. A caller whose struct_size ends before this
     * member counts as NULL.
     */
    const char *shader_cache_folder;
    /**
     * The folder of the title's files as an absolute Windows path with backslashes, UTF-8 and
     * NUL-terminated: "D:\\" for a title whose folder pp_process_launch maps as program_folder,
     * or a folder such as "L:\\steamapps\\common\\Name" for one that the Dock host starts; or
     * NULL, and then both lists below must be empty. The host copies it. Shorter than PATH_MAX. A
     * caller whose struct_size ends before this member counts as NULL. Version 1.23 appended it.
     */
    const char *install_folder;
    /**
     * The programs that the session refuses to start (C-0008 section 2, helperPolicy), as a block
     * of paths relative to install_folder, with backslashes or forward slashes, each
     * NUL-terminated, ending with an empty string, UTF-8; or NULL for none. The runtime compares
     * them without case. CreateProcess fails for such a program with ERROR_ACCESS_DENIED, and
     * pp_process_launch with PP_E_SYSTEM, because the program ends before its start with the exit
     * code 0xC0000022. The list must never name a program that performs a license or DRM check
     * (C-0005 section 2). The host copies the block. At most 32 KiB. A caller whose struct_size
     * ends before this member counts as NULL. Version 1.23 appended it.
     */
    const char *blocked_programs;
    /**
     * The programs that run as helpers, such as the installer of a runtime, in the form of
     * blocked_programs; or NULL for none. A helper does not keep the session: when only helpers
     * are left, the session begins to end. Any other program that a program starts keeps it, and
     * the launched program is never a helper, whatever the list names. The host copies the block.
     * At most 32 KiB. A caller whose struct_size ends before this member counts as NULL. Version
     * 1.23 appended it.
     */
    const char *helper_programs;
    /**
     * The share of the JIT pool that the title's program gets, one of the PP_CODE_SHARE_ values:
     * the program that the host launches as PP_PROGRAM_TITLE, or the first one that the Dock host
     * starts and that is no helper. Each of the three shares counts as PP_CODE_SHARE_DEFAULT when
     * a caller's struct_size ends before it. Version 1.23 appended them.
     */
    uint32_t title_share;
    /** The share of any other program but a helper, the Dock host among them. */
    uint32_t program_share;
    /** The share of a helper. */
    uint32_t helper_share;
    /** 0. Version 1.23 appended it. */
    uint32_t reserved;
} pp_session_config_t;

/** The settings of pp_process_launch. */
typedef struct pp_process_config_t {
    /** sizeof(pp_process_config_t) as the caller knows it. Members past it count as unset. */
    uint32_t struct_size;
    /**
     * 1 to capture the program's standard output and standard error and deliver them, line by
     * line, to the log callback; 0 to discard both.
     */
    uint8_t capture_output;
    /**
     * The absolute path of the host folder that holds the program, UTF-8 and NUL-terminated,
     * which the session maps to a drive letter of its own for this process; or NULL when
     * program is a Windows path on a drive of the prefix. The host copies it.
     */
    const char *program_folder;
    /**
     * The program, UTF-8 and NUL-terminated: a path relative to program_folder, with forward or
     * backward slashes, such as "console.exe"; or, when program_folder is NULL, an absolute
     * Windows path, such as "C:\\tools\\console.exe". The host copies it.
     */
    const char *program;
    /**
     * The program's arguments, as a block of strings, each NUL-terminated, ending with an empty
     * string, UTF-8; or NULL for none. The host copies the block. At most 32 KiB.
     */
    const char *arguments;
    /**
     * The folder that the program starts in, its first current folder, UTF-8 and NUL-terminated:
     * "." for program_folder itself, or the path of a folder below it, with forward or backward
     * slashes, such as "data/en"; or NULL for the folder that holds the program, for which the
     * same length counts. It must be NULL when program_folder is. No name in it may be one that
     * Windows changes or refuses: "." and "..", one that ends with a dot or a space, or one with
     * a control character or any of <>:"|?*. The folder must exist, by its names in their own
     * letter case, and lie in program_folder once its links are followed. At most 255 UTF-16
     * units, which is what Windows takes with the drive. The host copies it. Version 1.22 added
     * it.
     */
    const char *working_folder;
    /**
     * PP_PROGRAM_TITLE or PP_PROGRAM_DOCK_HOST. A caller whose struct_size ends before this member
     * launches a program of the title. Version 1.23 appended it.
     */
    uint32_t kind;
    /** 0. Version 1.23 appended it. */
    uint32_t reserved;
} pp_process_config_t;

/** The state of a process, which pp_process_get_state reports. */
typedef struct pp_process_state_t {
    /** sizeof(pp_process_state_t) as the caller knows it. Set by the caller. */
    uint32_t struct_size;
    /** One of the PP_PROCESS_ values. */
    uint32_t state;
    /** The exit code once state is PP_PROCESS_EXITED, else 0. */
    uint32_t exit_code;
} pp_process_state_t;

/**
 * Starts the launch's Wine session: loads the Wine fork's runtime from the runtime folder,
 * passes it the Wine bridge (C-0005 section 3) and lets it start its wineserver on a thread of
 * the host. Test builds then check that the signal dispatcher still holds its six signals and
 * fail the session otherwise (C-0005 section 4).
 *
 * Thread rule: [main]. Memory: the host copies what it keeps; the caller keeps ownership of
 * config.
 *
 * A session counts as having run once the checks of the arguments passed and the host begins to
 * load the runtime: a start that fails from there on, also one whose runtime cannot be loaded,
 * ends the session, with the session-ended event carrying the start's status, and another start
 * needs a relaunch.
 *
 * A start that fails for any reason zeroes the token of pp_steam_set_token(), except that a start
 * refused because a session is running leaves that session its token.
 *
 * @param config The settings. Must not be NULL, and struct_size must cover every member up to
 *               environment; a member after it counts as NULL or 0 when it lies past struct_size.
 * @return PP_OK; PP_E_NOT_INITIALIZED; PP_E_WRONG_THREAD; PP_E_JIT_NOT_READY unless the JIT
 *         state is ready; PP_E_SESSION_EXISTS when a session has already run in this process,
 *         also one whose start failed; PP_E_INVALID_ARGUMENT for a missing or malformed member,
 *         an unknown architecture, a path that is relative, too long or not a folder, a runtime
 *         folder without the runtime's library, an environment block that is malformed or too
 *         long, a shader_cache_folder that is relative or too long, an install_folder that is no
 *         absolute Windows path or too long, a list of programs that is malformed, too long or,
 *         without an install_folder, not empty, an unknown share, or a reserved member that is
 *         not 0; PP_E_IO when the runtime cannot be loaded or lacks one of its entry points; when
 *         the runtime refuses to start the session, its own negative status, a PP_WINE_E_ code of
 *         paneport/wine_bridge.h, whose values are those of the host, such as PP_E_IO for a
 *         prefix that it cannot prepare or PP_E_OUT_OF_MEMORY, and PP_E_SYSTEM for any other
 *         answer; in test builds PP_E_SYSTEM when the ownership check failed, such as when a
 *         signal handler of the dispatcher was replaced.
 */
PP_EXPORT pp_status_t pp_session_start(const pp_session_config_t *config);

/**
 * Begins to end the session, and returns at once. No program starts from then on. Every process is
 * terminated but the Dock host, which gets its time to end by itself. The session-ended event
 * follows the process-exited event of each process, once all of them ended or the runtime's bounded
 * wait for their threads is over, and nobody has to call pp_session_stop for it. That call then
 * only joins what ended; one that comes earlier waits for the rest. Called alone, it does both.
 * Neither has to be called while iOS ends the app. Version 1.23 added it.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @return PP_OK, also when the session began to end before, by itself or by either call, or when it
 *         has ended; PP_E_NO_SESSION when no session has started; PP_E_BUSY while pp_session_start
 *         runs, which has nothing to end yet: the caller repeats the call once that returned.
 */
PP_EXPORT pp_status_t pp_session_begin_stop(void);

/**
 * Stops the session: terminates its processes, the Dock host only after its time to end by itself,
 * stops its wineserver, and waits for the threads that the host created for it to end. It waits up
 * to 30 s for the runtime's report of the launched program's end, for the end of that program's
 * output and for a pp_process_launch that is still inside the runtime, which holds the
 * process-exited event while it runs, and then counts every process whose end was not reported as
 * ended with exit code 1. Once a program of the session has started another one, it does not wait
 * for the end of the output, which a process that was left behind can hold open for ever: the
 * reader queues what the pipes still hold, and ends. The session-ended event follows unless the
 * session had already ended; when a launch is still inside the runtime after the wait, the events
 * follow once it returns. Once it returns, no thread of the session runs Windows code again, except
 * in rare cases one of a process that was left behind.
 *
 * pp_shutdown refuses with PP_E_BUSY while a session is starting, running or ending, and while
 * a pp_process_launch is still inside the runtime, so the caller stops the session first and
 * lets the launch return; after a session that ended by itself, this call still joins
 * the threads that the host created for it and waits for the reader of the launched program's
 * output, and pp_shutdown does the same when the caller did not call this.
 *
 * Thread rule: [main]. Memory: none.
 *
 * @return PP_OK, also when the session had already ended by itself; PP_E_NOT_INITIALIZED;
 *         PP_E_WRONG_THREAD; PP_E_NO_SESSION when no session has started.
 */
PP_EXPORT pp_status_t pp_session_stop(void);

/**
 * Launches the session's first Windows program, and returns once it finished its start, or failed
 * to start. The host launches one program per session; those that the program starts need no
 * call. The process-started event follows when it started, and the process-exited event when it
 * ends. The process's start sets up Wine's signal handling, so test builds run the ownership
 * check again, when the runtime reports the start and before the process-started event
 * (pp_test_signals_check_ownership, C-0005 section 4). The start of another process sets up no
 * signal, so the check is not run for it. A failed comparison, such as a replaced handler of the
 * signal dispatcher, fails the session, whose session-ended event then carries PP_E_SYSTEM, and
 * the launch, with PP_E_SYSTEM.
 * The launch terminates the process with exit code 1 if it still runs; a process that has already
 * ended keeps its own exit code. A start that the runtime reports only after the launch's wait
 * for it ended, when the launch has already failed, still fails the session, and the host then
 * logs the error, naming the comparison, and terminates the process with exit code 1.
 *
 * Thread rule: [any]. Memory: the host copies what it keeps; the caller keeps ownership of
 * config.
 *
 * @param config The settings. Must not be NULL, and struct_size must cover every member up to
 *               arguments; a member after it counts as NULL or 0 when it lies past struct_size.
 * @param process Receives the process's handle, which is never 0. Must not be NULL.
 * @return PP_OK; PP_E_NO_SESSION unless a session runs, also when the session's stop began during
 *         the launch, before the runtime heard of the process, which then counts as ended with exit
 *         code 1, with *process set; PP_E_UNSUPPORTED when the session has already had its launch;
 *         PP_E_INVALID_ARGUMENT for a missing or malformed member, a folder that is relative, too
 *         long or not a folder, a block that is malformed or too long, a working_folder that is
 *         missing, too long, not below program_folder or given without one, a program whose own
 *         folder is too long to start in, PP_PROGRAM_HELPER or an unknown kind, or a reserved
 *         member that is not 0. With *process set: PP_E_SYSTEM or
 *         PP_E_OUT_OF_MEMORY when the host cannot set up the capture of the output, and, when the
 *         runtime refuses the launch, its own negative status, a PP_WINE_E_ code of
 *         paneport/wine_bridge.h such as PP_E_OUT_OF_MEMORY or PP_E_IO, with PP_E_UNSUPPORTED for
 *         a program that no session runs, Steam's client (C-0007 section 6), or PP_E_SYSTEM for any
 *         other answer; the process then counts as ended with exit code 1, also when the runtime
 *         reported an end of the process with a code of its own during the refused launch, since
 *         the host holds the process-exited event while the runtime's launch runs. PP_E_SYSTEM when
 *         the program ended before it finished its start, so that pp_process_get_state reports its
 *         exit code. PP_E_SYSTEM when the program did not finish its start within 120 s: the
 *         process is then still PP_PROCESS_STARTING, without an exit code, and its process-started
 *         or process-exited event follows once the runtime reports it. In test builds PP_E_SYSTEM
 *         when its start failed the ownership check, such as by replacing a handler of the signal
 *         dispatcher.
 */
PP_EXPORT pp_status_t pp_process_launch(const pp_process_config_t *config, uint64_t *process);

/**
 * Reads the state of a process of the session, the launched program or one that a program of the
 * session started, and its exit code once it ended. It also works after the session ended.
 *
 * The host keeps its own record of the process from the runtime's reports of its start and its
 * end, which the process-started and process-exited events follow. Until that record says that
 * the process ended, the host asks the runtime's query of the process (C-0005 section 3), and
 * reports the runtime's answer when the runtime knows the process: the runtime can know of an end
 * whose report, and so whose event, is still on its way. Once the record says that the process
 * ended, the record answers.
 *
 * Thread rule: [any]. Memory: the caller owns state.
 *
 * @param process The handle of a process, as pp_process_launch or an event gave it.
 * @param state The caller's struct, with struct_size set to at least 8. The host writes only
 *              the members that lie entirely inside struct_size.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a NULL state, a struct_size below 8, or a handle
 *         that names no process whose record the host has.
 */
PP_EXPORT pp_status_t pp_process_get_state(uint64_t process, pp_process_state_t *state);

/**
 * Terminates a process of the session, as TerminateProcess does: its threads end without
 * running more of the program, and the process-exited event reports exit_code. It returns once
 * the termination is under way; the event says when it is done. The processes that this one
 * started go on.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param process The handle of a process, as pp_process_launch or an event gave it.
 * @param exit_code The exit code that the process gets.
 * @return PP_OK, also when the process has already ended; PP_E_INVALID_ARGUMENT for a handle
 *         that names no process whose record the host has; PP_E_SYSTEM when the runtime refuses.
 */
PP_EXPORT pp_status_t pp_process_terminate(uint64_t process, uint32_t exit_code);

PP_EXTERN_C_END

#endif /* PP_SESSION_H */

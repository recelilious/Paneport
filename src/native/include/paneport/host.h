// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The life cycle and diagnostics groups of the host interface (C-0005 section 2): the
 * interface version, starting and stopping the host, its events and log lines, error
 * messages, freeing host memory, and the device's model identifier, which version 1.1 added.
 *
 * Thread rules: a function marked [main] runs only on the process's main thread, and fails
 * with PP_E_WRONG_THREAD elsewhere. In test builds the thread that first calls pp_init()
 * stands in for the main thread, because test runners do not run tests on it. A function
 * marked [any] runs on any thread. Callbacks run only on the host event thread.
 */

#ifndef PP_HOST_H
#define PP_HOST_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/** The settings of pp_init(). */
typedef struct pp_init_config_t {
    /** sizeof(pp_init_config_t) as the caller knows it. Members past it count as unset. */
    uint32_t struct_size;
    /**
     * The absolute path of the folder for crash records, UTF-8 and NUL-terminated, such as
     * the Library/Caches/Paneport/ folder of the app container (C-0004 section 4). It must exist
     * and be writable. The host copies it. NULL means that the host writes no crash record.
     */
    const char *crash_record_folder;
} pp_init_config_t;

/**
 * An event that the host reports. Version 1.0 defines no kind; each later function group
 * defines its own kinds and what code, handle and address hold for them. The members after
 * address belong to the session and process groups (paneport/session.h) and are 0 for every
 * other kind.
 */
typedef struct pp_event_t {
    /** sizeof(pp_event_t) in the host that sent it. */
    uint32_t struct_size;
    /** Which event this is. */
    uint32_t kind;
    /** A value whose meaning the kind defines, such as an exit code. */
    int64_t code;
    /** The handle that the event is about, or 0. */
    uint64_t handle;
    /** An address whose meaning the kind defines, or 0. */
    uint64_t address;
    /**
     * For an event about a process: the handle of the process that started it, or 0 for the
     * program that the host launched. Version 1.23 appended it.
     */
    uint64_t parent;
    /**
     * For the session-ended event: how many processes were left behind, because one of their
     * threads had not ended within the runtime's bounded wait at the session's end
     * (paneport/session.h). Their memory stays in use until the app restarts. Version 1.23
     * appended it.
     */
    uint32_t left_behind;
    /**
     * For an event about a process: what it is to the session, one of the PP_PROGRAM_ values
     * (paneport/session.h). 0 for every other event. Version 1.23 appended it.
     */
    uint32_t role;
} pp_event_t;

/** How important a log line is. The values match Paneport.Core's LogLevel. */
enum {
    /** Detail that helps only while debugging. */
    PP_LOG_DEBUG = 0,
    /** A normal event. */
    PP_LOG_INFO = 1,
    /** Something unexpected that the host recovered from. */
    PP_LOG_WARNING = 2,
    /** A failure. */
    PP_LOG_ERROR = 3,
};

/**
 * Where a log line comes from. Version 1.4 of the interface added the source to
 * pp_log_line_t; a line of an older host comes from the host itself.
 */
enum {
    /** The native host's own line. It names no path. */
    PP_LOG_SOURCE_HOST = 0,
    /** A line of the runtime's diagnostics: the Wine fork, its wineserver and the translator. */
    PP_LOG_SOURCE_RUNTIME = 1,
    /** A line that a Windows program wrote to its standard output (paneport/session.h). */
    PP_LOG_SOURCE_GUEST_OUTPUT = 2,
    /** A line that a Windows program wrote to its standard error (paneport/session.h). */
    PP_LOG_SOURCE_GUEST_ERRORS = 3,
};

/**
 * What more a log line says, as bits of pp_log_line_t.flags. Version 1.5 added the flags; a
 * line of an older host has none.
 */
enum {
    /**
     * The line continues the one before it from the same source and process: a line of a
     * Windows program that is longer than the host's limit of 511 bytes arrives in pieces cut
     * at UTF-8 character boundaries, and each piece after the first has this flag. So has the
     * rest of a line whose beginning arrived because the launched program ended before another
     * program that shares its output (paneport/session.h). The text carries no mark of its own.
     */
    PP_LOG_FLAG_CONTINUATION = 1,
    /**
     * The line reports a gap: the host dropped pp_log_line_t.dropped lines of this source and
     * process, because the program wrote faster than the log callback took them. The report
     * comes where the lines are missing, after the last line that arrived and before the next.
     * Its text says so in English, and its level is PP_LOG_WARNING.
     */
    PP_LOG_FLAG_DROPPED = 2,
};

/** A log line of the host. */
typedef struct pp_log_line_t {
    /** sizeof(pp_log_line_t) in the host that sent it. */
    uint32_t struct_size;
    /** One of the PP_LOG_ values. */
    int32_t level;
    /** The system's identifier of the thread that logged the line. */
    uint64_t thread_id;
    /**
     * The text, UTF-8 and NUL-terminated, without a line break at the end. A line of the host
     * holds no password, token or other secret (C-0010 section 2); a line of the runtime or of
     * a Windows program holds whatever they wrote. Valid until the callback returns.
     */
    const char *text;
    /** One of the PP_LOG_SOURCE_ values. Version 1.4 appended it. */
    uint32_t source;
    /**
     * The handle of the Windows process that wrote the line, for the guest sources, or 0.
     * Version 1.4 appended it.
     */
    uint64_t process;
    /** A combination of the PP_LOG_FLAG_ values. Version 1.5 appended it. */
    uint32_t flags;
    /**
     * With PP_LOG_FLAG_DROPPED: how many lines were dropped at this place; otherwise 0.
     * Version 1.5 appended it.
     */
    uint64_t dropped;
} pp_log_line_t;

/**
 * Receives the host's events. It runs only on the host event thread, must return quickly,
 * and must not call into the host (C-0005 section 1).
 *
 * @param event The event. Host memory, valid until the callback returns.
 * @param user_data The value given to pp_set_event_callback().
 */
typedef void (*pp_event_callback_t)(const pp_event_t *event, void *user_data);

/**
 * Receives the host's log lines. It runs only on the host event thread, must return
 * quickly, and must not call into the host (C-0005 section 1).
 *
 * @param line The line. Host memory, valid until the callback returns.
 * @param user_data The value given to pp_set_log_callback().
 */
typedef void (*pp_log_callback_t)(const pp_log_line_t *line, void *user_data);

/**
 * Returns the version of the host interface that this host implements.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @return The major version in the high 16 bits and the minor version in the low 16 bits.
 */
PP_EXPORT uint32_t pp_abi_version(void);

/**
 * Describes the calling thread's last call into the host that failed.
 *
 * Thread rule: [any]. It does not change the message itself. Memory: the host owns the
 * text, which stays valid until the calling thread's next call into the host.
 *
 * @return The message, UTF-8 and NUL-terminated, or an empty string when the thread's last
 *         call succeeded. Never NULL.
 */
PP_EXPORT const char *pp_last_error(void);

/**
 * Frees memory that the host returned to the caller.
 *
 * Thread rule: [any]. Memory: takes ownership of the block, which the caller must not use
 * again. NULL is ignored.
 *
 * @param memory A block that a host function returned, or NULL.
 */
PP_EXPORT void pp_free(void *memory);

/**
 * Starts the host: copies the configuration, prepares the crash record folder, and starts
 * the host event thread. It runs once per process; a second call fails, also after
 * pp_shutdown().
 *
 * Thread rule: [main]. In test builds the first caller becomes the main thread.
 * Memory: the host copies what it keeps; the caller keeps ownership of config.
 *
 * @param config The settings. Must not be NULL, and struct_size must cover at least its own
 *               member.
 * @return PP_OK; PP_E_ALREADY_INITIALIZED; PP_E_WRONG_THREAD; PP_E_INVALID_ARGUMENT for a
 *         missing config, or a path that is relative, too long or not a folder; PP_E_IO for a
 *         folder that cannot be written; PP_E_SYSTEM or PP_E_OUT_OF_MEMORY when the event
 *         thread cannot start.
 */
PP_EXPORT pp_status_t pp_init(const pp_init_config_t *config);

/**
 * Stops the host. It delivers what the event thread has already queued, stops the thread
 * and clears both callbacks. Once it returns, no callback runs again. It refuses while a Wine
 * session is starting, running or ending (paneport/session.h), whose threads and Windows
 * processes would outlive the event thread: the caller stops the session with pp_session_stop
 * first. It also refuses while a pp_process_launch is still inside the Wine runtime, which posts
 * the process-exited and session-ended events once it returns: the caller lets the launch return
 * first. After a session that ended by itself, it first does what pp_session_stop would: it joins
 * the session's threads and waits up to 30 s for the reader of the launched program's captured
 * output, which it then stops, so that the program's last lines, the process-exited events and
 * the session-ended event, when they were still to come, arrive before it returns.
 *
 * Thread rule: [main]. Memory: none.
 *
 * @return PP_OK; PP_E_NOT_INITIALIZED when the host is not running; PP_E_WRONG_THREAD; PP_E_BUSY
 *         while a session is starting, running or ending, or a launch is still inside the
 *         runtime, with nothing stopped.
 */
PP_EXPORT pp_status_t pp_shutdown(void);

/**
 * Sets the callback that receives the host's events, or removes it. Events that arrive
 * while no callback is set are discarded. Once the call returns, the previous callback is
 * not running and is never called again, so its user_data may be released.
 *
 * Thread rule: [main]. Memory: the caller keeps ownership of user_data.
 *
 * @param callback The callback, or NULL to remove it.
 * @param user_data A value passed to every call of the callback.
 * @return PP_OK; PP_E_NOT_INITIALIZED; PP_E_WRONG_THREAD.
 */
PP_EXPORT pp_status_t pp_set_event_callback(pp_event_callback_t callback, void *user_data);

/**
 * Sets the callback that receives the host's log lines, or removes it. Lines logged while
 * no callback is set wait in a small buffer and arrive once one is set. Once the call
 * returns, the previous callback is not running and is never called again.
 *
 * Thread rule: [main]. Memory: the caller keeps ownership of user_data.
 *
 * @param callback The callback, or NULL to remove it.
 * @param user_data A value passed to every call of the callback.
 * @return PP_OK; PP_E_NOT_INITIALIZED; PP_E_WRONG_THREAD.
 */
PP_EXPORT pp_status_t pp_set_log_callback(pp_log_callback_t callback, void *user_data);

/**
 * Writes the device's model identifier, such as "iPhone18,1" on an iPhone 17 Pro, from the
 * system's hw.machine value. It is a device fact that evidence records name (C-0012 section 4),
 * never the device's name. On macOS it is the machine's architecture, such as "arm64".
 * Version 1.1 of the interface added it.
 *
 * Thread rule: [any]. Memory: the caller owns the buffer; the host writes into it only.
 *
 * @param buffer The buffer for the identifier, UTF-8 and NUL-terminated.
 * @param buffer_size The buffer's size in bytes; 64 is always enough.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a NULL buffer or one too small, whose message names
 *         the size needed; PP_E_SYSTEM when the system does not report the identifier.
 */
PP_EXPORT pp_status_t pp_device_get_model(char *buffer, uint32_t buffer_size);

PP_EXTERN_C_END

#endif /* PP_HOST_H */

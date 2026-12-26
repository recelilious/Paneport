// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The bridge between the native host and the Wine fork (C-0005 section 3): the table of C
 * function pointers, pp_wine_bridge_t, that the host passes the fork when a session starts.
 * Through it the fork logs its diagnostics, has the host create the wineserver's thread,
 * marks its threads and registers its guest address reservations and its guest fault handler
 * with the signal dispatcher (C-0005 section 4), registers the processes that the session's
 * programs start and reports the start and the end of every process, reads the display that the
 * app attached and hears of its changes, reads the memory that the session reports to Windows,
 * puts large guest commits into the host's file-backed memory tier, reports each present of a
 * guest's swapchain and waits for its turn under a frame rate cap, reads whether audio is active
 * and hears of its changes, takes the keyboard, mouse and gamepad input that the app submitted,
 * and takes the Steam token for the Dock host, once. Later stages append the members they need:
 * M4.4 appended the JIT code pool, M5.1 the display, M6.3 the memory and the tier, M6.5 the report
 * of presents, M6.2 the audio, M6.1 the input, M8.2 the Steam token, M8.4 the wait for a present,
 * and M8.1 the processes that a program starts.
 *
 * This header includes no other Paneport header, so that the Wine fork's build can add
 * src/native/include to its include path and use it alone; the header is never copied into
 * the fork. The fork's own entry points, which the host calls, are declared in the fork's
 * header include/wine/paneport.h, under the fork's license (C-0005 section 3).
 *
 * Thread rules: every member runs on any thread, but never in a signal handler, except where a
 * member says otherwise. A guest fault handler runs only in a signal handler.
 */

#ifndef PP_WINE_BRIDGE_H
#define PP_WINE_BRIDGE_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/**
 * The version of the bridge's members. It grows by one whenever a stage appends members. The
 * fork refuses a table whose version is older than the one it was built with. Version 2 (M4.4)
 * appended get_jit_pool. Version 3 (M5.1) appended get_display and set_display_handler. Version 4
 * (M6.3) appended get_memory, tier_map and tier_unmap. Version 5 (M6.5) appended
 * report_present. Version 6 (M6.2) appended get_audio_active and set_audio_handler. Version 7
 * (L4) appended no member but changed what get_jit_pool lists: the last K regions, the image
 * regions, keep the maximum protection of their views, which the fork lowers page by page as it
 * gives their memory to the images of the native machine, and the fork needs that. The host
 * decides K, which is 1 in the product, and the fork derives it (see pp_wine_jit_region_t).
 * Version 8 (M6.1) appended set_input_handler, drain_input and get_gamepad. Version 9 (M8.2)
 * appended take_steam_token. Version 10 (M8.4) appended wait_for_present, which takes over the wait
 * of a frame rate cap from report_present. Version 11 (M8.1) appended register_process and
 * process_left.
 */
#define PP_WINE_BRIDGE_VERSION 11

/**
 * The smallest commit that tier_map takes, in bytes. The fork offers the tier no smaller one.
 */
#define PP_WINE_TIER_MIN_COMMIT_BYTES (UINT64_C(1) << 20U)

/**
 * The longest Steam token that the host keeps, in bytes: a buffer of this size always holds what
 * take_steam_token gives.
 */
#define PP_WINE_STEAM_TOKEN_MAX_BYTES 16384

/**
 * The results of the bridge's members and of the fork's entry points: 0, or a negative status.
 * Each has the value of the host interface's pp_status_t code of the same name, such as
 * PP_E_SYSTEM, which this header cannot include.
 */
enum {
    /** The call succeeded. */
    PP_WINE_OK = 0,
    /** An argument is missing or out of range. */
    PP_WINE_E_INVALID_ARGUMENT = -1,
    /** Memory or a table ran out. */
    PP_WINE_E_OUT_OF_MEMORY = -5,
    /** A file or folder could not be read or written. */
    PP_WINE_E_IO = -6,
    /** The call is not available in this build. */
    PP_WINE_E_UNSUPPORTED = -7,
    /** The resource is in use. */
    PP_WINE_E_BUSY = -8,
    /** The system, or the runtime, refused. */
    PP_WINE_E_SYSTEM = -9,
};

/**
 * The marks of a thread whose faults take the guest path of the signal dispatcher (C-0005
 * section 4). Every thread that the Wine fork creates carries the guest mark while it runs
 * Windows code or the fork's Unix side for it.
 */
enum {
    /** No mark: the thread's faults go to the .NET runtime unless their address is a guest one. */
    PP_THREAD_MARK_NONE = 0,
    /** A thread of a pseudo-process. */
    PP_THREAD_MARK_GUEST = 1,
    /** A thread of a translator or a graphics layer that runs on behalf of the guest. */
    PP_THREAD_MARK_TRANSLATOR = 2,
};

/** The routes on which a fault reaches the guest fault handler, or the JIT probe handler. */
enum {
    /** The fault went to the .NET runtime's handler; a guest handler never sees it. */
    PP_FAULT_ROUTE_RUNTIME = 0,
    /** The faulting thread carries a guest or translator mark. */
    PP_FAULT_ROUTE_THREAD_MARK = 1,
    /** The fault address or the program counter lies in the JIT code pool. */
    PP_FAULT_ROUTE_JIT_POOL = 2,
    /** The fault address lies in a registered guest reservation. */
    PP_FAULT_ROUTE_RESERVATION = 3,
    /** The fault lies in the JIT code pool while the JIT state is verifying (C-0006 section 3). */
    PP_FAULT_ROUTE_JIT_PROBE = 4,
};

/** What a guest fault handler returns. */
enum {
    /** The handler did not take the fault and left the context unchanged; the app ends. */
    PP_GUEST_FAULT_DECLINED = 0,
    /** The thread goes on from the context as the handler left it. */
    PP_GUEST_FAULT_HANDLED = 1,
};

/**
 * A fault on its way to a guest fault handler. It lives on the stack of the signal handler and
 * is valid only until the handler returns.
 */
typedef struct pp_guest_fault_t {
    /** sizeof(pp_guest_fault_t) in the host that built it. */
    uint32_t struct_size;
    /** One of the PP_FAULT_ROUTE_ values. */
    uint32_t route;
    /** The faulting thread's PP_THREAD_MARK_ value. */
    uint32_t thread_mark;
    /** The signal number: SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP or SIGABRT. */
    int32_t signal;
    /** The signal's si_code. */
    int32_t code;
    /** The signal's si_addr. */
    uint64_t fault_address;
    /** The program counter of the context. */
    uint64_t program_counter;
    /** The kernel's siginfo_t. */
    void *signal_info;
    /** The kernel's ucontext_t, which the handler may change. */
    void *context;
} pp_guest_fault_t;

/**
 * Handles a fault of the guest path in the faulting thread's signal context. It may call only
 * async-signal-safe functions, must return, and never calls a member of the bridge. It returns
 * PP_GUEST_FAULT_HANDLED when the thread may go on from the context as the handler left it, or
 * PP_GUEST_FAULT_DECLINED, with the context unchanged, which ends the app with a crash record.
 * A fault inside the handler on a marked thread ends the app with a record of its own.
 *
 * @param fault The fault. Valid until the handler returns.
 * @param user_data The value given to set_guest_fault_handler.
 * @return PP_GUEST_FAULT_HANDLED or PP_GUEST_FAULT_DECLINED.
 */
typedef uint32_t (*pp_guest_fault_handler_t)(pp_guest_fault_t *fault, void *user_data);

/** How important a line of the runtime's diagnostics is. The values are those of PP_LOG_. */
enum {
    /** Detail that helps only while debugging. */
    PP_WINE_LOG_DEBUG = 0,
    /** A normal event. */
    PP_WINE_LOG_INFO = 1,
    /** Something unexpected that the runtime recovered from. */
    PP_WINE_LOG_WARNING = 2,
    /** A failure. */
    PP_WINE_LOG_ERROR = 3,
};

/**
 * One region of the JIT code pool (C-0006 section 3), as get_jit_pool lists it. The same memory
 * is mapped twice: at exec_address it is readable and executable and never writable and
 * executable at once, and at write_address it is readable and writable and never executable.
 * Code is written through write_address and runs from exec_address.
 *
 * The maximum protection of write_address is readable and writable, and that of exec_address
 * readable and executable, in every region but the image regions. The image regions are the last
 * K regions of a pool of two or more regions. The host decides K: it is 1 in the product, and a
 * test plan of the harness makes it 2. The exec_address of an image region keeps the maximum
 * protection that the debugger gave it, so that the fork can make the pages of an image's data
 * readable and writable in place and then lower their maximum, and lower the maximum of the
 * pages of an image's native code. The fork derives K once, when it takes the pool over: it
 * counts the regions, from the last, whose exec_address still has a maximum that allows writing,
 * and stops at the first that has not. A pool of two or more regions needs at least one region
 * of each kind, and the fork refuses one that has not; a pool of one region has no image region.
 * The system lets nobody replace or unmap a page of any region, so a page changes its protection
 * and nothing else. A page of an image region that no image has taken keeps the maximum, and no
 * page of it is ever writable and executable at once.
 */
typedef struct pp_wine_jit_region_t {
    /** The address of the executable view. */
    uint64_t exec_address;
    /** The address of the writable alias. */
    uint64_t write_address;
    /** The size of the region in bytes, a multiple of the page size. */
    uint64_t size;
} pp_wine_jit_region_t;

/**
 * The display that the app attached through pp_display_attach (C-0005 section 2), as get_display
 * reads it and as the display handler receives it. Version 3 (M5.1) added it. While nothing is
 * attached, attached is 0 and every other member but serial is 0 or NULL.
 */
typedef struct pp_wine_display_t {
    /** sizeof(pp_wine_display_t): set by the caller of get_display, and by the host in the handler.
     */
    uint32_t struct_size;
    /** 1 while a layer is attached, else 0. */
    uint32_t attached;
    /** The width in pixels: the app's width in points times the scale, rounded. */
    uint32_t width;
    /** The height in pixels. */
    uint32_t height;
    /** The pixels per point. */
    double scale;
    /** The highest refresh rate that the screen does, in Hz. */
    double refresh_rate;
    /** The CAMetalLayer, which the app keeps alive until the detach call returned. */
    void *layer;
    /** Starts at 0 and grows by one with each attach, resize and detach, so that a reader can
     * tell whether the display changed between two reads. */
    uint64_t serial;
} pp_wine_display_t;

/**
 * Receives each change of the display, on the host's main thread, synchronously inside
 * pp_display_attach, pp_display_resize and pp_display_detach, so that after pp_display_detach
 * returned the fork no longer uses the layer. It must return quickly, must not wait for the main
 * thread, and may call only get_display and log of the bridge; set_display_handler from inside
 * it fails with PP_WINE_E_BUSY.
 *
 * While a display is attached, the host's main thread also serves the main dispatch queue, because
 * the fork posts its changes of the layer there: it changes the layer and commits its transactions
 * of Core Animation only on the main thread, in jobs that it never waits for. The app's main thread
 * serves the queue in UIKit's run loop, and the macOS harness's child runs the main run loop
 * wherever it waits. Inside the host's own calls, pp_session_stop and pp_display_detach among
 * them, the main thread serves nothing. The rule came in L4 without a member, so the version
 * stays 8.
 *
 * @param display The display after the change. Host memory, valid until the handler returns.
 * @param user_data The value given to set_display_handler.
 */
typedef void (*pp_wine_display_handler_t)(const pp_wine_display_t *display, void *user_data);

/**
 * The memory that the session reports to Windows, as get_memory reads it (C-0005 sections 2 and
 * 3). Version 4 (M6.3) added it.
 */
typedef struct pp_wine_memory_t {
    /** sizeof(pp_wine_memory_t): set by the caller of get_memory. */
    uint32_t struct_size;
    /** 0. */
    uint32_t reserved;
    /** The physical memory size that the host derived from the memory limit when the session
     * started, in bytes, which Windows reports as the machine's memory. 0 when the host had no
     * limit then, as on a Mac without a planted one. */
    uint64_t physical_memory_bytes;
    /** The part of it that Windows reports as available now: the physical memory size less the
     * app's footprint, and never more than available_bytes. 0 when physical_memory_bytes is. */
    uint64_t available_physical_bytes;
    /** The memory limit now (C-0005 section 2). */
    uint64_t limit_bytes;
    /** The memory still available now: the limit less the app's footprint. */
    uint64_t available_bytes;
} pp_wine_memory_t;

/**
 * Receives each change of whether audio is active (pp_audio_set_active), on the host's main
 * thread, synchronously inside the call. It must return quickly, must not wait for the main
 * thread, and may call only get_audio_active and log of the bridge; set_audio_handler from
 * inside it fails with PP_WINE_E_BUSY.
 *
 * @param active 1 when audio resumes, 0 when it pauses.
 * @param user_data The value given to set_audio_handler.
 */
typedef void (*pp_wine_audio_handler_t)(uint32_t active, void *user_data);

/** The limits of the input members. Version 8 (M6.1) added them. */
enum {
    /** The gamepad slots that get_gamepad reads, as many as XInput has. */
    PP_WINE_GAMEPAD_SLOTS = 4,
    /** The largest position of a mouse or touch event: the right or the bottom edge. */
    PP_WINE_INPUT_POSITION_MAX = 65535,
};

/**
 * The kinds of events that drain_input takes out of the host's queue. Each has the value of the
 * PP_INPUT_ kind of the same name in paneport/input.h. Gamepads never come through the queue:
 * get_gamepad reads them. The fork ignores a kind that it does not know. Version 8 (M6.1) added
 * them.
 */
enum {
    /** A key: code is the usage on HID page 7, and state 1 for down or 0 for up. The app submits
     * one event for a press however long the key is held, so the fork makes the repeats. */
    PP_WINE_INPUT_KEY = 2,
    /** A motion of the mouse: x and y in the device's counts, right and down positive. */
    PP_WINE_INPUT_MOUSE_MOVE = 3,
    /** A position of the pointer: x and y from 0 to PP_WINE_INPUT_POSITION_MAX across and down
     * the display layer. */
    PP_WINE_INPUT_MOUSE_POSITION = 4,
    /** A mouse button: code 1 is the left, 2 the right, 3 the middle, 4 and 5 the extra buttons,
     * and state 1 for down or 0 for up. */
    PP_WINE_INPUT_MOUSE_BUTTON = 5,
    /** The wheel: y for the wheel, away from the user positive, and x for the horizontal one,
     * right positive, 120 for a notch. */
    PP_WINE_INPUT_MOUSE_WHEEL = 6,
    /** A touch, which the fork's driver ignores so far. */
    PP_WINE_INPUT_TOUCH = 7,
};

/**
 * One event of the input queue. It has the layout of pp_input_event_t in paneport/input.h, which
 * this header cannot include. The members that a kind does not name are 0. Version 8 (M6.1)
 * added it.
 */
typedef struct pp_wine_input_event_t {
    /** sizeof(pp_wine_input_event_t), set by the host. */
    uint32_t struct_size;
    /** One of the PP_WINE_INPUT_ kinds. */
    uint32_t kind;
    /** When it happened, in nanoseconds of the system's uptime clock, or 0 when not known. */
    uint64_t time_ns;
    /** The number of a finger. */
    uint32_t id;
    /** The usage of a key, or a mouse button. */
    uint32_t code;
    /** 1 for down, 0 for up, or the phase of a touch. */
    uint32_t state;
    /** See the kinds. */
    int32_t x;
    /** See the kinds. */
    int32_t y;
    /** 0 for every kind of the queue, as the members after it. */
    int32_t right_x;
    /** 0. */
    int32_t right_y;
    /** 0. */
    uint32_t left_trigger;
    /** 0. */
    uint32_t right_trigger;
    /** 0. */
    uint32_t reserved;
} pp_wine_input_event_t;

/** The newest state of a gamepad slot, in XInput's units. Version 8 (M6.1) added it. */
typedef struct pp_wine_gamepad_t {
    /** sizeof(pp_wine_gamepad_t): set by the caller of get_gamepad. */
    uint32_t struct_size;
    /** A number that grows by one with each change of the slot, the connection included. */
    uint32_t packet;
    /** 1 while a gamepad is in the slot, else 0, and then the members below are 0. */
    uint32_t connected;
    /** The buttons that are down, as XInput's XINPUT_GAMEPAD_ masks. */
    uint16_t buttons;
    /** The left trigger, 0 to 255. */
    uint8_t left_trigger;
    /** The right trigger, 0 to 255. */
    uint8_t right_trigger;
    /** The left stick, right positive. */
    int16_t left_x;
    /** The left stick, up positive. */
    int16_t left_y;
    /** The right stick, right positive. */
    int16_t right_x;
    /** The right stick, up positive. */
    int16_t right_y;
} pp_wine_gamepad_t;

/**
 * Tells the fork that the input queue holds something to drain, or lost something. It runs on the
 * thread of the app that submits the input, mostly the main thread and never a thread of the
 * fork. It must return quickly, calls no member of the bridge, and waits for no thread of a
 * program. The host calls it once, and again only after a drain began. Version 8 (M6.1) added it.
 *
 *  user_data The value given to set_input_handler.
 */
typedef void (*pp_wine_input_handler_t)(void *user_data);

/**
 * The body of a thread that the host creates for the fork.
 *
 * @param argument The value given to start_thread.
 */
typedef void (*pp_wine_thread_body_t)(void *argument);

/**
 * What a process is to the session, as register_process tells the host. The session goes on as long
 * as a program of the title runs. The Dock host starts the title, and a helper is a program that
 * the title does not need, such as an installer of a runtime. The values are the PP_PROGRAM_ ones
 * of paneport/session.h.
 */
#define PP_WINE_ROLE_TITLE 0U
#define PP_WINE_ROLE_DOCK_HOST 1U
#define PP_WINE_ROLE_HELPER 2U

/**
 * The table that the host passes the Wine fork when a session starts. The host owns it, and it
 * stays valid until the process ends. A member that returns int32_t returns PP_WINE_OK or a
 * negative PP_WINE_E_ status.
 */
typedef struct pp_wine_bridge_t {
    /** sizeof(pp_wine_bridge_t) in the host that built it. Members past it are missing. */
    uint32_t struct_size;
    /** PP_WINE_BRIDGE_VERSION as the host knows it. */
    uint32_t version;

    /**
     * Hands one line of the runtime's diagnostics to the host's log pipeline, which delivers it
     * to the log callback marked as coming from the runtime (PP_LOG_SOURCE_RUNTIME). A line that
     * is too long is cut at a character boundary.
     *
     * Memory: the host copies the text before the call returns.
     *
     * @param level One of the PP_WINE_LOG_ values.
     * @param text The line, UTF-8 and NUL-terminated, without a line break at its end.
     */
    void (*log)(int32_t level, const char *text);

    /**
     * Creates a thread that the host owns and joins when the session ends, with a stack of
     * 8 MiB, as a main thread has, and runs body on it. The fork runs the wineserver's event
     * loop on such a thread (C-0004 section 1).
     *
     * Memory: the host copies the name. The fork keeps ownership of argument.
     *
     * @param name The thread's name for debuggers and crash reports, ASCII, at most 63 bytes.
     * @param body The thread's body. The thread ends when it returns.
     * @param argument The value passed to body.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for a NULL name or body; PP_WINE_E_BUSY when
     * the session already has as many such threads as the host keeps (four); PP_WINE_E_SYSTEM.
     */
    int32_t (*start_thread)(const char *name, pp_wine_thread_body_t body, void *argument);

    /**
     * Marks the calling thread as a guest or translator thread for the signal dispatcher, or
     * changes its mark, until unmark_thread or until the thread ends. The thread gets an
     * alternate signal stack unless it has one.
     *
     * @param mark PP_THREAD_MARK_GUEST or PP_THREAD_MARK_TRANSLATOR.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for another mark; PP_WINE_E_OUT_OF_MEMORY when
     * the table of marked threads is full; PP_WINE_E_SYSTEM.
     */
    int32_t (*mark_thread)(uint32_t mark);

    /**
     * Takes the calling thread's mark away, if it has one.
     *
     * @return PP_WINE_OK.
     */
    int32_t (*unmark_thread)(void);

    /**
     * Registers a guest address reservation, from start for size bytes: a fault inside it takes
     * the guest path on any thread.
     *
     * @param start The first address.
     * @param size The size in bytes.
     * @param handle Receives the reservation's handle.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for a NULL handle, a start or size of 0, or a
     * range past the end of the address space; PP_WINE_E_OUT_OF_MEMORY when the table is full.
     */
    int32_t (*add_reservation)(uint64_t start, uint64_t size, uint64_t *handle);

    /**
     * Removes a guest address reservation.
     *
     * @param handle A handle that add_reservation returned.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for a handle that names no reservation.
     */
    int32_t (*remove_reservation)(uint64_t handle);

    /**
     * Sets the guest fault handler, or removes it with NULL. When it returns, no fault is still
     * in the handler that it replaced.
     *
     * @param handler The handler, or NULL.
     * @param user_data A value passed to every call of the handler.
     * @return PP_WINE_OK.
     */
    int32_t (*set_guest_fault_handler)(pp_guest_fault_handler_t handler, void *user_data);

    /**
     * Reports that a Windows process of the session finished its start and is about to run the
     * program, on the process's first thread. The host reports a process-started event and, for
     * the program that it launched, lets pp_process_launch return.
     *
     * @param process The host's handle of the process, as the launch or register_process gave it.
     */
    void (*process_started)(uint64_t process);

    /**
     * Reports that a Windows process of the session ended, or failed to start, with its exit
     * code. Its threads have ended or are ending, and none runs Windows code again, except in rare
     * cases one of a process that process_left then names. The host reports a process-exited event.
     *
     * @param process The host's handle of the process, as the launch or register_process gave it.
     * @param exit_code The process's exit code, as GetExitCodeProcess reports it.
     */
    void (*process_exited)(uint64_t process, uint32_t exit_code);

    /**
     * Lists the regions of the JIT code pool, the registry that the JIT provider filled before
     * the session started (C-0005 section 3, C-0006 section 3). The list no longer changes once
     * a session can start, so the fork reads it once, at the session's start. A host whose JIT
     * state is ready without a pool, as a test build can report it, lists no region. In a pool
     * of two or more regions the last K are the image regions, whose views keep the maximum
     * protection, and the host decides K (version 7, and see pp_wine_jit_region_t).
     * Version 2 appended this member.
     *
     * Memory: the host writes at most capacity regions into the caller's array.
     *
     * @param regions Receives the regions, in the order of the registry. May be NULL when capacity
     * is 0.
     * @param capacity How many regions the array holds.
     * @param count Receives the number of regions of the pool, which is larger than capacity when
     * the array was too small to hold them all.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for a NULL count, or for NULL regions with a
     * capacity above 0.
     */
    int32_t (*get_jit_pool)(pp_wine_jit_region_t *regions, uint32_t capacity, uint32_t *count);

    /**
     * Reads the display that the app attached, which may be nothing. It works on any thread, and
     * also inside the display handler, and it reads the values of one change together. Version 3
     * appended this member.
     *
     * Memory: the host writes the caller's struct, up to its own size.
     *
     * @param display The caller's struct, with struct_size set to at least
     * sizeof(pp_wine_display_t) of version 3. The host leaves struct_size as it is.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for NULL, or for a struct_size smaller than
     * the struct of version 3.
     */
    int32_t (*get_display)(pp_wine_display_t *display);

    /**
     * Sets the display handler, or removes it with NULL. The host calls it on its main thread
     * inside each of pp_display_attach, pp_display_resize and pp_display_detach, so a layer that
     * is attached before the call is not reported: the fork reads it with get_display. When
     * set_display_handler returns, no call of the handler that it replaced is running. The
     * handler stays registered when the session ends, because the fork's library stays loaded.
     * Version 3 appended this member.
     *
     * Lock order: the host holds the handler's lock while a handler runs, and takes the lock of
     * the display's values inside it, so a handler may call get_display but never
     * set_display_handler.
     *
     * @param handler The handler, or NULL.
     * @param user_data A value passed to every call of the handler.
     * @return PP_WINE_OK; PP_WINE_E_BUSY when called from inside the handler.
     */
    int32_t (*set_display_handler)(pp_wine_display_handler_t handler, void *user_data);

    /**
     * Reads the memory that the session reports to Windows: the physical memory size that the
     * host fixed when the session started, and from a reading of the memory budget taken now, the
     * part of it that is available, the memory limit and the memory still available. The reading
     * counts as one of the governor's. Version 4 appended this member.
     *
     * Memory: the host writes the caller's struct, up to its own size.
     *
     * @param memory The caller's struct, with struct_size set to at least
     * sizeof(pp_wine_memory_t) of version 4. The host leaves struct_size as it is.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for NULL, or for a struct_size smaller than
     * the struct of version 4; PP_WINE_E_SYSTEM when the system did not report the budget.
     */
    int32_t (*get_memory)(pp_wine_memory_t *memory);

    /**
     * Puts fresh, zeroed, readable and writable pages of the host's file-backed tier at
     * [address, address + size), which the fork has reserved and committed, in place of what is
     * mapped there, and registers the range as a guest reservation (C-0005 sections 3 and 4).
     * address and size are multiples of the host's page size, size is at least
     * PP_WINE_TIER_MIN_COMMIT_BYTES, and the range holds no page of the tier yet. The tier is off
     * unless the host opened it. The fork must give the pages back with tier_unmap before it
     * maps anything else over them. Version 4 appended this member.
     *
     * @param address The first address of the range.
     * @param size The size of the range in bytes.
     * @return PP_WINE_OK; PP_WINE_E_UNSUPPORTED when the tier is off; PP_WINE_E_INVALID_ARGUMENT
     * for a range that the tier cannot take; PP_WINE_E_OUT_OF_MEMORY when the tier has no room;
     * PP_WINE_E_IO when its file cannot grow; PP_WINE_E_SYSTEM when the system refused the
     * mapping, after which the range is inaccessible memory, or unmapped if the system refused
     * that too. After any of them except PP_WINE_E_SYSTEM the range is as it was. In every case
     * the fork commits the range as its own memory instead.
     */
    int32_t (*tier_map)(uint64_t address, uint64_t size);

    /**
     * Gives back the tier's pages inside [address, address + size): each becomes inaccessible
     * memory, still reserved, and its space in the tier's file is freed. Pages of the range that
     * are not the tier's stay as they are, so the fork may pass a range that mixes both. Version
     * 4 appended this member.
     *
     * @param address The first address of the range, a multiple of the host's page size.
     * @param size The size of the range in bytes, a multiple of the host's page size.
     * @return PP_WINE_OK, also when the tier is off; PP_WINE_E_INVALID_ARGUMENT for a range that is
     * not page-aligned; PP_WINE_E_OUT_OF_MEMORY with nothing changed; PP_WINE_E_SYSTEM when the
     * system refused a mapping, with the pages before it given back.
     */
    int32_t (*tier_unmap)(uint64_t address, uint64_t size);

    /**
     * Reports that a guest's swapchain presented an image just now. The host takes the time of its
     * monotonic clock and keeps it in the ring that pp_frames_read reads (C-0005 section 2). The
     * fork calls it once for each present of a swapchain that reaches the layer, on the thread
     * that submits the present, and not for the images that the driver composes of windows. It
     * takes no lock, never waits and allocates nothing, so the present path may call it every
     * frame. Version 5 appended this member.
     */
    void (*report_present)(void);

    /**
     * Reads whether audio is active, as the app last set it with pp_audio_set_active (C-0005
     * sections 2 and 3). It is 1 until the app pauses it. It works on any thread, also inside the
     * audio handler. Version 6 appended this member.
     *
     * @return 1 while audio is active, else 0.
     */
    uint32_t (*get_audio_active)(void);

    /**
     * Sets the audio handler, or removes it with NULL. The host calls it on its main thread
     * inside pp_audio_set_active when the value changes, not when the handler is set, so the fork
     * reads the value with get_audio_active after it registered. When set_audio_handler returns,
     * no call of the handler that it replaced is running. The handler stays registered when the
     * session ends, because the fork's library stays loaded. Version 6 appended this member.
     *
     * Lock order: the host holds the handler's lock while a handler runs, so no thread may call
     * set_audio_handler while it holds a lock that the handler takes.
     *
     * @param handler The handler, or NULL.
     * @param user_data A value passed to every call of the handler.
     * @return PP_WINE_OK; PP_WINE_E_BUSY when called from inside the handler.
     */
    int32_t (*set_audio_handler)(pp_wine_audio_handler_t handler, void *user_data);

    /**
     * Sets the input handler, or removes it with NULL. Until a handler is set, the host discards
     * keys, mouse events and touches, and it also discards what waits in the queue when the
     * handler changes. When set_input_handler returns, no call of the handler that it replaced is
     * running. The handler stays registered when the session ends, because the fork's library
     * stays loaded. Version 8 appended this member.
     *
     * Lock order: the host holds the handler's lock while a handler runs, so no thread may call
     * set_input_handler while it holds a lock that the handler takes, and a thread that thread
     * control can interrupt blocks its signals around the call.
     *
     *  handler The handler, or NULL.
     *  user_data A value passed to every call of the handler.
     *  PP_WINE_OK; PP_WINE_E_BUSY when called from inside the handler.
     */
    int32_t (*set_input_handler)(pp_wine_input_handler_t handler, void *user_data);

    /**
     * Takes up to capacity events out of the input queue, the oldest first. A call lets the host
     * call the handler again before it looks into the queue, so a fork that drains until count and
     * lost are both 0 misses nothing. Any thread, but only one at a time: the fork makes sure of
     * that. It takes no lock. Version 8 appended this member.
     *
     * Memory: the host writes at most capacity events into the caller's array.
     *
     *  events Receives the events. May be NULL when capacity is 0.
     *  capacity How many events the array holds. A call with 0 does nothing: it takes
     * no event, reports no loss and does not let the host call the handler again.
     *  count Receives how many events were written.
     *  lost Receives how many events the full queue dropped, once everything that was queued
     * before the newest of them is out, where the call stops; 0 until then. Releases of keys and
     * buttons can be among them, so after this call's events the fork lets go of what it holds.
     *  PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for a NULL count or lost, or for NULL events
     * with a capacity above 0.
     */
    int32_t (*drain_input)(pp_wine_input_event_t *events, uint32_t capacity, uint32_t *count,
                           uint32_t *lost);

    /**
     * Reads the newest state of a gamepad slot. It takes no lock, so any thread may call it as
     * often as a game polls its gamepads. Version 8 appended this member.
     *
     * Memory: the host writes the caller's struct, up to its own size.
     *
     *  slot The player slot, 0 to PP_WINE_GAMEPAD_SLOTS - 1.
     *  gamepad The caller's struct, with struct_size set to at least
     * sizeof(pp_wine_gamepad_t) of version 8. The host leaves struct_size as it is.
     *  PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for another slot, for NULL, or for a
     * struct_size smaller than the struct of version 8.
     */
    int32_t (*get_gamepad)(uint32_t slot, pp_wine_gamepad_t *gamepad);

    /**
     * Takes the token that the app gave the host with pp_steam_set_token, for the Dock host (C-0005
     * sections 2 and 3): one secret of the Steam account's name and the refresh token, opaque to
     * the host and to the fork (paneport/steam.h). A call that succeeds zeroes the host's copy, so
     * that the next one finds none. The fork zeroes every copy that it makes on the way, and never
     * writes the token, or its size, to a log, a debug channel or a file. Version 9 appended this
     * member.
     *
     * Lock order: the host holds a lock while it copies, inside which it takes no other. A
     * thread that thread control can interrupt blocks its signals around the call, and buffer is
     * memory that the write cannot fault on, because a fault that left the call would keep the
     * lock.
     *
     * Memory: the host writes at most capacity bytes into the caller's buffer, without a
     * terminating NUL.
     *
     * @param buffer Receives the token. May be NULL when capacity is 0.
     * @param capacity How many bytes the buffer holds; PP_WINE_STEAM_TOKEN_MAX_BYTES is always
     * enough.
     * @param size Receives how many bytes the token has: 0 when there is none, because the app
     * set none, it was taken already or the session ended.
     * @return PP_WINE_OK, also when there is no token; PP_WINE_E_INVALID_ARGUMENT for a NULL
     * size, for a NULL buffer with a capacity above 0, with *size 0, or for a buffer that is too
     * small, with *size the size that the token needs and the token left in place.
     */
    int32_t (*take_steam_token)(char *buffer, uint32_t capacity, uint32_t *size);

    /**
     * Holds the calling thread until its swapchain's next present may go out under the frame rate
     * cap of pp_frames_set_cap or, without one, under the heat cap of pp_frames_set_heat_caps, and
     * returns at once when neither is set. The wait is one period of the cap at most, or a few when
     * several threads present. The fork calls it on any thread, once before each time that it asks
     * the layer for a drawable, also when the layer then gives none. It takes no lock and allocates
     * nothing, so a thread may end inside it: the fork calls it with no lock held, no drawable
     * taken and its signals open, so that a program that ends in the wait leaves nothing behind for
     * which a detach would wait. Version 10 appended this member.
     */
    void (*wait_for_present)(void);

    /**
     * Registers a process that a process of the session is about to start, and gives it the handle
     * by which the fork then reports its start (process_started) and its end (process_exited), once
     * each. The fork calls it on a thread of the parent, before the new process has a thread. After
     * a call that succeeds the fork always reports an end, also when the creation of the process
     * then fails: without a start, and with exit code 1. Version 11 appended this member.
     *
     * Lock order: the host takes a lock of its own, inside which it takes none of the fork's, with
     * the signal of thread control blocked on the calling thread, as in process_started.
     *
     * @param parent The host's handle of the process that starts the new one.
     * @param role What the new process is to the session, one of the PP_WINE_ROLE_ values, which
     * the events about it carry.
     * @param process Receives the new process's handle, which is never 0 and never given twice.
     * @return PP_WINE_OK; PP_WINE_E_INVALID_ARGUMENT for a NULL process, an unknown role or a
     * parent that the host does not know; PP_WINE_E_BUSY when the host's table is full of processes
     * that have not ended; PP_WINE_E_SYSTEM when the session does not run, because its stop began
     * or it ended. After an error the fork does not start the process.
     */
    int32_t (*register_process)(uint64_t parent, uint32_t role, uint64_t *process);

    /**
     * Reports, at the session's end, a process one of whose threads has not ended within the fork's
     * bounded wait. Windows saw the process end long ago, and process_exited reported it then, but
     * its memory stays in use until the app restarts. The fork calls it once for each such process,
     * on a thread that the host created for the session, before that thread returns, and the host
     * puts their number into the session-ended event. Version 11 appended this member.
     *
     * @param process The host's handle of the process, as the launch or register_process gave it.
     */
    void (*process_left)(uint64_t process);
} pp_wine_bridge_t;

#ifdef __cplusplus
}
#endif

#endif /* PP_WINE_BRIDGE_H */

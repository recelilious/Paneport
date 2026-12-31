// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The scripted input of the case "input" (S6.1.3, S6.1.4; docs/design/input.md section 11): the
// sequence of steps that the harness's child plays through pp_input_submit while input.exe runs,
// with the lines that input.exe must print for each step, and the log in which the child collects
// the program's lines. The script is data, so that a unit test can check it against the expected
// output of the case without a session. Nothing here needs the host, Wine or macOS.
//
// A step is one call of pp_input_submit and the lines that it must make the program print, in
// order. The child submits a step, waits until the program has printed the step's lines, and only
// then submits the next one, because a gamepad is state, not an event: a writer that is faster
// than the program's polling would hide states. The steps of keys and the mouse wait too, except
// that a burst is one batch of 8 to 16 events whose order the lines show. One step fills the host's
// queue while the program reads nothing, so that the releases of what is held get lost.
//
// The script assumes the display of tests/runtime/cases/input.json, 512 x 256 points at scale 2,
// which is a monitor of 1024 x 512 pixels: the driver maps an absolute position to the pixel
// (x * 1024) >> 16 and (y * 512) >> 16, so the script's positions are multiples of 64 and 128.
//
// Every function here runs on the harness's child; the log may be added to from any thread.

#ifndef PP_HARNESS_INPUT_SCRIPT_H
#define PP_HARNESS_INPUT_SCRIPT_H

#include <pthread.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "paneport/input.h"

// The most events and the most lines of one step.
#define PP_INPUT_STEP_MAX_EVENTS 16U
#define PP_INPUT_STEP_MAX_LINES 40U

// The monitor that the script assumes, in pixels: the case's display in points times its scale.
#define PP_INPUT_SCRIPT_WIDTH 1024
#define PP_INPUT_SCRIPT_HEIGHT 512

// The longest that the whole sequence may take from "input: ready" to its last line, and the
// longest that one step may wait for its lines, in seconds.
#define PP_INPUT_SEQUENCE_SECONDS 60U
#define PP_INPUT_STEP_SECONDS 5U

// The same for the scripts of direct_input.exe. In its first step the program describes the gamepad
// through DirectInput, WMI, SetupDi and raw input, whose libraries it then loads and runs for the
// first time, and it asks the three lists again whenever a gamepad comes or goes.
#define PP_INPUT_DIRECT_SEQUENCE_SECONDS 120U
#define PP_INPUT_DIRECT_STEP_SECONDS 30U

// The same for the case "kill_in_input_drain", whose steps start and end processes. A step has more
// time than the program's own bounds for it add up to, so that the program says itself which of
// them failed.
#define PP_INPUT_DRAIN_SEQUENCE_SECONDS 240U
#define PP_INPUT_DRAIN_STEP_SECONDS 150U

// The longest that the one step of closing.exe may wait for its lines, in seconds; the sequence has
// PP_INPUT_SEQUENCE_SECONDS. Before its last line the program flushes a file through to the disk
// and writes a value of the registry, which on a loaded machine takes longer than a key's way.
#define PP_INPUT_CLOSE_STEP_SECONDS 30U

// How many moves of that case go in one direction before as many go back, one pixel each. They stay
// on the monitor, wherever the pointer was at the start.
#define PP_INPUT_DRAIN_TURN 256U

// How long the child waits after the last step for a line that no step expects, in milliseconds.
#define PP_INPUT_SETTLE_MILLISECONDS 300U

// The program's first line, which the sequence waits for, and the file in the program's drive C:
// that ends the program, relative to the prefix.
#define PP_INPUT_READY_LINE "input: ready"
#define PP_INPUT_DONE_FILE "drive_c/paneport-tests/input-done"

// What a step is, for the statistics of the delay and for the checks of the script.
typedef enum pp_input_step_kind_t {
    // A gamepad state, which the program polls.
    PP_INPUT_STEP_PAD = 1,
    // Keys and mouse events that the program reads from its message queue.
    PP_INPUT_STEP_DEVICE,
    // One batch of 8 to 16 key and mouse events whose order is the check; it takes no part in the
    // statistics of the delay.
    PP_INPUT_STEP_BURST,
    // A loss: the program has stopped reading (input.exe --stall), and pp_input_play_loss fills the
    // host's queue around the step's events. They are presses, then releases, which get lost, and
    // last a gamepad state, after which the program reads again. It takes no part in the statistics
    // of the delay.
    PP_INPUT_STEP_LOSS,
    // A step without events of its own: one move after another (pp_input_drain_move), without a
    // pause, until the program prints the step's first line. It takes no part in the statistics of
    // the delay.
    PP_INPUT_STEP_MOVES,
} pp_input_step_kind_t;

// The picture that the layer must show once a step's lines arrived (the cases "window" and
// "screen_sizes").
typedef struct pp_input_picture_t {
    // The size of the drawable, unless the case names one.
    uint32_t width;
    uint32_t height;
    // One letter for each point of PP_LAYER_POINTS: 'i' for the color of the program's picture,
    // 'b' for that of its border, 'm' for that of the box and of the marks on screen_sizes.exe's
    // border, 'k' for the black beside it, '.' for a point that is not checked.
    const char *points;
    uint8_t inside[3];
    // Where the program's box lies above the picture, as left, top, width and height in shares of
    // the layer, or NULL for no box.
    const double *box;
    // The colors at the points of PP_LAYER_QUARTERS, or NULL to check none of them.
    const uint8_t (*quarters)[3];
} pp_input_picture_t;

// One step. The events end at the first one whose kind is 0, and the lines at the first NULL.
// A line is the whole line as the program prints it, such as "input: pad 0 connected".
typedef struct pp_input_step_t {
    const char *name;
    pp_input_step_kind_t kind;
    pp_input_event_t events[PP_INPUT_STEP_MAX_EVENTS];
    const char *lines[PP_INPUT_STEP_MAX_LINES];
    // NULL when the step checks no picture.
    const pp_input_picture_t *picture;
} pp_input_step_t;

// The steps of the sequence, in order.
size_t pp_input_script_count(void);
const pp_input_step_t *pp_input_script_step(size_t index);

// The steps of the case "smoke", in order: slot 0 only, for tests/win32/programs/smoke.c. The
// lines of the whole smoke script follow the ready line in tests/runtime/expected/smoke.txt.
size_t pp_input_smoke_count(void);
const pp_input_step_t *pp_input_smoke_step(size_t index);

// The steps of the cases of Windows.Gaming.Input, in order: gamepad states alone, in all four
// slots, for tests/win32/programs/gaming_input.c.
size_t pp_input_gaming_count(void);
const pp_input_step_t *pp_input_gaming_step(size_t index);

// The steps of the cases of DirectInput, in order: gamepad states alone, in all four slots for its
// devices, in two for the count of a game that reads XInput too, which ends with one gamepad, and
// in two for the joysticks of winmm.dll. All are for tests/win32/programs/direct_input.c.
size_t pp_input_direct_count(void);
const pp_input_step_t *pp_input_direct_step(size_t index);
size_t pp_input_one_pad_count(void);
const pp_input_step_t *pp_input_one_pad_step(size_t index);
size_t pp_input_joysticks_count(void);
const pp_input_step_t *pp_input_joysticks_step(size_t index);

// The step of the input "close", for tests/win32/programs/closing.c: Alt+F4, after which the
// program says what it kept and ends by itself.
size_t pp_input_close_count(void);
const pp_input_step_t *pp_input_close_step(size_t index);

// The steps of the input "window", in order, for tests/win32/programs/small_window.c, whose window
// covers only a part of the monitor. Most of them are touches, and each says what the layer shows.
size_t pp_input_window_count(void);
const pp_input_step_t *pp_input_window_step(size_t index);

// The steps of the input "screen_sizes", in order, for tests/win32/programs/screen_sizes.c, which
// switches the monitor to other sizes. Most of them are touches, and each says what the layer
// shows.
size_t pp_input_screen_sizes_count(void);
const pp_input_step_t *pp_input_screen_sizes_step(size_t index);

// The steps of the check program, src/guest/gamecheck. "gamecheck" plays every key place, button,
// end of an axis, trigger, slot and part of the mouse into gamecheck_test.exe --lit, which prints
// what is lit; it takes longer than the other scripts. "product" and "quit" are those of the cases
// gamecheck_product and gamecheck_quit_only, for gamecheck.exe as it ships.
#define PP_INPUT_GAMECHECK_SEQUENCE_SECONDS 120U
size_t pp_input_gamecheck_count(void);
const pp_input_step_t *pp_input_gamecheck_step(size_t index);
size_t pp_input_product_count(void);
const pp_input_step_t *pp_input_product_step(size_t index);
size_t pp_input_quit_count(void);
const pp_input_step_t *pp_input_quit_step(size_t index);

// What gamecheck.exe prints before the first step of "product" and "quit", the start of the lines
// that the log of those cases collects, and of the line that it leaves out, whose frame rates
// differ from run to run.
#define PP_INPUT_CHECK_READY_LINES 2U
extern const char *const pp_input_check_ready[PP_INPUT_CHECK_READY_LINES];
#define PP_INPUT_CHECK_PREFIX "gamecheck: "
#define PP_INPUT_CHECK_SUMS "gamecheck: sums: "

// The colors of the border and of the box of small_window.exe.
extern const uint8_t pp_input_window_border[3];
extern const uint8_t pp_input_window_box[3];

// The steps of the case "kill_in_input_drain", in order, for tests/win32/programs/proc_input.c: the
// keys that the parent waits for, one move for the child that is ended in its window procedure, and
// moves for each child that is ended while it takes them. Their lines are all that the program
// prints between the ready line and its result.
size_t pp_input_drain_count(void);
const pp_input_step_t *pp_input_drain_step(size_t index);

// Writes move number index of the steps of the kind PP_INPUT_STEP_MOVES, counted through all of
// them, to event. The driver adds up the moves that it takes at once and drops a sum of 0, so the
// pointer goes one way for PP_INPUT_DRAIN_TURN moves, and then as far back.
void pp_input_drain_move(size_t index, pp_input_event_t *event);

// The steps of the case "input_text", in order: one character of the phone's keyboard each, for
// input.exe --no-raw.
size_t pp_input_text_count(void);
const pp_input_step_t *pp_input_text_step(size_t index);

// The start of every line that the case "smoke", the cases of closing.exe and those of
// Windows.Gaming.Input and DirectInput collect in the log. Their programs print other lines before
// the ready line and after the last step, which the log leaves out.
#define PP_INPUT_TRANSCRIPT_PREFIX "input: "

// How many events and lines a step has.
size_t pp_input_step_event_count(const pp_input_step_t *step);
size_t pp_input_step_line_count(const pp_input_step_t *step);

// Submits a batch of events for pp_input_play_loss, as pp_input_submit does. Returns false when
// that failed, and otherwise says in dropped how many events of the batch the host dropped.
typedef bool (*pp_input_submit_batch_t)(void *context, const pp_input_event_t *events,
                                        uint32_t count, uint32_t *dropped);

// Plays a step of the kind PP_INPUT_STEP_LOSS: fills half of the host's queue with events that make
// the program print nothing, submits the step's presses, which the queue must take, fills the queue
// until the host drops an event, submits the releases, each of which the host must drop, and then
// the gamepad state, which takes no place in the queue. Returns false, with a message, when a
// submit fails, when a press is dropped or a release is not, and when the queue takes twice what it
// holds, since something then still reads it.
bool pp_input_play_loss(const pp_input_step_t *step, pp_input_submit_batch_t submit, void *context,
                        char *message, size_t message_size);

// --- The program's lines -------------------------------------------------------------------

#define PP_INPUT_LOG_LINES 1024U
#define PP_INPUT_LOG_LINE_SIZE 128U

// The lines of the program since its start, each with the time at which the log got it. A line
// longer than PP_INPUT_LOG_LINE_SIZE - 1 is cut, which makes it differ from every line of the
// script. Lines past PP_INPUT_LOG_LINES are counted and not kept.
typedef struct pp_input_log_t {
    pthread_mutex_t mutex;
    pthread_cond_t changed;
    size_t count;
    size_t overflow;
    char lines[PP_INPUT_LOG_LINES][PP_INPUT_LOG_LINE_SIZE];
    uint64_t arrived[PP_INPUT_LOG_LINES];
} pp_input_log_t;

// Starts the log empty. Returns false when the lock cannot be made.
bool pp_input_log_init(pp_input_log_t *log);
void pp_input_log_destroy(pp_input_log_t *log);

// Adds a line of the program. Thread rule: any.
void pp_input_log_add(pp_input_log_t *log, const char *line);

// How many lines the log holds, and how many it had to drop.
size_t pp_input_log_count(pp_input_log_t *log);
size_t pp_input_log_overflow(pp_input_log_t *log);

// Copies line number index of the log to line, cut to size, or an empty text when there is none.
void pp_input_log_read(pp_input_log_t *log, size_t index, char *line, size_t size);

// How a wait for lines ended.
typedef enum pp_input_wait_t {
    // The log holds all the lines, each equal to the one expected.
    PP_INPUT_WAIT_OK = 0,
    // A line of the log differs from the one expected; the message names both.
    PP_INPUT_WAIT_MISMATCH,
    // The time passed before all the lines arrived.
    PP_INPUT_WAIT_TIMEOUT,
    // The callback said that the program is gone.
    PP_INPUT_WAIT_CANCELLED,
} pp_input_wait_t;

// Waits until the log holds count lines from index first on, and compares each with the line of
// the same place in lines, as soon as it arrives, so that a wrong line ends the wait at once. At
// most timeout_milliseconds pass; cancelled, which may be NULL, is asked about at every look at the
// log, at least every 50 ms, with its context and ends the wait with PP_INPUT_WAIT_CANCELLED when
// it returns true and the lines are still not all there: a program may end right after its last
// line, which arrives before the news of the end. Between two looks the wait sleeps on the log's
// condition variable, which a new line wakes, for 50 ms at most; when idle is not NULL, it calls
// idle instead, with its context and 10 ms in nanoseconds, during which the caller's thread may do
// other work, such as run its main run loop (main_loop.h). The callbacks run without the log's
// lock. The time at which the first of the lines arrived, in nanoseconds of the monotonic clock,
// goes to first_arrival when it is not NULL and the wait did not time out before it. A message for
// the outcomes other than OK goes to message. Lines beyond the expected ones are not looked at.
pp_input_wait_t pp_input_log_wait(pp_input_log_t *log, size_t first, const char *const *lines,
                                  size_t count, unsigned timeout_milliseconds,
                                  bool (*cancelled)(void *), void (*idle)(void *, long),
                                  void *context, uint64_t *first_arrival, char *message,
                                  size_t message_size);

// The time now on the monotonic clock, in nanoseconds, as the log's arrival times are taken.
uint64_t pp_input_now_nanoseconds(void);

// --- The delay from a submit to the program's line ---------------------------------------------

#define PP_INPUT_LATENCY_SAMPLES 256U

// The delays of one group of steps, in nanoseconds. Samples past the capacity are not kept.
typedef struct pp_input_latency_t {
    uint64_t samples[PP_INPUT_LATENCY_SAMPLES];
    size_t count;
} pp_input_latency_t;

void pp_input_latency_add(pp_input_latency_t *latency, uint64_t nanoseconds);

// The p-th percentile of the samples, p from 0 to 100, by the nearest rank, or 0 when there are
// none. It sorts a copy, so the samples stay in their order.
uint64_t pp_input_latency_percentile(const pp_input_latency_t *latency, unsigned percent);

// Writes "<label>: <n> steps, median 1.2 ms, 95th percentile 3.4 ms, maximum 5.6 ms", or the label
// and "no steps". The delays are never a criterion.
void pp_input_latency_summary(const pp_input_latency_t *latency, const char *label, char *text,
                              size_t size);

#endif

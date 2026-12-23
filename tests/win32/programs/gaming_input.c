// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// gaming_input.exe, the test program of the gamepads of Windows.Gaming.Input (docs/design/input.md
// section 5): it asks the classes Gamepad and RawGameController, as newer games do instead of
// XInput, and prints one line for each controller that comes or goes and for each change of a
// reading, so that the harness can play its script of gamepad states and compare. Every line about
// a controller starts with "input: ", as those of input.exe do.
//
// The arguments:
//
//   --xinput NAME   also reads the same gamepads with NAME, xinput1_4.dll or xinput1_3.dll, and
//                   checks at each look that both interfaces give the same state, except for a
//                   gamepad that was not used yet, which reads all zero
//   --late          needs --xinput: asks for Windows.Gaming.Input only once XInput shows a gamepad
//                   in slot 0, as a game does that starts with a controller already there
//   --lists         registers no handler and finds the gamepads in the list alone
//   --seconds N     ends after N seconds, from 1 to 3600; the default is 60
//
// The program also ends when the file C:\paneport-tests\input-done exists. It then prints the
// result line and exits with 0, or with 1 when a check failed. An unknown argument exits with 2.
//
// Before it is ready, the program prints how long the first activation took, which a factory that
// waits for a service would show, and how many controllers the two lists hold; with --late it does
// so after "ready", and the lists must hold the gamepad already. It loads the libraries before
// "ready" in any case, since the harness counts the time from there on. At the end it prints what
// the lists hold then, how many of the gamepads that were there first gave an added event too, and
// how often a handler ran that takes itself off.
//
// The events come on a thread of the interface. Their handlers hand each one to the main thread and
// wait until it is done with it. The main thread calls the interface meanwhile, so an
// implementation that holds a lock across a handler makes the wait time out, which fails a check.
// Only the main thread prints.

#define COBJMACROS
#define INITGUID

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <windows.h>

#include <roapi.h>
#include <winstring.h>

#define WIDL_using_Windows_Foundation
#define WIDL_using_Windows_Foundation_Collections
#define WIDL_using_Windows_Gaming_Input
#include <windows.gaming.input.h>

#include "test_output.h"

// As many controllers as the host has slots. A controller gets the lowest free number.
#define PADS 4U
// The buttons, switches and axes that a line has room for.
#define MAX_BUTTONS 16
#define MAX_SWITCHES 1
#define MAX_AXES 6
// How often the main thread reads the controllers, in milliseconds.
#define POLL_MILLISECONDS 2U
// How often it looks at the file that ends the program, in milliseconds.
#define DONE_MILLISECONDS 20U
// How long a handler waits for the main thread, in milliseconds.
#define HANDLER_MILLISECONDS 10000U
// The longest that the first activation may take, in milliseconds. A game asks on its main thread.
#define ACTIVATION_MILLISECONDS 5000U

#define DEFAULT_SECONDS 60U
#define MAX_SECONDS 3600U

#define TEXT_MAX_CHARS 64U
#define LINE_MAX_CHARS 256U

// A half of the smallest step of a stick, 1/32768, as a tolerance of the comparison with XInput.
#define HALF_STEP (1.0 / 65536.0)

// XInput's types, as in input.c.
struct xinput_gamepad {
    WORD buttons;
    BYTE left_trigger;
    BYTE right_trigger;
    SHORT left_x;
    SHORT left_y;
    SHORT right_x;
    SHORT right_y;
};

struct xinput_state {
    DWORD packet;
    struct xinput_gamepad gamepad;
};

typedef DWORD(WINAPI *xinput_get_state_function)(DWORD slot, struct xinput_state *state);

struct options {
    const char *xinput;
    unsigned seconds;
    bool late;
    bool lists;
};

// What the program uses of combase.dll.
struct winrt {
    HRESULT(WINAPI *initialize)(RO_INIT_TYPE type);
    HRESULT(WINAPI *get_factory)(HSTRING name, REFIID iid, void **factory);
    HRESULT(WINAPI *create_string)(LPCWSTR text, UINT32 length, HSTRING *string);
    HRESULT(WINAPI *delete_string)(HSTRING string);
    LPCWSTR(WINAPI *string_buffer)(HSTRING string, UINT32 *length);
};

// A reading of RawGameController, without its time, which changes with every call.
struct raw_reading {
    boolean buttons[MAX_BUTTONS];
    GameControllerSwitchPosition switches[MAX_SWITCHES];
    DOUBLE axes[MAX_AXES];
};

// One controller: its two objects, what was printed of each last, and the objects of the controller
// that had the number before it.
struct pad {
    IRawGameController *raw;
    IGamepad *gamepad;
    INT32 button_count;
    INT32 switch_count;
    INT32 axis_count;
    struct raw_reading last_raw;
    GamepadReading last_gamepad;
    UINT64 raw_time;
    // Set once XInput shows the slot empty: from then on this controller is gone, and what XInput
    // shows next is another one, whose events may still be to come.
    bool left;
    // Whether the first list held it, and how many added events came for the gamepad.
    bool listed;
    unsigned heard;
    IRawGameController *old_raw;
    IGamepad *old_gamepad;
};

enum event_kind { RAW_ADDED, GAMEPAD_ADDED, RAW_REMOVED, GAMEPAD_REMOVED };

struct program;

// The handler of one event. The two interfaces differ in the type of the sender's argument alone.
struct handler {
    union {
        IEventHandler_RawGameController raw;
        IEventHandler_Gamepad gamepad;
    } typed;
    enum event_kind kind;
    struct program *program;
    EventRegistrationToken token;
};

// A handler that takes itself off while it runs, and calls the interface from its own thread.
struct self_remover {
    IEventHandler_Gamepad typed;
    struct program *program;
    EventRegistrationToken token;
    volatile LONG calls;
    volatile LONG failures;
};

struct program {
    struct pp_test_run *run;
    struct winrt winrt;
    xinput_get_state_function get_state;
    IRawGameControllerStatics *raw_statics;
    IGamepadStatics *gamepad_statics;
    IGamepadStatics2 *gamepad_statics2;
    struct handler handlers[4];
    struct self_remover self_remover;
    struct pad pads[PADS];
    // How many gamepads the program knows, how many of those that the first list held gave an
    // added event, and whether the list is all that the program asks (--lists).
    unsigned known;
    unsigned listed_heard;
    bool lists_only;
    // The event that a handler hands over: the lock lets one handler in at a time, arrived tells
    // the main thread, answered the handler, and stop ends every wait of a handler.
    SRWLOCK lock;
    HANDLE arrived;
    HANDLE answered;
    HANDLE stop;
    enum event_kind event;
    IUnknown *event_object;
    // Set by a handler that waited in vain.
    volatile LONG handler_timed_out;
    // Set by the first failure of a check that every look repeats, so that it prints once.
    bool reading_failed;
    bool time_failed;
    bool old_failed;
    bool agreement_failed;
    // How many states other than the neutral one both interfaces gave alike.
    unsigned agreed;
};

// Keeps the first failure of several calls.
static void keep_failure(HRESULT *status, HRESULT next) {
    if (SUCCEEDED(*status)) {
        *status = next;
    }
}

// A failed check that every look would repeat prints only the first time.
static void check_once(struct program *program, bool *failed, bool passed, const char *what) {
    if (!passed && !*failed) {
        *failed = true;
        (void)pp_test_check(program->run, false, what);
    }
}

// ---- Arguments ------------------------------------------------------------------------------

static bool bad_argument(const char *problem, const char *argument) {
    (void)fprintf(stderr, "gaming_input: %s: %s\n", problem, argument);
    return false;
}

static bool read_value_option(const char *name, const char *value, struct options *options) {
    if (value == NULL) {
        return bad_argument("missing value after", name);
    }
    if (strcmp(name, "--xinput") == 0) {
        if (strcmp(value, "xinput1_4.dll") != 0 && strcmp(value, "xinput1_3.dll") != 0) {
            return bad_argument("not xinput1_4.dll or xinput1_3.dll", value);
        }
        options->xinput = value;
        return true;
    }
    char *end = NULL;
    const unsigned long seconds = strtoul(value, &end, 10);
    if (end == value || *end != '\0' || seconds < 1UL || seconds > MAX_SECONDS) {
        return bad_argument("not a number from 1 to 3600", value);
    }
    options->seconds = (unsigned)seconds;
    return true;
}

static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        const char *argument = argv[index];
        if (strcmp(argument, "--xinput") == 0 || strcmp(argument, "--seconds") == 0) {
            index++;
            if (!read_value_option(argument, index < argc ? argv[index] : NULL, options)) {
                return false;
            }
        } else if (strcmp(argument, "--late") == 0) {
            options->late = true;
        } else if (strcmp(argument, "--lists") == 0) {
            options->lists = true;
        } else {
            return bad_argument("unknown argument", argument);
        }
    }
    if (options->late && options->xinput == NULL) {
        return bad_argument("needs --xinput", "--late");
    }
    return true;
}

// ---- The handlers, on a thread of the interface ----------------------------------------------

static HRESULT hand_over(const struct handler *handler, IUnknown *object) {
    struct program *program = handler->program;
    AcquireSRWLockExclusive(&program->lock);
    (void)ResetEvent(program->answered);
    program->event = handler->kind;
    program->event_object = object;
    // The main thread releases it, since after a timeout it may still use the object.
    (void)IUnknown_AddRef(object);
    (void)SetEvent(program->arrived);
    const HANDLE waits[] = {program->answered, program->stop};
    if (WaitForMultipleObjects(2U, waits, FALSE, HANDLER_MILLISECONDS) == WAIT_TIMEOUT) {
        (void)InterlockedExchange(&program->handler_timed_out, 1);
    }
    ReleaseSRWLockExclusive(&program->lock);
    return S_OK;
}

// The handlers are part of the program's own memory and stay until its end, so they are not
// counted.
static HRESULT query_handler(void *self, REFIID wanted, REFIID own, void **out) {
    if (IsEqualGUID(wanted, &IID_IUnknown) || IsEqualGUID(wanted, &IID_IAgileObject) ||
        IsEqualGUID(wanted, own)) {
        *out = self;
        return S_OK;
    }
    *out = NULL;
    return E_NOINTERFACE;
}

static HRESULT STDMETHODCALLTYPE raw_handler_query(IEventHandler_RawGameController *self,
                                                   REFIID iid, void **out) {
    return query_handler(self, iid, &IID_IEventHandler_RawGameController, out);
}

static ULONG STDMETHODCALLTYPE raw_handler_count(IEventHandler_RawGameController *self) {
    (void)self;
    return 1U;
}

static HRESULT STDMETHODCALLTYPE raw_handler_invoke(IEventHandler_RawGameController *self,
                                                    IInspectable *sender,
                                                    IRawGameController *controller) {
    (void)sender;
    return hand_over(CONTAINING_RECORD(self, struct handler, typed.raw), (IUnknown *)controller);
}

static HRESULT STDMETHODCALLTYPE gamepad_handler_query(IEventHandler_Gamepad *self, REFIID iid,
                                                       void **out) {
    return query_handler(self, iid, &IID_IEventHandler_Gamepad, out);
}

static ULONG STDMETHODCALLTYPE gamepad_handler_count(IEventHandler_Gamepad *self) {
    (void)self;
    return 1U;
}

static HRESULT STDMETHODCALLTYPE gamepad_handler_invoke(IEventHandler_Gamepad *self,
                                                        IInspectable *sender, IGamepad *gamepad) {
    (void)sender;
    return hand_over(CONTAINING_RECORD(self, struct handler, typed.gamepad), (IUnknown *)gamepad);
}

static HRESULT STDMETHODCALLTYPE self_remover_invoke(IEventHandler_Gamepad *self,
                                                     IInspectable *sender, IGamepad *gamepad) {
    struct self_remover *handler = CONTAINING_RECORD(self, struct self_remover, typed);
    struct program *program = handler->program;
    IVectorView_Gamepad *gamepads = NULL;
    IGameController *controller = NULL;
    IRawGameController *raw = NULL;
    (void)sender;
    (void)InterlockedIncrement(&handler->calls);
    HRESULT status = IGamepadStatics_remove_GamepadAdded(program->gamepad_statics, handler->token);
    keep_failure(&status, IGamepadStatics_get_Gamepads(program->gamepad_statics, &gamepads));
    if (gamepads != NULL) {
        (void)IVectorView_Gamepad_Release(gamepads);
    }
    keep_failure(&status,
                 IGamepad_QueryInterface(gamepad, &IID_IGameController, (void **)&controller));
    if (controller != NULL) {
        keep_failure(&status, IRawGameControllerStatics_FromGameController(program->raw_statics,
                                                                           controller, &raw));
        (void)IGameController_Release(controller);
    }
    if (raw == NULL || FAILED(status)) {
        (void)InterlockedIncrement(&handler->failures);
    }
    if (raw != NULL) {
        (void)IRawGameController_Release(raw);
    }
    return S_OK;
}

static IEventHandler_RawGameControllerVtbl s_raw_handler = {
    raw_handler_query,
    raw_handler_count,
    raw_handler_count,
    raw_handler_invoke,
};
static IEventHandler_GamepadVtbl s_gamepad_handler = {
    gamepad_handler_query,
    gamepad_handler_count,
    gamepad_handler_count,
    gamepad_handler_invoke,
};
static IEventHandler_GamepadVtbl s_self_remover = {
    gamepad_handler_query,
    gamepad_handler_count,
    gamepad_handler_count,
    self_remover_invoke,
};

// ---- Readings --------------------------------------------------------------------------------

static bool read_raw(const struct pad *pad, IRawGameController *raw, struct raw_reading *reading,
                     UINT64 *time) {
    memset(reading, 0, sizeof *reading);
    return SUCCEEDED(IRawGameController_GetCurrentReading(
        raw, (UINT32)pad->button_count, reading->buttons, (UINT32)pad->switch_count,
        reading->switches, (UINT32)pad->axis_count, reading->axes, time));
}

static bool same_gamepad(const GamepadReading *left, const GamepadReading *right) {
    if (left->Buttons != right->Buttons || left->LeftTrigger != right->LeftTrigger ||
        left->RightTrigger != right->RightTrigger) {
        return false;
    }
    if (left->LeftThumbstickX != right->LeftThumbstickX ||
        left->LeftThumbstickY != right->LeftThumbstickY) {
        return false;
    }
    if (left->RightThumbstickX != right->RightThumbstickX) {
        return false;
    }
    return left->RightThumbstickY == right->RightThumbstickY;
}

// The state of a controller at rest, from which the lines of a new one start: a stick stands in the
// middle of its axis, and the triggers, the last two axes, at the end.
static struct raw_reading raw_at_rest(void) {
    struct raw_reading rest = {.axes = {0.5, 0.5, 0.5, 0.5, 0.0, 0.0}};
    return rest;
}

static bool same_raw(const struct raw_reading *left, const struct raw_reading *right) {
    if (memcmp(left->buttons, right->buttons, sizeof left->buttons) != 0 ||
        left->switches[0] != right->switches[0]) {
        return false;
    }
    for (int axis = 0; axis < MAX_AXES; axis++) {
        if (left->axes[axis] != right->axes[axis]) {
            return false;
        }
    }
    return true;
}

static void say_gamepad(struct program *program, unsigned number, const GamepadReading *reading) {
    pp_test_line(program->run,
                 "input: pad %u gamepad buttons=%08x lt=%.6f rt=%.6f lx=%.6f ly=%.6f rx=%.6f "
                 "ry=%.6f",
                 number, (unsigned)reading->Buttons, reading->LeftTrigger, reading->RightTrigger,
                 reading->LeftThumbstickX, reading->LeftThumbstickY, reading->RightThumbstickX,
                 reading->RightThumbstickY);
}

// The buttons print in the order of their numbers, a 1 for each that is down.
static void say_raw(struct program *program, unsigned number, const struct pad *pad) {
    char buttons[MAX_BUTTONS + 1] = "";
    for (int button = 0; button < pad->button_count; button++) {
        buttons[button] = pad->last_raw.buttons[button] ? '1' : '0';
    }
    const DOUBLE *axes = pad->last_raw.axes;
    pp_test_line(program->run,
                 "input: pad %u raw buttons=%s switch=%d axes=%.6f %.6f %.6f %.6f %.6f %.6f",
                 number, buttons, (int)pad->last_raw.switches[0], axes[0], axes[1], axes[2],
                 axes[3], axes[4], axes[5]);
}

// The buttons of an XInput state as GamepadButtons has them. Of two opposite directions of the
// d-pad neither counts, because the position of a switch cannot show them.
static unsigned expected_buttons(WORD xinput) {
    static const struct {
        unsigned xinput;
        unsigned gamepad;
    } pairs[] = {
        {0x0010U, GamepadButtons_Menu},
        {0x0020U, GamepadButtons_View},
        {0x1000U, GamepadButtons_A},
        {0x2000U, GamepadButtons_B},
        {0x4000U, GamepadButtons_X},
        {0x8000U, GamepadButtons_Y},
        {0x0001U, GamepadButtons_DPadUp},
        {0x0002U, GamepadButtons_DPadDown},
        {0x0004U, GamepadButtons_DPadLeft},
        {0x0008U, GamepadButtons_DPadRight},
        {0x0100U, GamepadButtons_LeftShoulder},
        {0x0200U, GamepadButtons_RightShoulder},
        {0x0040U, GamepadButtons_LeftThumbstick},
        {0x0080U, GamepadButtons_RightThumbstick},
    };
    unsigned held = xinput;
    if ((held & 0x0003U) == 0x0003U) {
        held &= ~0x0003U;
    }
    if ((held & 0x000cU) == 0x000cU) {
        held &= ~0x000cU;
    }
    unsigned buttons = 0U;
    for (size_t index = 0U; index < sizeof pairs / sizeof pairs[0]; index++) {
        if ((held & pairs[index].xinput) != 0U) {
            buttons |= pairs[index].gamepad;
        }
    }
    return buttons;
}

static bool same_stick(DOUBLE reading, SHORT xinput) {
    return fabs(reading - (xinput / (xinput < 0 ? 32768.0 : 32767.0))) < HALF_STEP;
}

static bool agrees(const GamepadReading *reading, const struct xinput_gamepad *xinput) {
    if ((unsigned)reading->Buttons != expected_buttons(xinput->buttons) ||
        fabs(reading->LeftTrigger - (xinput->left_trigger / 255.0)) > HALF_STEP ||
        fabs(reading->RightTrigger - (xinput->right_trigger / 255.0)) > HALF_STEP) {
        return false;
    }
    if (!same_stick(reading->LeftThumbstickX, xinput->left_x) ||
        !same_stick(reading->LeftThumbstickY, xinput->left_y)) {
        return false;
    }
    if (!same_stick(reading->RightThumbstickX, xinput->right_x)) {
        return false;
    }
    return same_stick(reading->RightThumbstickY, xinput->right_y);
}

// Reads slot number with XInput before and after the gamepad, and when nothing changed in between,
// both must have given the same state. A reading that serves an older state fails here. A gamepad
// that was not used yet reads all zero, its time too, and is left out.
static void compare_with_xinput(struct program *program, unsigned number, struct pad *pad) {
    struct xinput_state before = {0};
    struct xinput_state after = {0};
    GamepadReading reading = {0};
    const DWORD first = program->get_state(number, &before);
    const HRESULT status = IGamepad_GetCurrentReading(pad->gamepad, &reading);
    if (first != ERROR_SUCCESS || program->get_state(number, &after) != ERROR_SUCCESS) {
        pad->left = true;
    }
    if (pad->left || FAILED(status) || before.packet != after.packet || reading.Timestamp == 0U) {
        return;
    }
    const bool same = agrees(&reading, &after.gamepad);
    check_once(program, &program->agreement_failed, same,
               "XInput and Windows.Gaming.Input give the same state");
    const struct xinput_gamepad rest = {0};
    if (same && memcmp(&after.gamepad, &rest, sizeof rest) != 0) {
        program->agreed++;
    }
}

// The objects of a controller that is gone read as one at rest, also while another controller has
// its number.
static void check_old_objects(struct program *program, const struct pad *pad) {
    if (pad->old_gamepad == NULL || pad->old_raw == NULL) {
        return;
    }
    GamepadReading reading = {0};
    struct raw_reading raw;
    const struct raw_reading rest = raw_at_rest();
    const GamepadReading zero = {0};
    UINT64 time = 0U;
    bool resting = true;
    if (FAILED(IGamepad_GetCurrentReading(pad->old_gamepad, &reading)) ||
        !same_gamepad(&reading, &zero)) {
        resting = false;
    }
    if (!read_raw(pad, pad->old_raw, &raw, &time) || !same_raw(&raw, &rest)) {
        resting = false;
    }
    check_once(program, &program->old_failed, resting,
               "a controller that is gone reads as at rest");
}

// Reads one controller and prints what changed. When something did, both objects are read again, so
// that the two lines tell of the same state although it changed between the first two readings.
static void poll_pad(struct program *program, unsigned number) {
    struct pad *pad = &program->pads[number];
    if (pad->gamepad == NULL || pad->raw == NULL) {
        return;
    }
    GamepadReading reading = {0};
    struct raw_reading raw = {0};
    UINT64 time = 0U;
    for (int look = 0; look < 2; look++) {
        bool read = read_raw(pad, pad->raw, &raw, &time);
        if (FAILED(IGamepad_GetCurrentReading(pad->gamepad, &reading))) {
            read = false;
        }
        check_once(program, &program->reading_failed, read, "a reading succeeds");
        if (!read ||
            (same_gamepad(&reading, &pad->last_gamepad) && same_raw(&raw, &pad->last_raw))) {
            break;
        }
    }
    check_once(program, &program->time_failed, time != 0U, "a raw reading has a time");
    check_once(program, &program->time_failed, time >= pad->raw_time,
               "the time of a raw reading does not go back");
    // The time of a gamepad starts with its first use and then does not go back either.
    check_once(program, &program->time_failed, reading.Timestamp >= pad->last_gamepad.Timestamp,
               "the time of a gamepad's reading does not go back");
    pad->raw_time = time;
    // Before the lines, since the harness may change the state once it has read them.
    if (program->get_state != NULL) {
        compare_with_xinput(program, number, pad);
    }
    const bool gamepad_stays = same_gamepad(&reading, &pad->last_gamepad);
    const bool raw_stays = same_raw(&raw, &pad->last_raw);
    pad->last_gamepad = reading;
    pad->last_raw = raw;
    if (!gamepad_stays) {
        check_once(program, &program->time_failed, reading.Timestamp != 0U,
                   "the reading of a gamepad in use has a time");
        say_gamepad(program, number, &pad->last_gamepad);
    }
    if (!raw_stays) {
        say_raw(program, number, pad);
    }
    check_old_objects(program, pad);
}

// ---- Controllers that come and go --------------------------------------------------------------

static void say_both_lists(struct program *program, const char *start) {
    IVectorView_RawGameController *raws = NULL;
    IVectorView_Gamepad *gamepads = NULL;
    UINT32 raw_count = 0U;
    UINT32 gamepad_count = 0U;
    if (SUCCEEDED(IRawGameControllerStatics_get_RawGameControllers(program->raw_statics, &raws))) {
        (void)IVectorView_RawGameController_get_Size(raws, &raw_count);
        (void)IVectorView_RawGameController_Release(raws);
    }
    if (SUCCEEDED(IGamepadStatics_get_Gamepads(program->gamepad_statics, &gamepads))) {
        (void)IVectorView_Gamepad_get_Size(gamepads, &gamepad_count);
        (void)IVectorView_Gamepad_Release(gamepads);
    }
    (void)pp_test_check(program->run, raws != NULL, "RawGameController gives a list");
    (void)pp_test_check(program->run, gamepads != NULL, "Gamepad gives a list");
    pp_test_line(program->run, "%slists hold %u gamepads and %u raw controllers", start,
                 (unsigned)gamepad_count, (unsigned)raw_count);
}

// Prints the lists after a gamepad came or went. With --lists it prints how many gamepads the
// program knows, since no handler holds the next change of the lists back meanwhile.
static void say_lists(struct program *program) {
    if (program->lists_only) {
        pp_test_line(program->run, "input: lists hold %u gamepads and %u raw controllers",
                     program->known, program->known);
    } else {
        say_both_lists(program, "input: ");
    }
}

// Whether two interface pointers belong to one object.
static bool same_object(IUnknown *left, IUnknown *right) {
    IUnknown *left_unknown = NULL;
    IUnknown *right_unknown = NULL;
    if (left == NULL || right == NULL) {
        return false;
    }
    (void)IUnknown_QueryInterface(left, &IID_IUnknown, (void **)&left_unknown);
    (void)IUnknown_QueryInterface(right, &IID_IUnknown, (void **)&right_unknown);
    const bool same = left_unknown == right_unknown;
    if (left_unknown == NULL || right_unknown == NULL) {
        return false;
    }
    (void)IUnknown_Release(left_unknown);
    (void)IUnknown_Release(right_unknown);
    return same;
}

// The raw controller of any controller object, as RawGameController.FromGameController finds it.
static IRawGameController *raw_of(struct program *program, IUnknown *object) {
    IGameController *controller = NULL;
    IRawGameController *raw = NULL;
    if (SUCCEEDED(IUnknown_QueryInterface(object, &IID_IGameController, (void **)&controller))) {
        (void)IRawGameControllerStatics_FromGameController(program->raw_statics, controller, &raw);
        (void)IGameController_Release(controller);
    }
    return raw;
}

static struct pad *pad_of(struct program *program, IRawGameController *raw) {
    for (unsigned number = 0U; number < PADS; number++) {
        if (same_object((IUnknown *)program->pads[number].raw, (IUnknown *)raw)) {
            return &program->pads[number];
        }
    }
    return NULL;
}

// Copies a string of the interface into text as ASCII and releases it.
static void take_string(struct program *program, HSTRING string, char *text, size_t size) {
    const WCHAR *wide = program->winrt.string_buffer(string, NULL);
    size_t length = 0U;
    for (; wide[length] != L'\0' && length + 1U < size; length++) {
        text[length] = wide[length] < 0x80 ? (char)wide[length] : '?';
    }
    text[length] = '\0';
    (void)program->winrt.delete_string(string);
}

static void describe_raw(struct program *program, unsigned number, struct pad *pad) {
    UINT16 vendor = 0U;
    UINT16 product = 0U;
    HRESULT status = IRawGameController_get_HardwareVendorId(pad->raw, &vendor);
    keep_failure(&status, IRawGameController_get_HardwareProductId(pad->raw, &product));
    keep_failure(&status, IRawGameController_get_ButtonCount(pad->raw, &pad->button_count));
    keep_failure(&status, IRawGameController_get_SwitchCount(pad->raw, &pad->switch_count));
    keep_failure(&status, IRawGameController_get_AxisCount(pad->raw, &pad->axis_count));
    (void)pp_test_check(program->run, SUCCEEDED(status), "a raw controller says what it is");
    pp_test_line(program->run,
                 "input: pad %u raw added: %04x:%04x, buttons %d, switches %d, axes %d", number,
                 (unsigned)vendor, (unsigned)product, (int)pad->button_count,
                 (int)pad->switch_count, (int)pad->axis_count);

    IRawGameController2 *raw2 = NULL;
    HSTRING name = NULL;
    HSTRING id = NULL;
    char name_text[TEXT_MAX_CHARS] = "";
    char id_text[TEXT_MAX_CHARS] = "";
    if (pp_test_check(program->run,
                      SUCCEEDED(IRawGameController_QueryInterface(
                          pad->raw, &IID_IRawGameController2, (void **)&raw2)),
                      "a raw controller has IRawGameController2")) {
        status = IRawGameController2_get_DisplayName(raw2, &name);
        keep_failure(&status, IRawGameController2_get_NonRoamableId(raw2, &id));
        (void)pp_test_check(program->run, SUCCEEDED(status),
                            "a raw controller has a name and an ID");
        take_string(program, name, name_text, sizeof name_text);
        take_string(program, id, id_text, sizeof id_text);
        (void)IRawGameController2_Release(raw2);
    }
    pp_test_line(program->run, "input: pad %u is \"%s\", %s", number, name_text, id_text);
}

// Takes a raw controller under the lowest free number, unless it has one already, from the list.
static void add_raw(struct program *program, IRawGameController *raw) {
    if (pad_of(program, raw) != NULL) {
        return;
    }
    unsigned number = 0U;
    while (number < PADS && program->pads[number].raw != NULL) {
        number++;
    }
    if (!pp_test_check(program->run, number < PADS, "there are at most four controllers")) {
        return;
    }
    struct pad *pad = &program->pads[number];
    pad->raw = raw;
    (void)IRawGameController_AddRef(raw);
    pad->last_raw = raw_at_rest();
    pad->last_gamepad = (GamepadReading){0};
    pad->raw_time = 0U;
    pad->left = false;
    if (same_object((IUnknown *)raw, (IUnknown *)pad->old_raw)) {
        (void)pp_test_check(program->run, false, "a controller that comes back is a new one");
    }
    describe_raw(program, number, pad);
    // The program's arrays and lines have this much room. A controller with more would be a
    // surprise, and is not read.
    if (pad->button_count > MAX_BUTTONS || pad->switch_count > MAX_SWITCHES ||
        pad->axis_count > MAX_AXES) {
        (void)pp_test_check(program->run, false,
                            "a raw controller has at most 16 buttons, 1 switch and 6 axes");
        pad->button_count = 0;
        pad->switch_count = 0;
        pad->axis_count = 0;
    }
}

// Vibration is accepted, whether or not something shakes, and reads back.
static void check_vibration(struct program *program, IGamepad *gamepad) {
    const GamepadVibration strong = {1.0, 0.5, 0.25, 0.0};
    const GamepadVibration none = {0.0, 0.0, 0.0, 0.0};
    GamepadVibration now = {0};
    (void)pp_test_check(program->run, SUCCEEDED(IGamepad_put_Vibration(gamepad, strong)),
                        "a gamepad takes a vibration");
    (void)pp_test_check(program->run, SUCCEEDED(IGamepad_get_Vibration(gamepad, &now)),
                        "a gamepad gives its vibration");
    const double difference =
        fabs(now.LeftMotor - strong.LeftMotor) + fabs(now.RightMotor - strong.RightMotor);
    (void)pp_test_check(program->run, difference < HALF_STEP * 4.0,
                        "the vibration of a gamepad is the one that was set");
    (void)pp_test_check(program->run, SUCCEEDED(IGamepad_put_Vibration(gamepad, none)),
                        "a gamepad takes the end of a vibration");
}

static void add_gamepad(struct program *program, IGamepad *gamepad) {
    IRawGameController *raw = raw_of(program, (IUnknown *)gamepad);
    if (raw == NULL) {
        (void)pp_test_check(program->run, false, "a gamepad has a raw controller");
        return;
    }
    add_raw(program, raw);
    struct pad *pad = pad_of(program, raw);
    (void)IRawGameController_Release(raw);
    if (pad == NULL || pad->gamepad != NULL) {
        return;
    }
    pad->gamepad = gamepad;
    (void)IGamepad_AddRef(gamepad);
    pad->listed = false;
    pad->heard = 0U;
    program->known++;
    pp_test_line(program->run, "input: pad %u gamepad added", (unsigned)(pad - program->pads));
    say_lists(program);
    check_vibration(program, gamepad);
    // The other direction finds the same gamepad.
    IGameController *controller = NULL;
    IGamepad *found = NULL;
    if (SUCCEEDED(IRawGameController_QueryInterface(pad->raw, &IID_IGameController,
                                                    (void **)&controller))) {
        (void)IGamepadStatics2_FromGameController(program->gamepad_statics2, controller, &found);
        (void)IGameController_Release(controller);
    }
    (void)pp_test_check(program->run, same_object((IUnknown *)found, (IUnknown *)gamepad),
                        "a raw controller has its gamepad");
    if (found != NULL) {
        (void)IGamepad_Release(found);
    }
}

// The program keeps the objects of a controller that left until its number is used and left again.
static void remove_raw(struct program *program, IRawGameController *raw) {
    struct pad *pad = pad_of(program, raw);
    if (pad == NULL) {
        (void)pp_test_check(program->run, false, "a raw controller that leaves was there");
        return;
    }
    pp_test_line(program->run, "input: pad %u raw removed", (unsigned)(pad - program->pads));
    if (pad->old_raw != NULL) {
        (void)IRawGameController_Release(pad->old_raw);
    }
    pad->old_raw = pad->raw;
    pad->raw = NULL;
}

static void remove_gamepad(struct program *program, IGamepad *gamepad) {
    for (unsigned number = 0U; number < PADS; number++) {
        struct pad *pad = &program->pads[number];
        if (!same_object((IUnknown *)pad->gamepad, (IUnknown *)gamepad)) {
            continue;
        }
        program->known--;
        pp_test_line(program->run, "input: pad %u gamepad removed", number);
        say_lists(program);
        if (pad->old_gamepad != NULL) {
            (void)IGamepad_Release(pad->old_gamepad);
        }
        pad->old_gamepad = pad->gamepad;
        pad->gamepad = NULL;
        check_old_objects(program, pad);
        return;
    }
    (void)pp_test_check(program->run, false, "a gamepad that leaves was there");
}

static struct pad *pad_of_gamepad(struct program *program, IGamepad *gamepad) {
    for (unsigned number = 0U; number < PADS; number++) {
        if (same_object((IUnknown *)program->pads[number].gamepad, (IUnknown *)gamepad)) {
            return &program->pads[number];
        }
    }
    return NULL;
}

// Counts the added event of a gamepad. One that the first list held must give it too, for the same
// object, and only once.
static void hear_gamepad(struct program *program, IGamepad *gamepad) {
    struct pad *pad = pad_of_gamepad(program, gamepad);
    if (pad == NULL) {
        return;
    }
    pad->heard++;
    if (pad->heard > 1U) {
        (void)pp_test_check(program->run, false, "a gamepad is added once");
    } else if (pad->listed) {
        program->listed_heard++;
    }
}

// Handles the event of a waiting handler. The readings come first, so that the lines of a state
// that changed before the event stand before it whichever the main thread noticed first.
static void take_event(struct program *program) {
    const enum event_kind kind = program->event;
    IUnknown *object = program->event_object;
    for (unsigned number = 0U; number < PADS; number++) {
        poll_pad(program, number);
    }
    switch (kind) {
    case RAW_ADDED:
        add_raw(program, (IRawGameController *)object);
        break;
    case GAMEPAD_ADDED:
        add_gamepad(program, (IGamepad *)object);
        hear_gamepad(program, (IGamepad *)object);
        break;
    case RAW_REMOVED:
        remove_raw(program, (IRawGameController *)object);
        break;
    case GAMEPAD_REMOVED:
        remove_gamepad(program, (IGamepad *)object);
        break;
    }
    (void)IUnknown_Release(object);
    (void)SetEvent(program->answered);
}

// ---- The interface ---------------------------------------------------------------------------

static bool load_winrt(struct program *program) {
    HMODULE library = LoadLibraryA("combase.dll");
    if (!pp_test_check(program->run, library != NULL, "combase.dll loads")) {
        return false;
    }
    struct winrt *winrt = &program->winrt;
    const struct {
        const char *name;
        void (**function)(void);
    } functions[] = {
        {"RoInitialize", (void (**)(void))(void *)&winrt->initialize},
        {"RoGetActivationFactory", (void (**)(void))(void *)&winrt->get_factory},
        {"WindowsCreateString", (void (**)(void))(void *)&winrt->create_string},
        {"WindowsDeleteString", (void (**)(void))(void *)&winrt->delete_string},
        {"WindowsGetStringRawBuffer", (void (**)(void))(void *)&winrt->string_buffer},
    };
    for (size_t index = 0U; index < sizeof functions / sizeof functions[0]; index++) {
        *functions[index].function = (void (*)(void))GetProcAddress(library, functions[index].name);
        if (!pp_test_check(program->run, *functions[index].function != NULL,
                           "combase.dll exports what the program needs")) {
            return false;
        }
    }
    // The activation would load it too. Loading alone asks for no factory and starts nothing.
    if (!pp_test_check(program->run, LoadLibraryA("windows.gaming.input.dll") != NULL,
                       "windows.gaming.input.dll loads")) {
        return false;
    }
    return pp_test_check(program->run, SUCCEEDED(winrt->initialize(RO_INIT_MULTITHREADED)),
                         "RoInitialize works");
}

static bool get_factory(struct program *program, const WCHAR *name, REFIID iid, void **factory) {
    HSTRING string = NULL;
    HRESULT status = program->winrt.create_string(name, (UINT32)wcslen(name), &string);
    if (SUCCEEDED(status)) {
        status = program->winrt.get_factory(string, iid, factory);
        (void)program->winrt.delete_string(string);
    }
    if (FAILED(status)) {
        pp_test_line(program->run, "the activation gave 0x%08lx", (unsigned long)status);
    }
    return SUCCEEDED(status);
}

static bool activate(struct program *program) {
    LARGE_INTEGER frequency = {.QuadPart = 1};
    LARGE_INTEGER start = {.QuadPart = 0};
    LARGE_INTEGER end = {.QuadPart = 0};
    (void)QueryPerformanceFrequency(&frequency);
    (void)QueryPerformanceCounter(&start);
    const bool got_gamepads = get_factory(program, RuntimeClass_Windows_Gaming_Input_Gamepad,
                                          &IID_IGamepadStatics, (void **)&program->gamepad_statics);
    (void)QueryPerformanceCounter(&end);
    const long long milliseconds = (end.QuadPart - start.QuadPart) * 1000LL / frequency.QuadPart;
    pp_test_line(program->run, "first activation: %lld ms", milliseconds);
    (void)pp_test_check(program->run, milliseconds < (long long)ACTIVATION_MILLISECONDS,
                        "the first activation takes less than 5 seconds");
    if (!pp_test_check(program->run, got_gamepads, "the factory of Gamepad is there")) {
        return false;
    }
    const HRESULT status = IGamepadStatics_QueryInterface(
        program->gamepad_statics, &IID_IGamepadStatics2, (void **)&program->gamepad_statics2);
    if (!pp_test_check(program->run, SUCCEEDED(status),
                       "the factory of Gamepad has IGamepadStatics2")) {
        return false;
    }
    return pp_test_check(program->run,
                         get_factory(program, RuntimeClass_Windows_Gaming_Input_RawGameController,
                                     &IID_IRawGameControllerStatics,
                                     (void **)&program->raw_statics),
                         "the factory of RawGameController is there");
}

static void add_handlers(struct program *program) {
    struct handler *handlers = program->handlers;
    for (unsigned index = 0U; index < 4U; index++) {
        handlers[index].kind = (enum event_kind)index;
        handlers[index].program = program;
        if (index == RAW_ADDED || index == RAW_REMOVED) {
            handlers[index].typed.raw.lpVtbl = &s_raw_handler;
        } else {
            handlers[index].typed.gamepad.lpVtbl = &s_gamepad_handler;
        }
    }
    HRESULT status = IRawGameControllerStatics_add_RawGameControllerAdded(
        program->raw_statics, &handlers[RAW_ADDED].typed.raw, &handlers[RAW_ADDED].token);
    keep_failure(&status, IRawGameControllerStatics_add_RawGameControllerRemoved(
                              program->raw_statics, &handlers[RAW_REMOVED].typed.raw,
                              &handlers[RAW_REMOVED].token));
    keep_failure(&status, IGamepadStatics_add_GamepadAdded(program->gamepad_statics,
                                                           &handlers[GAMEPAD_ADDED].typed.gamepad,
                                                           &handlers[GAMEPAD_ADDED].token));
    keep_failure(&status, IGamepadStatics_add_GamepadRemoved(
                              program->gamepad_statics, &handlers[GAMEPAD_REMOVED].typed.gamepad,
                              &handlers[GAMEPAD_REMOVED].token));
    struct self_remover *self_remover = &program->self_remover;
    self_remover->typed.lpVtbl = &s_self_remover;
    self_remover->program = program;
    keep_failure(&status,
                 IGamepadStatics_add_GamepadAdded(program->gamepad_statics, &self_remover->typed,
                                                  &self_remover->token));
    (void)pp_test_check(program->run, SUCCEEDED(status), "the five handlers are registered");
}

static IVectorView_Gamepad *get_list(struct program *program, UINT32 *count) {
    IVectorView_Gamepad *gamepads = NULL;
    *count = 0U;
    if (FAILED(IGamepadStatics_get_Gamepads(program->gamepad_statics, &gamepads))) {
        return NULL;
    }
    (void)IVectorView_Gamepad_get_Size(gamepads, count);
    return gamepads;
}

// Takes the gamepads that the list holds. first says that this is the first look, before any added
// event, which must then come for the same objects.
static void take_list(struct program *program, bool first) {
    UINT32 count = 0U;
    IVectorView_Gamepad *gamepads = get_list(program, &count);
    if (gamepads == NULL) {
        return;
    }
    for (UINT32 index = 0U; index < count; index++) {
        IGamepad *gamepad = NULL;
        if (FAILED(IVectorView_Gamepad_GetAt(gamepads, index, &gamepad))) {
            continue;
        }
        if (pad_of_gamepad(program, gamepad) == NULL) {
            add_gamepad(program, gamepad);
        }
        struct pad *pad = pad_of_gamepad(program, gamepad);
        if (first && pad != NULL) {
            pad->listed = true;
        }
        (void)IGamepad_Release(gamepad);
    }
    (void)IVectorView_Gamepad_Release(gamepads);
}

static bool list_holds(IVectorView_Gamepad *gamepads, IGamepad *gamepad) {
    UINT32 index = 0U;
    boolean found = 0;
    return SUCCEEDED(IVectorView_Gamepad_IndexOf(gamepads, gamepad, &index, &found)) && found != 0;
}

// What the events do otherwise (--lists): drops the gamepads that the list has no more, after their
// last readings, and takes the new ones.
static void look_at_list(struct program *program) {
    UINT32 count = 0U;
    IVectorView_Gamepad *gamepads = get_list(program, &count);
    if (gamepads == NULL) {
        return;
    }
    for (unsigned number = 0U; number < PADS; number++) {
        const struct pad *pad = &program->pads[number];
        if (pad->gamepad != NULL && !list_holds(gamepads, pad->gamepad)) {
            poll_pad(program, number);
            remove_raw(program, pad->raw);
            remove_gamepad(program, pad->gamepad);
        }
    }
    (void)IVectorView_Gamepad_Release(gamepads);
    take_list(program, false);
}

static void release_all(struct program *program) {
    (void)SetEvent(program->stop);
    if (program->gamepad_statics != NULL && program->raw_statics != NULL) {
        const struct handler *handlers = program->handlers;
        (void)IRawGameControllerStatics_remove_RawGameControllerAdded(program->raw_statics,
                                                                      handlers[RAW_ADDED].token);
        (void)IRawGameControllerStatics_remove_RawGameControllerRemoved(
            program->raw_statics, handlers[RAW_REMOVED].token);
        (void)IGamepadStatics_remove_GamepadAdded(program->gamepad_statics,
                                                  handlers[GAMEPAD_ADDED].token);
        (void)IGamepadStatics_remove_GamepadRemoved(program->gamepad_statics,
                                                    handlers[GAMEPAD_REMOVED].token);
        (void)IGamepadStatics_remove_GamepadAdded(program->gamepad_statics,
                                                  program->self_remover.token);
    }
    for (unsigned number = 0U; number < PADS; number++) {
        struct pad *pad = &program->pads[number];
        IUnknown *objects[] = {
            (IUnknown *)pad->raw,
            (IUnknown *)pad->gamepad,
            (IUnknown *)pad->old_raw,
            (IUnknown *)pad->old_gamepad,
        };
        for (size_t index = 0U; index < sizeof objects / sizeof objects[0]; index++) {
            if (objects[index] != NULL) {
                (void)IUnknown_Release(objects[index]);
            }
        }
    }
}

// ---- The program -----------------------------------------------------------------------------

static bool is_done(void) {
    return GetFileAttributesW(L"C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES;
}

// Waits until XInput shows a gamepad in slot 0. False when the program should end instead.
static bool wait_for_xinput(const struct program *program, ULONGLONG end) {
    struct xinput_state state = {0};
    while (program->get_state(0U, &state) != ERROR_SUCCESS) {
        if (is_done() || GetTickCount64() >= end) {
            return false;
        }
        Sleep(POLL_MILLISECONDS);
    }
    return true;
}

static void run_until_done(struct program *program, ULONGLONG end) {
    ULONGLONG look = 0U;
    for (;;) {
        const ULONGLONG now = GetTickCount64();
        if (now >= look) {
            if (now >= end || is_done()) {
                return;
            }
            look = now + DONE_MILLISECONDS;
        }
        if (WaitForSingleObject(program->arrived, POLL_MILLISECONDS) == WAIT_OBJECT_0) {
            take_event(program);
        }
        for (unsigned number = 0U; number < PADS; number++) {
            poll_pad(program, number);
        }
        if (program->lists_only) {
            look_at_list(program);
        }
    }
}

static void run_program(struct program *program, const struct options *options) {
    const ULONGLONG end = GetTickCount64() + ((ULONGLONG)options->seconds * 1000U);
    if (options->xinput != NULL) {
        HMODULE library = LoadLibraryA(options->xinput);
        if (library != NULL) {
            program->get_state = (xinput_get_state_function)(void (*)(void))GetProcAddress(
                library, "XInputGetState");
        }
        if (program->get_state == NULL) {
            (void)pp_test_check(program->run, false, "the XInput library has XInputGetState");
            return;
        }
    }
    if (!load_winrt(program)) {
        return;
    }
    if (options->late) {
        pp_test_line(program->run, "input: ready");
        if (!pp_test_check(program->run, wait_for_xinput(program, end),
                           "XInput shows a gamepad in slot 0")) {
            return;
        }
    }
    if (!activate(program)) {
        return;
    }
    // At once, as a game does that looks a single time.
    say_both_lists(program, "first ");
    if (!options->lists) {
        add_handlers(program);
    }
    if (options->late) {
        take_list(program, true);
    } else {
        pp_test_line(program->run, "input: ready");
    }
    run_until_done(program, end);
    say_both_lists(program, "last ");
    pp_test_line(program->run, "added events of gamepads from the first list: %u",
                 program->listed_heard);
    pp_test_line(program->run, "calls of a handler that takes itself off: %ld",
                 InterlockedCompareExchange(&program->self_remover.calls, 0, 0));
    (void)pp_test_check(program->run,
                        InterlockedCompareExchange(&program->self_remover.failures, 0, 0) == 0,
                        "a handler can take itself off and call the interface");
    (void)pp_test_check(program->run,
                        InterlockedCompareExchange(&program->handler_timed_out, 0, 0) == 0,
                        "the interface can be called while a handler runs");
    if (program->get_state != NULL) {
        (void)pp_test_check(program->run, program->agreed > 0U,
                            "XInput and Windows.Gaming.Input showed a button or a stick alike");
    }
}

int main(int argc, char **argv) {
    struct options options = {NULL, DEFAULT_SECONDS, false, false};
    if (!parse_options(argc, argv, &options)) {
        return 2;
    }
    struct pp_test_run run = {"gaming_input", 0U, false};
    // The handlers may still run while main returns, so what they use is static.
    static struct program program;
    program.run = &run;
    program.lists_only = options.lists;
    InitializeSRWLock(&program.lock);
    program.arrived = CreateEventW(NULL, FALSE, FALSE, NULL);
    program.answered = CreateEventW(NULL, FALSE, FALSE, NULL);
    program.stop = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (program.arrived == NULL || program.answered == NULL || program.stop == NULL) {
        (void)pp_test_check(&run, false, "CreateEventW works");
        return pp_test_finish(&run, 0);
    }
    run_program(&program, &options);
    release_all(&program);
    return pp_test_finish(&run, 0);
}

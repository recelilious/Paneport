// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "self_test.h"

#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "beep.h"
#include "gamecheck_test.h"
#include "sound.h"
#include "tracker.h"

#define SAID_BYTES 1024U

// A list of parts ends with this, which is no part.
#define LIT(...) ((const unsigned[]){__VA_ARGS__, PART_COUNT})
#define NOTHING ((const unsigned[]){PART_COUNT})
#define SLOTS PART_FIRST_SLOT, PART_SECOND_SLOT, PART_THIRD_SLOT, PART_LAST_SLOT

struct test {
    struct tracker tracker;
    // The lines since the last step, each with a line feed.
    char said[SAID_BYTES];
    // Every part that should be marked as used by now.
    bool used[PART_COUNT];
    uint64_t now;
    unsigned steps;
    unsigned problems;
    // Set while a wrong list is expected on purpose.
    bool quiet;
};

static void record(void *context, const char *line) {
    struct test *test = context;
    const size_t length = strlen(test->said);
    (void)snprintf(test->said + length, sizeof test->said - length, "%s\n", line);
}

static void begin(struct test *test) {
    test->now = 1000U;
    test->said[0] = '\0';
    memset(test->used, 0, sizeof test->used);
    tracker_start(&test->tracker, test->now, record, test);
}

static void complain(struct test *test, const char *step, const char *problem) {
    test->problems++;
    if (!test->quiet) {
        (void)printf("self-test: %s: %s\n", step, problem);
    }
}

static void check(struct test *test, const char *step, bool right, const char *problem) {
    if (!right) {
        complain(test, step, problem);
    }
}

static bool is_listed(const unsigned *list, unsigned part) {
    for (size_t at = 0U; list[at] != PART_COUNT; at++) {
        if (list[at] == part) {
            return true;
        }
    }
    return false;
}

static void complain_of_part(struct test *test, const char *step, const char *problem,
                             unsigned part) {
    test->problems++;
    if (!test->quiet) {
        (void)printf("self-test: %s: ", step);
        gamecheck_test_print_part(part);
        (void)printf(" %s\n", problem);
    }
}

// One step: exactly these parts are lit, the used ones are all that ever were, and exactly these
// lines came.
static void expect(struct test *test, const char *step, const unsigned *lit, const char *lines) {
    test->steps++;
    for (unsigned part = 0U; part < PART_COUNT; part++) {
        const bool should = is_listed(lit, part);
        const uint8_t marks = test->tracker.scene.marks[part];
        test->used[part] = (test->used[part] || should) != 0;
        if (((marks & MARK_HELD) != 0U) != (int)should) {
            complain_of_part(test, step, should ? "is not lit" : "is lit", part);
        }
        if (((marks & MARK_USED) != 0U) != (int)test->used[part]) {
            complain_of_part(test, step, test->used[part] ? "is not used" : "is used", part);
        }
    }
    if (strcmp(test->said, lines) != 0) {
        test->problems++;
        if (!test->quiet) {
            (void)printf("self-test: %s: said \"%s\" for \"%s\"\n", step, test->said, lines);
        }
    }
    test->said[0] = '\0';
}

// ---- What arrives ---------------------------------------------------------------------------

static void deliver(struct test *test, UINT message, WPARAM wparam, LPARAM lparam) {
    tracker_message(&test->tracker, test->now, message, wparam, lparam);
}

static void key(struct test *test, UINT message, unsigned scan) {
    const unsigned extended = (scan & KEY_EXTENDED) != 0U ? 1U << 24U : 0U;
    deliver(test, message, 0U, (LPARAM)(((scan & 0xffU) << 16U) | extended | 1U));
}

static void mouse(struct test *test, UINT message, unsigned high, int x, int y) {
    deliver(test, message, MAKEWPARAM(0U, high), MAKELPARAM(x, y));
}

static void pass(struct test *test, uint64_t milliseconds) {
    test->now += milliseconds;
    tracker_tick(&test->tracker, test->now);
}

static void pad(struct test *test, unsigned slot, struct pad_reading reading) {
    tracker_pad(&test->tracker, slot, &reading);
}

static void sound(struct test *test, enum sound_state state, uint64_t played_ms,
                  uint64_t after_ms) {
    test->now += after_ms;
    tracker_sound(&test->tracker, test->now, state, played_ms);
}

// ---- The steps ------------------------------------------------------------------------------

// Nothing comes: nothing lights, and no line of arrival is said.
static void play_nothing(struct test *test) {
    for (unsigned slot = 0U; slot < TRACKER_SLOTS; slot++) {
        tracker_pad(&test->tracker, slot, NULL);
    }
    mouse(test, WM_MOUSEMOVE, 0U, 100, 100);
    expect(test, "a move before the window is ready", NOTHING, "");
    tracker_ready(&test->tracker, true, 100, 100);
    mouse(test, WM_MOUSEMOVE, 0U, 100, 100);
    mouse(test, WM_MOUSEMOVE, 0U, 100, 100);
    expect(test, "the moves of a new window", NOTHING, "");
    check(test, "the moves of a new window", (!test->tracker.scene.has_pointer) != 0,
          "there is a pointer");
    pass(test, TRACKER_SUMS_MS - 1U);
    expect(test, "no input for almost half a minute", NOTHING, "");
    pass(test, 1U);
    expect(test, "no input for half a minute", NOTHING,
           "sums: pads 0, pad buttons 0, keys 0, mouse buttons 0, wheel ways 0, "
           "frames per second 0, 1 percent low 0\n");
}

// The keys that the app's Quit sends light up and count for nothing.
static void play_keys_of_quit(struct test *test) {
    const unsigned alt = layout_part_of_key(0x38U);
    const unsigned right_alt = layout_part_of_key(KEY_EXTENDED | 0x38U);
    const unsigned f4 = layout_part_of_key(0x3eU);
    key(test, WM_SYSKEYDOWN, 0x38U);
    expect(test, "Alt down", LIT(alt), "");
    key(test, WM_SYSKEYDOWN, 0x3eU);
    expect(test, "F4 down with Alt", LIT(alt, f4), "");
    key(test, WM_SYSKEYUP, 0x3eU);
    key(test, WM_KEYUP, 0x38U);
    expect(test, "Quit let go", NOTHING, "");
    key(test, WM_SYSKEYDOWN, KEY_EXTENDED | 0x38U);
    expect(test, "right Alt down", LIT(right_alt), "");
    key(test, WM_KEYUP, KEY_EXTENDED | 0x38U);
    expect(test, "right Alt up", NOTHING, "");
    tracker_end(&test->tracker);
    expect(test, "the sums after Quit alone", NOTHING,
           "sums: pads 0, pad buttons 0, keys 0, mouse buttons 0, wheel ways 0, "
           "frames per second 0, 1 percent low 0\n");
}

static void play_every_key(struct test *test) {
    bool said = false;
    for (unsigned part = PART_FIRST_KEY; part < KEY_COUNT; part++) {
        if (part == PART_OTHER_KEY) {
            continue;
        }
        const unsigned scan = layout_key(part)->scan_code;
        const bool counts = (scan != 0x38U && scan != (KEY_EXTENDED | 0x38U) && scan != 0x3eU) != 0;
        key(test, WM_KEYDOWN, scan);
        expect(test, "a key down", LIT(part), counts && !said ? "key\n" : "");
        said = (said || counts) != 0;
        key(test, WM_KEYDOWN, scan);
        expect(test, "the repeat of a key", LIT(part), "");
        key(test, WM_KEYUP, scan);
        expect(test, "a key up", NOTHING, "");
    }
}

// Two keys without a place of their own share one lamp.
static void play_other_keys(struct test *test) {
    key(test, WM_KEYDOWN, 0x45U);
    key(test, WM_KEYDOWN, 0x37U);
    expect(test, "two other keys down", LIT(PART_OTHER_KEY), "");
    key(test, WM_KEYUP, 0x45U);
    key(test, WM_KEYUP, 0x45U);
    expect(test, "one of them up", LIT(PART_OTHER_KEY), "");
    key(test, WM_KEYUP, 0x37U);
    expect(test, "both up", NOTHING, "");
}

static void play_pointer(struct test *test) {
    mouse(test, WM_MOUSEMOVE, 0U, 101, 100);
    expect(test, "the first real move", NOTHING, "mouse pointer\n");
    mouse(test, WM_MOUSEMOVE, 0U, 100, 100);
    expect(test, "a move back to the start", NOTHING, "");
    check(test, "a move back to the start",
          (test->tracker.scene.has_pointer && test->tracker.scene.pointer_x == 100.0F) != 0,
          "the pointer is elsewhere");
}

static void play_buttons_of_mouse(struct test *test) {
    static const struct {
        UINT down;
        UINT up;
        unsigned high;
        unsigned part;
    } buttons[] = {
        {WM_LBUTTONDOWN, WM_LBUTTONUP, 0U, PART_MOUSE_LEFT},
        {WM_RBUTTONDOWN, WM_RBUTTONUP, 0U, PART_MOUSE_RIGHT},
        {WM_MBUTTONDOWN, WM_MBUTTONUP, 0U, PART_MOUSE_MIDDLE},
        {WM_XBUTTONDOWN, WM_XBUTTONUP, XBUTTON1, PART_MOUSE_BACK},
        {WM_XBUTTONDOWN, WM_XBUTTONUP, XBUTTON2, PART_MOUSE_FORWARD},
    };
    for (size_t at = 0U; at < sizeof buttons / sizeof buttons[0]; at++) {
        mouse(test, buttons[at].down, buttons[at].high, 300, 200);
        expect(test, "a button of the mouse down", LIT(buttons[at].part),
               at == 0U ? "mouse button\n" : "");
        check(test, "a button down", test->tracker.scene.pointer_held, "the pointer is open");
        mouse(test, buttons[at].up, buttons[at].high, 300, 200);
        expect(test, "a button of the mouse up", NOTHING, "");
        check(test, "a button up", (!test->tracker.scene.pointer_held) != 0,
              "the pointer is filled");
    }
}

static void play_wheels(struct test *test) {
    static const struct {
        UINT message;
        int delta;
        unsigned part;
    } ways[] = {
        {WM_MOUSEWHEEL, 120, PART_WHEEL_UP},
        {WM_MOUSEWHEEL, -120, PART_WHEEL_DOWN},
        {WM_MOUSEHWHEEL, -30, PART_WHEEL_LEFT},
        {WM_MOUSEHWHEEL, 30, PART_WHEEL_RIGHT},
    };
    mouse(test, WM_MOUSEWHEEL, 0U, 0, 0);
    expect(test, "a wheel that did not turn", NOTHING, "");
    for (size_t at = 0U; at < sizeof ways / sizeof ways[0]; at++) {
        mouse(test, ways[at].message, (WORD)(SHORT)ways[at].delta, 0, 0);
        expect(test, "a notch", LIT(ways[at].part), at == 0U ? "mouse wheel\n" : "");
        pass(test, TRACKER_MOMENT_MS - 1U);
        expect(test, "a notch just before its moment ends", LIT(ways[at].part), "");
        pass(test, 1U);
        expect(test, "a notch after its moment", NOTHING, "");
    }
}

static void play_motion(struct test *test) {
    tracker_motion(&test->tracker, test->now, 0, 0);
    expect(test, "a motion of nothing", NOTHING, "");
    tracker_motion(&test->tracker, test->now, 10, -400);
    expect(test, "a motion up and right", LIT(PART_MOTION), "mouse motion\n");
    const struct push motion = test->tracker.scene.motion;
    check(test, "a motion up and right", (motion.x == 0.25F && motion.y == 1.0F) != 0,
          "the ball is elsewhere");
    pass(test, TRACKER_MOMENT_MS);
    expect(test, "a motion after its moment", NOTHING, "");
    check(test, "a motion after its moment",
          (test->tracker.scene.motion.x == 0.0F && test->tracker.scene.motion.y == 0.0F) != 0,
          "the ball did not come back");
}

static void play_slots(struct test *test) {
    const struct pad_reading rest = {0};
    pad(test, 0U, rest);
    expect(test, "a gamepad in slot 1", LIT(PART_FIRST_SLOT), "pad connected\n");
    pad(test, 1U, rest);
    expect(test, "slot 2 too", LIT(PART_FIRST_SLOT, PART_SECOND_SLOT), "");
    pad(test, 2U, rest);
    expect(test, "slot 3 too", LIT(PART_FIRST_SLOT, PART_SECOND_SLOT, PART_THIRD_SLOT), "");
    pad(test, 3U, rest);
    expect(test, "all four slots", LIT(SLOTS), "");
    tracker_pad(&test->tracker, 3U, NULL);
    expect(test, "slot 4 gone", LIT(PART_FIRST_SLOT, PART_SECOND_SLOT, PART_THIRD_SLOT), "");
    pad(test, 3U, rest);
    expect(test, "slot 4 back", LIT(SLOTS), "");
}

static void play_pad_buttons(struct test *test) {
    static const unsigned parts[16] = {
        PART_PAD_UP,        PART_PAD_DOWN,       PART_PAD_LEFT,   PART_PAD_RIGHT,
        PART_PAD_MENU,      PART_PAD_VIEW,       PART_LEFT_STICK, PART_RIGHT_STICK,
        PART_LEFT_SHOULDER, PART_RIGHT_SHOULDER, PART_COUNT,      PART_COUNT,
        PART_PAD_A,         PART_PAD_B,          PART_PAD_X,      PART_PAD_Y,
    };
    bool said = false;
    for (unsigned bit = 0U; bit < 16U; bit++) {
        if (parts[bit] == PART_COUNT) {
            continue;
        }
        pad(test, 0U, (struct pad_reading){.buttons = (uint16_t)(1U << bit)});
        expect(test, "a button of the gamepad", LIT(SLOTS, parts[bit]),
               said ? "" : "pad pressed\n");
        said = true;
        pad(test, 0U, (struct pad_reading){0});
        expect(test, "that button let go", LIT(SLOTS), "");
    }
}

static void play_triggers(struct test *test) {
    const struct push *sticks = test->tracker.scene.sticks;
    pad(test, 0U, (struct pad_reading){.left_trigger = 30U, .right_trigger = 30U});
    expect(test, "both triggers hardly touched", LIT(SLOTS), "");
    pad(test, 0U, (struct pad_reading){.left_trigger = 255U});
    expect(test, "the left trigger", LIT(SLOTS, PART_LEFT_TRIGGER), "");
    check(test, "the left trigger",
          (test->tracker.scene.triggers[0] == 1.0F && test->tracker.scene.triggers[1] == 0.0F) != 0,
          "the filling is wrong");
    pad(test, 0U, (struct pad_reading){.right_trigger = 255U});
    expect(test, "the right trigger", LIT(SLOTS, PART_RIGHT_TRIGGER), "");
    check(test, "the right trigger",
          (test->tracker.scene.triggers[1] == 1.0F && sticks[0].x == 0.0F) != 0,
          "the filling is wrong");
    pad(test, 0U, (struct pad_reading){0});
    expect(test, "the triggers let go", LIT(SLOTS), "");
}

// Each end of each axis moves its stick's dot and lights nothing.
static void play_axis_ends(struct test *test) {
    static const struct {
        struct pad_reading reading;
        unsigned side;
        float x;
        float y;
    } ends[] = {
        {{.left_x = 32767}, 0U, 1.0F, 0.0F},  {{.left_x = -32768}, 0U, -1.0F, 0.0F},
        {{.left_y = 32767}, 0U, 0.0F, 1.0F},  {{.left_y = -32768}, 0U, 0.0F, -1.0F},
        {{.right_x = 32767}, 1U, 1.0F, 0.0F}, {{.right_x = -32768}, 1U, -1.0F, 0.0F},
        {{.right_y = 32767}, 1U, 0.0F, 1.0F}, {{.right_y = -32768}, 1U, 0.0F, -1.0F},
    };
    pad(test, 0U, (struct pad_reading){.left_x = 800, .right_y = -800});
    expect(test, "sticks at rest that are not quite in the middle", LIT(SLOTS), "");
    check(test, "sticks at rest",
          (!test->tracker.scene.stick_moved[0] && !test->tracker.scene.stick_moved[1]) != 0,
          "a stick counts as moved");
    for (size_t at = 0U; at < sizeof ends / sizeof ends[0]; at++) {
        pad(test, 0U, ends[at].reading);
        expect(test, "an end of an axis", LIT(SLOTS), "");
        const struct push *stick = &test->tracker.scene.sticks[ends[at].side];
        check(test, "an end of an axis",
              (stick->x == ends[at].x && stick->y == ends[at].y &&
               test->tracker.scene.stick_moved[ends[at].side]) != 0,
              "the dot is elsewhere");
    }
    pad(test, 0U, (struct pad_reading){0});
    expect(test, "the sticks let go", LIT(SLOTS), "");
}

// The gamepad that was used last is drawn.
static void play_last_used(struct test *test) {
    const struct pad_reading a = {.buttons = 0x1000U};
    const struct pad_reading b = {.buttons = 0x2000U};
    pad(test, 2U, a);
    expect(test, "A in slot 3", LIT(SLOTS, PART_PAD_A), "");
    pad(test, 0U, b);
    expect(test, "then B in slot 1", LIT(SLOTS, PART_PAD_B), "");
    pad(test, 2U, a);
    expect(test, "slot 3 still holds A", LIT(SLOTS, PART_PAD_B), "");
    pad(test, 2U, (struct pad_reading){.buttons = 0x5000U});
    expect(test, "slot 3 adds X", LIT(SLOTS, PART_PAD_A, PART_PAD_X), "");
    tracker_pad(&test->tracker, 2U, NULL);
    expect(test, "the drawn gamepad is gone",
           LIT(PART_FIRST_SLOT, PART_SECOND_SLOT, PART_LAST_SLOT, PART_PAD_B), "");
    pad(test, 2U, (struct pad_reading){0});
    pad(test, 0U, (struct pad_reading){0});
    expect(test, "all let go", LIT(SLOTS), "");
}

// A window that loses its activation lets everything go.
static void play_focus_loss(struct test *test) {
    const unsigned w = layout_part_of_key(0x11U);
    const struct pad_reading a = {.buttons = 0x1000U, .left_trigger = 200U, .left_x = 30000};
    key(test, WM_KEYDOWN, 0x11U);
    key(test, WM_KEYDOWN, 0x45U);
    mouse(test, WM_LBUTTONDOWN, 0U, 10, 10);
    mouse(test, WM_MOUSEWHEEL, 120U, 0, 0);
    tracker_motion(&test->tracker, test->now, 5, 5);
    pad(test, 0U, a);
    expect(test, "much held",
           LIT(SLOTS, w, PART_OTHER_KEY, PART_MOUSE_LEFT, PART_WHEEL_UP, PART_MOTION, PART_PAD_A,
               PART_LEFT_TRIGGER),
           "");
    deliver(test, WM_ACTIVATE, WA_INACTIVE, 0);
    expect(test, "the window loses its activation", LIT(SLOTS), "");
    pad(test, 0U, a);
    expect(test, "the gamepad is asked meanwhile", LIT(SLOTS), "");
    check(test, "the window loses its activation",
          (!test->tracker.scene.pointer_held && test->tracker.scene.triggers[0] == 0.0F &&
           test->tracker.scene.sticks[0].x == 0.0F) != 0,
          "something stays held");
    deliver(test, WM_ACTIVATE, WA_ACTIVE, 0);
    expect(test, "the window is active again", LIT(SLOTS, PART_PAD_A, PART_LEFT_TRIGGER), "");
    key(test, WM_KEYDOWN, 0x45U);
    key(test, WM_KEYUP, 0x45U);
    expect(test, "an other key after that", LIT(SLOTS, PART_PAD_A, PART_LEFT_TRIGGER), "");
    pad(test, 0U, (struct pad_reading){0});
    expect(test, "the gamepad let go", LIT(SLOTS), "");
}

// A gamepad that is pressed while the window is not active is the one that is drawn afterwards, if
// it is still pressed then. The poll asks every slot before each frame, so it follows the
// activation.
static void play_press_while_inactive(struct test *test) {
    const struct pad_reading a = {.buttons = 0x1000U};
    const struct pad_reading b = {.buttons = 0x2000U};
    const struct pad_reading rest = {0};
    pad(test, 0U, b);
    expect(test, "B in slot 1", LIT(SLOTS, PART_PAD_B), "");
    deliver(test, WM_ACTIVATE, WA_INACTIVE, 0);
    pad(test, 2U, a);
    pad(test, 2U, a);
    expect(test, "A goes down in slot 3 meanwhile", LIT(SLOTS), "");
    deliver(test, WM_ACTIVATE, WA_ACTIVE, 0);
    pad(test, 0U, b);
    pad(test, 2U, a);
    expect(test, "slot 3 still holds A", LIT(SLOTS, PART_PAD_A), "");
    deliver(test, WM_ACTIVATE, WA_INACTIVE, 0);
    pad(test, 0U, a);
    pad(test, 0U, rest);
    deliver(test, WM_ACTIVATE, WA_ACTIVE, 0);
    pad(test, 0U, rest);
    pad(test, 2U, a);
    expect(test, "a press that ended meanwhile changes nothing", LIT(SLOTS, PART_PAD_A), "");
    pad(test, 0U, b);
    expect(test, "then B in slot 1 again", LIT(SLOTS, PART_PAD_B), "");
    pad(test, 2U, rest);
    pad(test, 0U, rest);
    expect(test, "both let go", LIT(SLOTS), "");
}

static void play_slots_empty(struct test *test) {
    for (unsigned slot = 0U; slot < TRACKER_SLOTS; slot++) {
        tracker_pad(&test->tracker, slot, NULL);
    }
    expect(test, "all gamepads gone", NOTHING, "");
}

// A speaker lights by what was played, and only while that moves.
static void play_sound(struct test *test) {
    sound(test, SOUND_OPENING, 0U, 10U);
    expect(test, "the stream opens", NOTHING, "");
    sound(test, SOUND_PLAYING, 10U, 10U);
    expect(test, "the left beep", LIT(PART_LEFT_SPEAKER), "");
    sound(test, SOUND_PLAYING, BEEP_LENGTH_MS - 1U, 10U);
    expect(test, "the end of the left beep", LIT(PART_LEFT_SPEAKER), "");
    sound(test, SOUND_PLAYING, BEEP_LENGTH_MS, 10U);
    expect(test, "a whole beep was played", NOTHING, "sound played\n");
    sound(test, SOUND_PLAYING, BEEP_RIGHT_MS, 10U);
    expect(test, "the right beep", LIT(PART_RIGHT_SPEAKER), "");
    sound(test, SOUND_PLAYING, BEEP_RIGHT_MS + BEEP_LENGTH_MS, 10U);
    expect(test, "after the right beep", NOTHING, "");
    sound(test, SOUND_PLAYING, BEEP_CYCLE_MS + 20U, 10U);
    expect(test, "the left beep of the next round", LIT(PART_LEFT_SPEAKER), "");
    sound(test, SOUND_PLAYING, BEEP_CYCLE_MS + 20U, 90U);
    expect(test, "the position stands for a moment", LIT(PART_LEFT_SPEAKER), "");
    sound(test, SOUND_PLAYING, BEEP_CYCLE_MS + 20U, 10U);
    expect(test, "the position stands", NOTHING, "");
    sound(test, SOUND_PLAYING, BEEP_CYCLE_MS + 20U, 60000U);
    expect(test, "the program was held still for a minute", NOTHING, "");
}

// Without the pointer's place at the first picture, the first move stands for it.
static void play_unknown_start(struct test *test) {
    tracker_ready(&test->tracker, false, 0, 0);
    mouse(test, WM_MOUSEMOVE, 0U, 5, 5);
    mouse(test, WM_MOUSEMOVE, 0U, 5, 5);
    expect(test, "the moves of a new window whose pointer is not known", NOTHING, "");
    check(test, "the moves of a new window whose pointer is not known",
          (!test->tracker.scene.has_pointer) != 0, "there is a pointer");
    mouse(test, WM_MOUSEMOVE, 0U, 6, 5);
    expect(test, "a move from there", NOTHING, "mouse pointer\n");
}

// A stream that takes long to open and then never moves.
static void play_still_sound(struct test *test) {
    for (unsigned at = 0U; at < (TRACKER_STILL_MS / 100U) + 10U; at++) {
        sound(test, SOUND_OPENING, 0U, 100U);
    }
    expect(test, "the stream opens for six seconds", NOTHING, "");
    for (unsigned at = 0U; at < (TRACKER_STILL_MS / 100U) - 1U; at++) {
        sound(test, SOUND_PLAYING, 0U, 100U);
    }
    expect(test, "no sound for almost five seconds", NOTHING, "");
    sound(test, SOUND_PLAYING, 0U, 100U);
    expect(test, "no sound for five seconds", NOTHING, "sound does not move on\n");
    sound(test, SOUND_PLAYING, 0U, 100U);
    expect(test, "that is said once", NOTHING, "");
    sound(test, SOUND_FAILED, 0U, 100U);
    expect(test, "the stream fails", NOTHING, "sound failed\n");
    sound(test, SOUND_FAILED, 0U, 100U);
    expect(test, "that is said once too", NOTHING, "");
}

// The first picture, and the middle and the slowest rate of the frames.
static void play_frames(struct test *test) {
    tracker_picture(&test->tracker, 0U);
    expect(test, "the first picture", NOTHING, "picture\n");
    for (unsigned at = 0U; at < 98U; at++) {
        tracker_picture(&test->tracker, 16666U);
    }
    tracker_picture(&test->tracker, 33333U);
    tracker_picture(&test->tracker, 33333U);
    expect(test, "a hundred frames", NOTHING, "");
    tracker_end(&test->tracker);
    expect(test, "the sums of the frames", NOTHING,
           "sums: pads 0, pad buttons 0, keys 0, mouse buttons 0, wheel ways 0, "
           "frames per second 60, 1 percent low 30\n");
}

// The left beep sounds in the left channel alone, and the right one in the right channel.
static void check_beeps(struct test *test) {
    const uint32_t rate = 48000U;
    unsigned wrong = 0U;
    unsigned loud[2] = {0U, 0U};
    for (uint64_t frame = 0U; frame < 2ULL * rate; frame++) {
        const enum beep_side now = beep_side_at(frame * 1000U / rate);
        const float left = beep_sample(frame, rate, BEEP_LEFT);
        const float right = beep_sample(frame, rate, BEEP_RIGHT);
        loud[0] += left != 0.0F ? 1U : 0U;
        loud[1] += right != 0.0F ? 1U : 0U;
        wrong +=
            (left != 0.0F && now != BEEP_LEFT) || (right != 0.0F && now != BEEP_RIGHT) ? 1U : 0U;
        wrong +=
            left > 0.2F || right > 0.2F || beep_sample(frame, rate, BEEP_NONE) != 0.0F ? 1U : 0U;
    }
    test->steps++;
    check(test, "the beeps", wrong == 0U, "a sample is in the wrong place or too loud");
    check(test, "the beeps", (loud[0] > rate / 8U && loud[1] > rate / 8U) != 0, "a beep is silent");
}

// The rate and the frames of two seconds of a stream, and the most channels that are tried.
#define FILL_RATE 48000U
#define FILL_FRAMES (2U * FILL_RATE)
#define MOST_CHANNELS 6U

// Whether a sample of a channel may sound at a frame: the first channel during the left beep, the
// second during the right one, and no other ever.
static bool may_sound(unsigned channel, uint32_t frame) {
    const enum beep_side side = beep_side_at((uint64_t)frame * 1000U / FILL_RATE);
    return ((channel == 0U && side == BEEP_LEFT) || (channel == 1U && side == BEEP_RIGHT)) != 0;
}

// Counts the samples of a filled buffer that sound, by channel, and gives how many of them sound
// where they may not.
static unsigned read_buffer(const struct sound_format *format, const void *buffer, unsigned *loud) {
    unsigned wrong = 0U;
    for (uint32_t frame = 0U; frame < FILL_FRAMES; frame++) {
        for (unsigned channel = 0U; channel < format->channels; channel++) {
            const size_t at = ((size_t)frame * format->channels) + channel;
            const bool sounds = (format->is_float ? ((const float *)buffer)[at] != 0.0F
                                                  : ((const int16_t *)buffer)[at] != 0) != 0;
            loud[channel] += sounds ? 1U : 0U;
            wrong += sounds && !may_sound(channel, frame) ? 1U : 0U;
        }
    }
    return wrong;
}

// The buffer of the stream holds each beep in the channel of its side, filled in two parts as the
// stream is filled piece by piece.
static void check_fill(struct test *test, unsigned channels, bool is_float) {
    const struct sound_format format = {
        .channels = channels,
        .rate = FILL_RATE,
        .is_float = is_float,
    };
    const size_t width = is_float ? sizeof(float) : sizeof(int16_t);
    const uint32_t first_part = FILL_RATE / 10U;
    uint8_t *buffer = calloc((size_t)FILL_FRAMES * channels, width);
    test->steps++;
    if (buffer == NULL) {
        complain(test, "the buffer of the beeps", "there is no memory");
        return;
    }
    sound_fill(&format, 1.0F, beep_sample, 0U, buffer, first_part);
    sound_fill(&format, 1.0F, beep_sample, first_part,
               buffer + ((size_t)first_part * channels * width), FILL_FRAMES - first_part);
    unsigned loud[MOST_CHANNELS] = {0U};
    check(test, "the buffer of the beeps", read_buffer(&format, buffer, loud) == 0U,
          "a beep is in the wrong channel or at the wrong time");
    check(test, "the buffer of the beeps",
          (loud[0] > FILL_RATE / 8U && (channels < 2U || loud[1] > FILL_RATE / 8U)) != 0,
          "a side is silent");
    free(buffer);
}

static void check_fills(struct test *test) {
    static const unsigned channels[] = {1U, 2U, MOST_CHANNELS};
    for (size_t at = 0U; at < sizeof channels / sizeof channels[0]; at++) {
        check_fill(test, channels[at], true);
        check_fill(test, channels[at], false);
    }
}

// The comparison has to find a list that is wrong.
static void check_the_check(struct test *test) {
    const unsigned before = test->problems;
    test->quiet = true;
    expect(test, "on purpose", LIT(PART_PAD_A), "key\n");
    test->quiet = false;
    const bool found = test->problems >= before + 2U;
    test->problems = before;
    test->used[PART_PAD_A] = false;
    check(test, "a wrong list on purpose", found, "was not found");
}

// The whole of what one player could do, one after another in one run.
static void play_everything(struct test *test) {
    begin(test);
    check_the_check(test);
    play_nothing(test);
    play_keys_of_quit(test);
    play_every_key(test);
    play_other_keys(test);
    play_pointer(test);
    play_buttons_of_mouse(test);
    play_wheels(test);
    play_motion(test);
    play_slots(test);
    play_pad_buttons(test);
    play_triggers(test);
    play_axis_ends(test);
    play_last_used(test);
    play_focus_loss(test);
    play_press_while_inactive(test);
    play_slots_empty(test);
    play_sound(test);
    // Every part but the circle and the line has lit by now.
    for (unsigned part = 0U; part < PART_CIRCLE; part++) {
        if (!test->used[part]) {
            complain_of_part(test, "at the end", "never lit", part);
        }
    }
    // 80 keys of their own that count, and two others.
    tracker_end(&test->tracker);
    check(test, "the sums at the end",
          strcmp(test->said, "sums: pads 4, pad buttons 16, keys 82, mouse buttons 5, "
                             "wheel ways 4, frames per second 0, 1 percent low 0\n") == 0,
          test->said);
}

int self_test_run(void) {
    struct test *test = calloc(1U, sizeof *test);
    if (test == NULL) {
        return EXIT_FAILURE;
    }
    play_everything(test);
    begin(test);
    play_unknown_start(test);
    begin(test);
    play_still_sound(test);
    begin(test);
    play_frames(test);
    check_beeps(test);
    check_fills(test);
    (void)printf("self-test: %u steps, %u problems\n", test->steps, test->problems);
    const int code = test->problems == 0U ? EXIT_SUCCESS : EXIT_FAILURE;
    free(test);
    return code;
}

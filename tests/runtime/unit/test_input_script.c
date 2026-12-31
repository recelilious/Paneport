// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.1.3, S6.1.4, S6.0.1, S8.1.4, S8.5.22: the scripted input of the cases "input", "input_text",
// "smoke", "closing" and "kill_in_input_drain", of those of Windows.Gaming.Input and of those of
// the check program (harness/input_script.c) is well formed, follows the rules of the host's input
// queue and the program's format, and equals the expected output of the case; the log and the
// summary of the delays that the child uses work.

#include <math.h>
#include <pthread.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

#include "case_file.h"
#include "input_script.h"
// The number of the check program's keys.
#include "../../../src/guest/gamecheck/layout.h"
#include "pp_check.h"

#ifndef PP_REPOSITORY_ROOT
#error "tests/runtime/CMakeLists.txt defines PP_REPOSITORY_ROOT."
#endif

// Checks that an event obeys the rules of pp_input_submit for its kind.
static void check_event(const pp_input_event_t *event) {
    PP_CHECK_EQUAL(event->struct_size, (uint32_t)sizeof(pp_input_event_t));
    PP_CHECK_EQUAL(event->time_ns, 0U);
    PP_CHECK_EQUAL(event->reserved, 0U);
    switch (event->kind) {
    case PP_INPUT_GAMEPAD:
        PP_CHECK(event->id < PP_INPUT_GAMEPAD_SLOTS);
        PP_CHECK(event->state <= 1U);
        PP_CHECK((event->code & ~(uint32_t)PP_PAD_ALL) == 0U);
        PP_CHECK(event->x >= -32768 && event->x <= 32767);
        PP_CHECK(event->y >= -32768 && event->y <= 32767);
        PP_CHECK(event->right_x >= -32768 && event->right_x <= 32767);
        PP_CHECK(event->right_y >= -32768 && event->right_y <= 32767);
        PP_CHECK(event->left_trigger <= 255U);
        PP_CHECK(event->right_trigger <= 255U);
        if (event->state == 0U) {
            PP_CHECK(event->code == 0U && event->x == 0 && event->y == 0 && event->right_x == 0 &&
                     event->right_y == 0 && event->left_trigger == 0U &&
                     event->right_trigger == 0U);
        }
        break;
    case PP_INPUT_KEY:
        PP_CHECK(event->code >= 1U && event->code <= 65535U);
        PP_CHECK(event->state <= 1U);
        PP_CHECK(event->id == 0U && event->x == 0 && event->y == 0);
        break;
    case PP_INPUT_MOUSE_MOVE:
        // A motion of nothing is dropped by the driver, and so would make no line.
        PP_CHECK(event->x != 0 || event->y != 0);
        break;
    case PP_INPUT_MOUSE_POSITION:
        PP_CHECK(event->x >= 0 && event->x <= PP_INPUT_POSITION_MAX);
        PP_CHECK(event->y >= 0 && event->y <= PP_INPUT_POSITION_MAX);
        break;
    case PP_INPUT_MOUSE_BUTTON:
        PP_CHECK(event->code >= PP_MOUSE_LEFT && event->code <= PP_MOUSE_EXTRA_2);
        PP_CHECK(event->state <= 1U);
        break;
    case PP_INPUT_MOUSE_WHEEL:
        PP_CHECK(event->x != 0 || event->y != 0);
        break;
    default:
        PP_CHECK(false);
        break;
    }
}

static bool is_motion(uint32_t kind) {
    if (kind == PP_INPUT_MOUSE_MOVE) {
        return true;
    }
    return kind == PP_INPUT_MOUSE_POSITION;
}

// A loss holds a press, releases of what is held and a gamepad state, in this order, and no filler
// of its own. The keys and the button that it releases went down in this step or the one before.
static void check_loss(const pp_input_step_t *before, const pp_input_step_t *step) {
    PP_CHECK(before != NULL);
    const size_t events = pp_input_step_event_count(step);
    PP_CHECK(events >= 3U);
    PP_CHECK_EQUAL(step->events[0].state, 1U);
    PP_CHECK_EQUAL(step->events[events - 1U].kind, (uint32_t)PP_INPUT_GAMEPAD);
    for (size_t event = 1U; event + 1U < events; event++) {
        const pp_input_event_t *release = &step->events[event];
        PP_CHECK(release->kind == PP_INPUT_KEY || release->kind == PP_INPUT_MOUSE_BUTTON);
        PP_CHECK_EQUAL(release->state, 0U);
        pp_input_event_t press = *release;
        press.state = 1U;
        bool held = memcmp(&press, &step->events[0], sizeof press) == 0;
        for (size_t index = 0U; before != NULL && index < pp_input_step_event_count(before);
             index++) {
            if (memcmp(&press, &before->events[index], sizeof press) == 0) {
                held = true;
            }
        }
        PP_CHECK(held);
    }
}

static void script_is_well_formed(void) {
    size_t pad_states = 0U;
    size_t device_events = 0U;
    unsigned bursts = 0U;
    unsigned losses = 0U;
    for (size_t index = 0U; index < pp_input_script_count(); index++) {
        const pp_input_step_t *step = pp_input_script_step(index);
        PP_CHECK(step->name != NULL && step->name[0] != '\0');
        const size_t events = pp_input_step_event_count(step);
        const size_t lines = pp_input_step_line_count(step);
        PP_CHECK(events >= 1U);
        PP_CHECK(lines >= 1U);
        for (size_t line = 0U; line < lines; line++) {
            PP_CHECK(strncmp(step->lines[line], "input: ", 7U) == 0);
            PP_CHECK(strlen(step->lines[line]) < PP_INPUT_LOG_LINE_SIZE);
        }
        for (size_t event = 0U; event < events; event++) {
            check_event(&step->events[event]);
        }
        if (step->kind == PP_INPUT_STEP_PAD) {
            PP_CHECK_EQUAL(events, 1U);
            PP_CHECK_EQUAL(step->events[0].kind, (uint32_t)PP_INPUT_GAMEPAD);
            pad_states++;
            continue;
        }
        if (step->kind == PP_INPUT_STEP_LOSS) {
            check_loss(pp_input_script_step(index - 1U), step);
            losses++;
            continue;
        }
        PP_CHECK(step->kind == PP_INPUT_STEP_DEVICE || step->kind == PP_INPUT_STEP_BURST);
        device_events += events;
        if (step->kind == PP_INPUT_STEP_BURST) {
            bursts++;
            PP_CHECK(events >= 8U && events <= 16U);
        }
        bool last_was_motion = false;
        bool last_was_wheel = false;
        for (size_t event = 0U; event < events; event++) {
            const uint32_t kind = step->events[event].kind;
            PP_CHECK(kind != PP_INPUT_GAMEPAD);
            // The driver may drain a batch in parts, and the server merges neighbors, so a batch
            // has no two motions or two wheel turns without another event between them.
            PP_CHECK(!(is_motion(kind) && last_was_motion));
            PP_CHECK(!(kind == PP_INPUT_MOUSE_WHEEL && last_was_wheel));
            last_was_motion = is_motion(kind);
            last_was_wheel = kind == PP_INPUT_MOUSE_WHEEL;
        }
    }
    PP_CHECK(pad_states >= 50U);
    PP_CHECK(device_events >= 30U);
    PP_CHECK(bursts >= 2U);
    PP_CHECK_EQUAL(losses, 1U);
}

typedef struct pad_state_t {
    bool connected;
    pp_input_event_t last;
} pad_state_t;

// Writes the lines that the program's poll makes of a gamepad event, as input.c prints them, and
// returns how many; 0 where the event repeats the slot's state.
static size_t pad_lines(pad_state_t *slots, const pp_input_event_t *event, char lines[][160]) {
    pad_state_t *slot = &slots[event->id];
    size_t count = 0U;
    if (event->state == 0U) {
        PP_CHECK(slot->connected);
        slot->connected = false;
        (void)snprintf(lines[count++], 160, "input: pad %u gone", event->id);
        return count;
    }
    const uint32_t bits = event->code | (uint32_t)event->x | (uint32_t)event->y |
                          (uint32_t)event->right_x | (uint32_t)event->right_y |
                          event->left_trigger | event->right_trigger;
    const bool neutral = bits == 0U;
    if (!slot->connected) {
        (void)snprintf(lines[count++], 160, "input: pad %u connected", event->id);
        slot->connected = true;
        // A state that is neutral at the first poll is not printed; any other is.
        memset(&slot->last, 0, sizeof slot->last);
        if (neutral) {
            return count;
        }
    }
    if (slot->last.code == event->code && slot->last.x == event->x && slot->last.y == event->y &&
        slot->last.right_x == event->right_x && slot->last.right_y == event->right_y &&
        slot->last.left_trigger == event->left_trigger &&
        slot->last.right_trigger == event->right_trigger) {
        return count;
    }
    slot->last = *event;
    (void)snprintf(lines[count++], 160,
                   "input: pad %u buttons=%04x lt=%u rt=%u lx=%d ly=%d rx=%d ry=%d", event->id,
                   event->code, event->left_trigger, event->right_trigger, event->x, event->y,
                   event->right_x, event->right_y);
    return count;
}

static void pads_follow_the_program(void) {
    pad_state_t slots[PP_INPUT_GAMEPAD_SLOTS];
    memset(slots, 0, sizeof slots);
    for (size_t index = 0U; index < pp_input_script_count(); index++) {
        const pp_input_step_t *step = pp_input_script_step(index);
        if (step->kind == PP_INPUT_STEP_LOSS) {
            // The gamepad state comes last, and its lines first, since the program reads nothing
            // else.
            char first[4][160];
            const size_t last = pp_input_step_event_count(step) - 1U;
            const size_t shown = pad_lines(slots, &step->events[last], first);
            PP_CHECK(shown > 0U);
            for (size_t line = 0U; line < shown; line++) {
                PP_CHECK_TEXT(first[line], step->lines[line]);
            }
            PP_CHECK_TEXT(step->lines[shown], "input: reads again");
            continue;
        }
        if (step->kind != PP_INPUT_STEP_PAD) {
            continue;
        }
        char lines[4][160];
        const size_t count = pad_lines(slots, &step->events[0], lines);
        if (count != pp_input_step_line_count(step)) {
            (void)fprintf(stderr, "step \"%s\": %zu lines derived, %zu in the script\n", step->name,
                          count, pp_input_step_line_count(step));
        }
        PP_CHECK_EQUAL(count, pp_input_step_line_count(step));
        for (size_t line = 0U; line < count && line < pp_input_step_line_count(step); line++) {
            if (strcmp(lines[line], step->lines[line]) != 0) {
                (void)fprintf(stderr, "step \"%s\": derived \"%s\", script \"%s\"\n", step->name,
                              lines[line], step->lines[line]);
            }
            PP_CHECK_TEXT(lines[line], step->lines[line]);
        }
    }
}

// One of the scripts: gives a step, or NULL after the last one.
typedef const pp_input_step_t *(*script_t)(size_t index);

// Whether the file of a case's expected output holds the lines of the script, those of its gamepad
// states alone with pads_only, between the program's first and last line.
static void expect_file(const char *name, script_t script, bool pads_only) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/%s", PP_REPOSITORY_ROOT, name);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    char line[512];
    char want[512];
    (void)snprintf(want, sizeof want, "= %s\n", PP_INPUT_READY_LINE);
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK_TEXT(line, want);
    const pp_input_step_t *step = NULL;
    for (size_t index = 0U; (step = script(index)) != NULL; index++) {
        if (pads_only && step->kind != PP_INPUT_STEP_PAD) {
            continue;
        }
        for (size_t at = 0U; at < pp_input_step_line_count(step); at++) {
            (void)snprintf(want, sizeof want, "= %s\n", step->lines[at]);
            if (fgets(line, sizeof line, file) == NULL) {
                PP_CHECK(false);
                (void)fclose(file);
                return;
            }
            if (strcmp(line, want) != 0) {
                (void)fprintf(stderr, "step \"%s\": expected file has %s, script %s", step->name,
                              line, want);
            }
            PP_CHECK_TEXT(line, want);
        }
    }
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK_TEXT(line, "= result: pass\n");
    PP_CHECK(fgets(line, sizeof line, file) == NULL);
    (void)fclose(file);
}

// The case starts the script, its display is the monitor that the script assumes, or it has none
// for the gamepad states alone, and the program waits longer for its end than the sequence may
// take.
static void expect_case(const char *name, pp_case_input_t input) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/cases/%s", PP_REPOSITORY_ROOT, name);
    pp_case_t test;
    char error[256] = "";
    PP_CHECK(pp_case_read(path, &test, error, sizeof error));
    PP_CHECK(test.input == input);
    PP_CHECK(test.has_display == (input == PP_CASE_INPUT_SEQUENCE || input == PP_CASE_INPUT_TEXT));
    unsigned long seconds = 0U;
    bool stalls = false;
    bool no_raw = false;
    for (size_t index = 0U; index < test.argument_count; index++) {
        if (strcmp(test.arguments[index], "--seconds") == 0 && index + 1U < test.argument_count) {
            seconds = strtoul(test.arguments[index + 1U], NULL, 10);
        } else if (strcmp(test.arguments[index], "--stall") == 0) {
            stalls = true;
        } else if (strcmp(test.arguments[index], "--no-raw") == 0) {
            no_raw = true;
        }
    }
    const bool direct = (input == PP_CASE_INPUT_DIRECT || input == PP_CASE_INPUT_ONE_PAD ||
                         input == PP_CASE_INPUT_JOYSTICKS) != 0;
    const unsigned limit = direct ? PP_INPUT_DIRECT_SEQUENCE_SECONDS + PP_INPUT_DIRECT_STEP_SECONDS
                                  : PP_INPUT_SEQUENCE_SECONDS + PP_INPUT_STEP_SECONDS;
    PP_CHECK(seconds > limit);
    PP_CHECK(test.timeout_seconds > seconds);
    // The whole script has the loss, for which the program must stop reading.
    PP_CHECK(stalls == (input == PP_CASE_INPUT_SEQUENCE));
    // The text's lines name no raw input.
    PP_CHECK(no_raw == (input == PP_CASE_INPUT_TEXT));
    if (test.has_display) {
        PP_CHECK_EQUAL(test.display.width * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_WIDTH);
        PP_CHECK_EQUAL(test.display.height * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_HEIGHT);
    }
    pp_case_free(&test);
}

static void lines_match_expected_output(void) {
    expect_file("input.txt", pp_input_script_step, false);
    expect_case("input.json", PP_CASE_INPUT_SEQUENCE);
    expect_file("input_pads.txt", pp_input_script_step, true);
    expect_case("input_xinput1_3.json", PP_CASE_INPUT_PADS);
    expect_case("input_xinput9_1_0.json", PP_CASE_INPUT_PADS);
    expect_case("input_game_xinput.json", PP_CASE_INPUT_PADS);
    expect_file("input_text.txt", pp_input_text_step, false);
    expect_case("input_text.json", PP_CASE_INPUT_TEXT);
}

// --- The text ------------------------------------------------------------------------------

#define LEFT_SHIFT_USAGE 0xe1U

static void check_key(const pp_input_event_t *event, uint32_t usage, uint32_t state) {
    check_event(event);
    PP_CHECK_EQUAL(event->kind, (uint32_t)PP_INPUT_KEY);
    PP_CHECK_EQUAL(event->code, usage);
    PP_CHECK_EQUAL(event->state, state);
}

// Every printable ASCII character comes once and in order, then Tab, Backspace and Return, and a
// step is one press of a key, inside a press of Shift or alone, whose character is its middle line.
static void text_is_well_formed(void) {
    static const unsigned after[] = {0x09U, 0x08U, 0x0dU};
    const size_t printable = (size_t)('~' - ' ') + 1U;
    PP_CHECK_EQUAL(pp_input_text_count(), printable + 3U);
    PP_CHECK(pp_input_text_step(pp_input_text_count()) == NULL);
    for (size_t index = 0U; index < pp_input_text_count(); index++) {
        const pp_input_step_t *step = pp_input_text_step(index);
        PP_CHECK(step->kind == PP_INPUT_STEP_DEVICE);
        const size_t events = pp_input_step_event_count(step);
        PP_CHECK(events == 2U || events == 4U);
        const size_t key = (events / 2U) - 1U;
        if (events == 4U) {
            check_key(&step->events[0], LEFT_SHIFT_USAGE, 1U);
            check_key(&step->events[3], LEFT_SHIFT_USAGE, 0U);
        }
        check_key(&step->events[key], step->events[key].code, 1U);
        check_key(&step->events[key + 1U], step->events[key].code, 0U);
        PP_CHECK_EQUAL(pp_input_step_line_count(step), events + 1U);
        const unsigned character =
            index < printable ? (unsigned)' ' + (unsigned)index : after[index - printable];
        char want[32];
        (void)snprintf(want, sizeof want, "input: char %04x", character);
        PP_CHECK_TEXT(step->lines[events / 2U], want);
    }
}

// --- The loss ------------------------------------------------------------------------------

#define FAKE_QUEUE_EVENTS ((size_t)4U * PP_INPUT_QUEUE_CAPACITY)

// A queue that takes events up to its capacity and drops the rest, as the host's does while nobody
// drains it. It keeps what it took. A fake with a reader has room for everything.
typedef struct fake_queue_t {
    size_t capacity;
    size_t count;
    size_t gamepads;
    pp_input_event_t events[FAKE_QUEUE_EVENTS];
    // How many batches may still go out before a submit fails.
    size_t batches;
} fake_queue_t;

static bool fake_submit(void *context, const pp_input_event_t *events, uint32_t count,
                        uint32_t *dropped) {
    fake_queue_t *queue = context;
    *dropped = 0U;
    if (queue->batches == 0U) {
        return false;
    }
    queue->batches--;
    PP_CHECK(count <= (uint32_t)PP_INPUT_MAX_BATCH);
    for (uint32_t index = 0U; index < count; index++) {
        check_event(&events[index]);
        if (events[index].kind == PP_INPUT_GAMEPAD) {
            queue->gamepads++;
        } else if (queue->count < queue->capacity) {
            queue->events[queue->count++] = events[index];
        } else {
            (*dropped)++;
        }
    }
    return true;
}

static const pp_input_step_t *loss_step(void) {
    for (size_t index = 0U; index < pp_input_script_count(); index++) {
        if (pp_input_script_step(index)->kind == PP_INPUT_STEP_LOSS) {
            return pp_input_script_step(index);
        }
    }
    return NULL;
}

// The press waits behind more events than the driver takes with one drain, and with more behind it,
// the releases are not in the queue, and the gamepad state goes out.
static void loss_drops_the_releases(void) {
    static fake_queue_t queue;
    queue = (fake_queue_t){.capacity = PP_INPUT_QUEUE_CAPACITY, .batches = SIZE_MAX};
    const pp_input_step_t *step = loss_step();
    PP_CHECK(step != NULL);
    if (step == NULL) {
        return;
    }
    char message[256] = "";
    PP_CHECK(pp_input_play_loss(step, fake_submit, &queue, message, sizeof message));
    PP_CHECK_TEXT(message, "");
    PP_CHECK_EQUAL(queue.count, (size_t)PP_INPUT_QUEUE_CAPACITY);
    PP_CHECK_EQUAL(queue.gamepads, 1U);
    size_t presses = 0U;
    for (size_t index = 0U; index < queue.count; index++) {
        const pp_input_event_t *event = &queue.events[index];
        if (memcmp(event, &step->events[0], sizeof *event) == 0) {
            PP_CHECK_EQUAL(index, (size_t)PP_INPUT_QUEUE_CAPACITY / 2U);
            presses++;
            continue;
        }
        // The filler is no key of the script's steps, and of the range that HID page 7 reserves.
        PP_CHECK_EQUAL(event->kind, (uint32_t)PP_INPUT_KEY);
        PP_CHECK(event->code >= 0xe8U);
    }
    PP_CHECK_EQUAL(presses, 1U);
}

// A queue that somebody reads never fills, which is a failure and no endless loop.
static void loss_needs_a_full_queue(void) {
    static fake_queue_t queue;
    queue = (fake_queue_t){.capacity = FAKE_QUEUE_EVENTS, .batches = SIZE_MAX};
    const pp_input_step_t *step = loss_step();
    PP_CHECK(step != NULL);
    if (step == NULL) {
        return;
    }
    char message[256] = "";
    PP_CHECK(!pp_input_play_loss(step, fake_submit, &queue, message, sizeof message));
    PP_CHECK(strstr(message, "still reads") != NULL);
    PP_CHECK_EQUAL(queue.gamepads, 0U);

    // A press that finds no room is named.
    queue = (fake_queue_t){.capacity = 16U, .batches = SIZE_MAX};
    PP_CHECK(!pp_input_play_loss(step, fake_submit, &queue, message, sizeof message));
    PP_CHECK_TEXT(message, "the host dropped event 1 of the step");

    // A submit that fails ends the step, wherever it comes: in the filler, at the press, in the
    // rest of the filler and at the first release.
    static fake_queue_t whole;
    whole = (fake_queue_t){.capacity = PP_INPUT_QUEUE_CAPACITY, .batches = SIZE_MAX};
    PP_CHECK(pp_input_play_loss(step, fake_submit, &whole, message, sizeof message));
    const size_t batches = SIZE_MAX - whole.batches;
    for (size_t allowed = 0U; allowed < batches; allowed++) {
        queue = (fake_queue_t){.capacity = PP_INPUT_QUEUE_CAPACITY, .batches = allowed};
        message[0] = '\0';
        PP_CHECK(!pp_input_play_loss(step, fake_submit, &queue, message, sizeof message));
        PP_CHECK_TEXT(message, "pp_input_submit failed");
        PP_CHECK_EQUAL(queue.gamepads, 0U);
    }
}

// --- The smoke script ---------------------------------------------------------------------

#define SMOKE_STEPS 13U
#define SMOKE_BUTTON_A 0x1000U

// The smoke program's rules for the left stick: the level of the spin, from lx.
static int smoke_level(int stick) {
    if (stick >= 24576) {
        return 2;
    }
    if (stick >= 8192) {
        return 1;
    }
    if (stick > -8192) {
        return 0;
    }
    if (stick > -24576) {
        return -1;
    }
    return -2;
}

static const unsigned k_smoke_palette[4][3] = {
    {230U, 120U, 20U},
    {40U, 200U, 90U},
    {70U, 110U, 240U},
    {240U, 220U, 60U},
};

// What the smoke program remembers beside the state of its slot: the level of the spin and the
// index of the color, both 0 at the start.
typedef struct smoke_state_t {
    int level;
    unsigned color;
} smoke_state_t;

// Writes the lines that the smoke program makes of a gamepad event of slot 0, and returns how many:
// the lines of input.c's poll, then the new spin when the level changed after a state line, then
// the new color when A went from up to down.
static size_t smoke_lines(pad_state_t *slots, smoke_state_t *smoke, const pp_input_event_t *event,
                          char lines[][160]) {
    const pad_state_t *slot = &slots[event->id];
    uint32_t before = 0U;
    if (slot->connected) {
        before = slot->last.code;
    }
    size_t count = pad_lines(slots, event, lines);
    // The state line is the last of the poll's lines, when there is one.
    if (count == 0U || strstr(lines[count - 1U], " buttons=") == NULL) {
        return count;
    }
    const int level = smoke_level(event->x);
    if (level != smoke->level) {
        smoke->level = level;
        (void)snprintf(lines[count++], 160, "input: spin %d degrees per second", 90 + (90 * level));
    }
    if ((event->code & SMOKE_BUTTON_A) != 0U && (before & SMOKE_BUTTON_A) == 0U) {
        smoke->color = (smoke->color + 1U) % 4U;
        (void)snprintf(lines[count++], 160, "input: color %u = %u %u %u", smoke->color,
                       k_smoke_palette[smoke->color][0], k_smoke_palette[smoke->color][1],
                       k_smoke_palette[smoke->color][2]);
    }
    return count;
}

static void smoke_is_well_formed(void) {
    PP_CHECK_EQUAL(pp_input_smoke_count(), (size_t)SMOKE_STEPS);
    PP_CHECK(pp_input_smoke_step(SMOKE_STEPS) == NULL);
    for (size_t index = 0U; index < pp_input_smoke_count(); index++) {
        const pp_input_step_t *step = pp_input_smoke_step(index);
        PP_CHECK(step->name != NULL && step->name[0] != '\0');
        PP_CHECK(step->kind == PP_INPUT_STEP_PAD);
        PP_CHECK_EQUAL(pp_input_step_event_count(step), 1U);
        PP_CHECK(pp_input_step_line_count(step) >= 1U);
        check_event(&step->events[0]);
        PP_CHECK_EQUAL(step->events[0].kind, (uint32_t)PP_INPUT_GAMEPAD);
        // Slot 0 only, connected, and no trigger or right stick.
        PP_CHECK_EQUAL(step->events[0].id, 0U);
        PP_CHECK_EQUAL(step->events[0].state, 1U);
        PP_CHECK_EQUAL(step->events[0].left_trigger, 0U);
        PP_CHECK_EQUAL(step->events[0].right_trigger, 0U);
        PP_CHECK_EQUAL(step->events[0].right_x, 0);
        PP_CHECK_EQUAL(step->events[0].right_y, 0);
        for (size_t line = 0U; line < pp_input_step_line_count(step); line++) {
            PP_CHECK(strncmp(step->lines[line], PP_INPUT_TRANSCRIPT_PREFIX,
                             strlen(PP_INPUT_TRANSCRIPT_PREFIX)) == 0);
            PP_CHECK(strlen(step->lines[line]) < PP_INPUT_LOG_LINE_SIZE);
        }
    }
}

static void smoke_follows_the_program(void) {
    pad_state_t slots[PP_INPUT_GAMEPAD_SLOTS];
    memset(slots, 0, sizeof slots);
    smoke_state_t smoke = {0, 0U};
    for (size_t index = 0U; index < pp_input_smoke_count(); index++) {
        const pp_input_step_t *step = pp_input_smoke_step(index);
        char lines[6][160];
        const size_t count = smoke_lines(slots, &smoke, &step->events[0], lines);
        if (count != pp_input_step_line_count(step)) {
            (void)fprintf(stderr, "step \"%s\": %zu lines derived, %zu in the script\n", step->name,
                          count, pp_input_step_line_count(step));
        }
        PP_CHECK_EQUAL(count, pp_input_step_line_count(step));
        for (size_t line = 0U; line < count && line < pp_input_step_line_count(step); line++) {
            if (strcmp(lines[line], step->lines[line]) != 0) {
                (void)fprintf(stderr, "step \"%s\": derived \"%s\", script \"%s\"\n", step->name,
                              lines[line], step->lines[line]);
            }
            PP_CHECK_TEXT(lines[line], step->lines[line]);
        }
    }
    // The script ends with the level and the color as the case's image expects: color 1.
    PP_CHECK_EQUAL(smoke.level, 0);
    PP_CHECK_EQUAL(smoke.color, 1U);
}

// The lines of the expected file of the smoke case that start with "= input: " are the ready line
// and the script's lines, in order, and the file holds no others of that kind.
static void smoke_matches_expected_output(void) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/smoke.txt", PP_REPOSITORY_ROOT);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    char want[512];
    char line[512];
    const char *const marker = "= " PP_INPUT_TRANSCRIPT_PREFIX;
    size_t step_index = 0U;
    size_t at = 0U;
    bool ready = false;
    bool passed = false;
    while (fgets(line, sizeof line, file) != NULL) {
        if (strncmp(line, marker, strlen(marker)) != 0) {
            passed = strcmp(line, "= result: pass\n") == 0;
            continue;
        }
        const pp_input_step_t *step = pp_input_smoke_step(step_index);
        if (!ready) {
            (void)snprintf(want, sizeof want, "= %s\n", PP_INPUT_READY_LINE);
            ready = true;
        } else if (step != NULL) {
            (void)snprintf(want, sizeof want, "= %s\n", step->lines[at]);
            if (++at >= pp_input_step_line_count(step)) {
                at = 0U;
                step_index++;
            }
        } else {
            (void)fprintf(stderr, "smoke.txt has a line after the script's last: %s", line);
            PP_CHECK(false);
            break;
        }
        if (strcmp(line, want) != 0) {
            (void)fprintf(stderr, "smoke.txt has %s, the script %s", line, want);
        }
        PP_CHECK_TEXT(line, want);
    }
    (void)fclose(file);
    PP_CHECK(ready);
    PP_CHECK_EQUAL(step_index, pp_input_smoke_count());
    PP_CHECK_EQUAL(at, 0U);
    // The last line is the result.
    PP_CHECK(passed);
}

// The case of the smoke program has the display that the script assumes, an image and the tone.
static void smoke_case_matches_script(void) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/cases/smoke.json", PP_REPOSITORY_ROOT);
    pp_case_t test;
    char error[256] = "";
    PP_CHECK(pp_case_read(path, &test, error, sizeof error));
    PP_CHECK(test.input == PP_CASE_INPUT_SMOKE);
    PP_CHECK(test.has_display);
    PP_CHECK_EQUAL(test.display.width * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_WIDTH);
    PP_CHECK_EQUAL(test.display.height * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_HEIGHT);
    PP_CHECK(test.has_image);
    PP_CHECK(test.audio == PP_CASE_AUDIO_TONE);
    PP_CHECK(test.has_memory);
    unsigned long seconds = 0U;
    for (size_t index = 0U; index + 1U < test.argument_count; index++) {
        if (strcmp(test.arguments[index], "--seconds") == 0) {
            seconds = strtoul(test.arguments[index + 1U], NULL, 10);
        }
    }
    PP_CHECK(seconds > (unsigned long)PP_INPUT_SEQUENCE_SECONDS + PP_INPUT_STEP_SECONDS);
    pp_case_free(&test);
}

// --- The script of Windows.Gaming.Input ---------------------------------------------------

#define GAMING_LINES 400U

// What one slot shows, and whether the gamepad was used since it came: Wine reports all zero until
// the state differs from the one at the connection.
typedef struct gaming_slot_t {
    bool connected;
    bool used;
    pp_input_event_t first;
    pp_input_event_t last;
} gaming_slot_t;

// The lines that the program must print for all the events so far.
typedef struct gaming_model_t {
    gaming_slot_t slots[PP_INPUT_GAMEPAD_SLOTS];
    unsigned connected;
    size_t count;
    char lines[GAMING_LINES][160];
} gaming_model_t;

static char *next_gaming_line(gaming_model_t *model) {
    PP_CHECK(model->count < GAMING_LINES);
    return model->lines[model->count < GAMING_LINES ? model->count++ : GAMING_LINES - 1U];
}

static bool same_pad(const pp_input_event_t *left, const pp_input_event_t *right) {
    if (left->code != right->code || left->left_trigger != right->left_trigger ||
        left->right_trigger != right->right_trigger) {
        return false;
    }
    if (left->x != right->x || left->y != right->y || left->right_x != right->right_x) {
        return false;
    }
    return left->right_y == right->right_y;
}

// A stick as GamepadReading documents it, from -1 to 1 with 0 at rest.
static double stick(int32_t value) {
    if (value < 0) {
        return value / 32768.0;
    }
    return value / 32767.0;
}

static bool is_down(const pp_input_event_t *event, uint32_t button) {
    return (event->code & button) != 0U;
}

// The buttons of an XInput state in the order of the raw controller's numbers, each with its bit of
// GamepadButtons as Microsoft documents it.
static const struct {
    uint32_t xinput;
    uint32_t gamepad;
} k_gaming_buttons[] = {
    {PP_PAD_A, 0x4U},
    {PP_PAD_B, 0x8U},
    {PP_PAD_X, 0x10U},
    {PP_PAD_Y, 0x20U},
    {PP_PAD_LEFT_SHOULDER, 0x400U},
    {PP_PAD_RIGHT_SHOULDER, 0x800U},
    {PP_PAD_BACK, 0x2U},
    {PP_PAD_START, 0x1U},
    {PP_PAD_LEFT_THUMB, 0x1000U},
    {PP_PAD_RIGHT_THUMB, 0x2000U},
};
#define GAMING_BUTTONS (sizeof k_gaming_buttons / sizeof k_gaming_buttons[0])

// The position of the d-pad's switch, clockwise from 1 for up, and 0 for none. The index is 3 for
// down, 1 for up, 0 for neither, times 3, plus the same of right and left.
static unsigned gaming_switch(const pp_input_event_t *event) {
    static const unsigned positions[3][3] = {{0U, 7U, 3U}, {1U, 8U, 2U}, {5U, 6U, 4U}};
    unsigned vertical = 0U;
    unsigned horizontal = 0U;
    if (is_down(event, PP_PAD_DPAD_UP) != is_down(event, PP_PAD_DPAD_DOWN)) {
        vertical = is_down(event, PP_PAD_DPAD_UP) ? 1U : 2U;
    }
    if (is_down(event, PP_PAD_DPAD_LEFT) != is_down(event, PP_PAD_DPAD_RIGHT)) {
        horizontal = is_down(event, PP_PAD_DPAD_LEFT) ? 1U : 2U;
    }
    return positions[vertical][horizontal];
}

static void add_gamepad_line(gaming_model_t *model, unsigned slot, const pp_input_event_t *event) {
    // The bits of GamepadButtons for each position of the switch: up 0x40, down 0x80, left 0x100
    // and right 0x200.
    static const uint32_t directions[] = {
        0x0U, 0x40U, 0x240U, 0x200U, 0x280U, 0x80U, 0x180U, 0x100U, 0x140U,
    };
    uint32_t buttons = directions[gaming_switch(event)];
    for (size_t index = 0U; index < GAMING_BUTTONS; index++) {
        if (is_down(event, k_gaming_buttons[index].xinput)) {
            buttons |= k_gaming_buttons[index].gamepad;
        }
    }
    (void)snprintf(next_gaming_line(model), 160,
                   "input: pad %u gamepad buttons=%08x lt=%.6f rt=%.6f lx=%.6f ly=%.6f rx=%.6f "
                   "ry=%.6f",
                   slot, buttons, event->left_trigger / 255.0, event->right_trigger / 255.0,
                   stick(event->x), stick(event->y), stick(event->right_x), stick(event->right_y));
}

static void add_raw_line(gaming_model_t *model, unsigned slot, const pp_input_event_t *event) {
    char buttons[GAMING_BUTTONS + 1U] = "";
    for (size_t index = 0U; index < GAMING_BUTTONS; index++) {
        buttons[index] = is_down(event, k_gaming_buttons[index].xinput) ? '1' : '0';
    }
    // An axis runs from 0 to 1. The order is Wine's: Y before X, left before right.
    (void)snprintf(next_gaming_line(model), 160,
                   "input: pad %u raw buttons=%s switch=%u axes=%.6f %.6f %.6f %.6f %.6f %.6f",
                   slot, buttons, gaming_switch(event), (stick(event->y) + 1.0) / 2.0,
                   (stick(event->x) + 1.0) / 2.0, (stick(event->right_y) + 1.0) / 2.0,
                   (stick(event->right_x) + 1.0) / 2.0, event->left_trigger / 255.0,
                   event->right_trigger / 255.0);
}

static void add_list_line(gaming_model_t *model) {
    (void)snprintf(next_gaming_line(model), 160,
                   "input: lists hold %u gamepads and %u raw controllers", model->connected,
                   model->connected);
}

// Adds the lines that a new state of a connected pad makes.
static void add_state(gaming_model_t *model, unsigned number, const pp_input_event_t *event) {
    gaming_slot_t *slot = &model->slots[number];
    const pp_input_event_t rest = {.code = 0U};
    const pp_input_event_t shown = slot->used ? slot->last : rest;
    if (!same_pad(event, &slot->first)) {
        slot->used = true;
    }
    // The gamepad's line tells a state from the last reading, in which opposite directions are gone
    // already; the script has no step that differs in them alone.
    if (slot->used && !same_pad(event, &shown)) {
        add_gamepad_line(model, number, event);
    }
    if (!same_pad(event, &slot->last)) {
        add_raw_line(model, number, event);
    }
    slot->last = *event;
}

static void add_event(gaming_model_t *model, const pp_input_event_t *event) {
    gaming_slot_t *slot = &model->slots[event->id];
    if (event->state == 0U) {
        PP_CHECK(slot->connected);
        add_state(model, event->id, event);
        slot->connected = false;
        model->connected--;
        (void)snprintf(next_gaming_line(model), 160, "input: pad %u raw removed", event->id);
        (void)snprintf(next_gaming_line(model), 160, "input: pad %u gamepad removed", event->id);
        add_list_line(model);
        return;
    }
    if (!slot->connected) {
        *slot = (gaming_slot_t){.connected = true, .first = *event};
        model->connected++;
        (void)snprintf(next_gaming_line(model), 160,
                       "input: pad %u raw added: 045e:028e, buttons 10, switches 1, axes 6",
                       event->id);
        (void)snprintf(next_gaming_line(model), 160,
                       "input: pad %u is \"Xbox 360 Controller for Windows\", "
                       "{wgi/nrid/paneport-%u}",
                       event->id, event->id);
        (void)snprintf(next_gaming_line(model), 160, "input: pad %u gamepad added", event->id);
        add_list_line(model);
    }
    add_state(model, event->id, event);
}

// The lines of the script are those that follow from its events, in order. They are compared as one
// sequence, because the pad that leaves and comes straight back has the lines of its removal in the
// step of its return.
static void gaming_follows_the_program(void) {
    static gaming_model_t model;
    memset(&model, 0, sizeof model);
    size_t next = 0U;
    for (size_t index = 0U; index < pp_input_gaming_count(); index++) {
        const pp_input_step_t *step = pp_input_gaming_step(index);
        add_event(&model, &step->events[0]);
        for (size_t line = 0U; line < pp_input_step_line_count(step); line++, next++) {
            const char *derived = next < model.count ? model.lines[next] : "nothing";
            if (strcmp(derived, step->lines[line]) != 0) {
                (void)fprintf(stderr, "step \"%s\": derived \"%s\", script \"%s\"\n", step->name,
                              derived, step->lines[line]);
            }
            PP_CHECK_TEXT(derived, step->lines[line]);
        }
    }
    PP_CHECK_EQUAL(next, model.count);
    PP_CHECK_EQUAL(model.connected, 0U);
}

typedef const pp_input_step_t *(*pp_step_function_t)(size_t index);

// The script has every button alone, each end and the rest of every axis, all four slots at once,
// and a slot whose pad comes back.
static void check_pad_script(size_t count, pp_step_function_t step_at) {
    uint32_t alone = 0U;
    unsigned low = 0U;
    unsigned high = 0U;
    unsigned connected = 0U;
    unsigned most = 0U;
    unsigned connections = 0U;
    bool present[PP_INPUT_GAMEPAD_SLOTS] = {false};
    PP_CHECK(step_at(count) == NULL);
    for (size_t index = 0U; index < count; index++) {
        const pp_input_step_t *step = step_at(index);
        PP_CHECK(step->name != NULL && step->name[0] != '\0');
        PP_CHECK(step->kind == PP_INPUT_STEP_PAD);
        PP_CHECK_EQUAL(pp_input_step_event_count(step), 1U);
        PP_CHECK(pp_input_step_line_count(step) >= 1U);
        const pp_input_event_t *event = &step->events[0];
        check_event(event);
        PP_CHECK_EQUAL(event->kind, (uint32_t)PP_INPUT_GAMEPAD);
        for (size_t line = 0U; line < pp_input_step_line_count(step); line++) {
            PP_CHECK(strncmp(step->lines[line], PP_INPUT_TRANSCRIPT_PREFIX,
                             strlen(PP_INPUT_TRANSCRIPT_PREFIX)) == 0);
            PP_CHECK(strlen(step->lines[line]) < PP_INPUT_LOG_LINE_SIZE);
        }
        if ((event->code & (event->code - 1U)) == 0U) {
            alone |= event->code;
        }
        const int32_t axes[] = {event->x, event->y, event->right_x, event->right_y};
        for (unsigned axis = 0U; axis < 4U; axis++) {
            low |= axes[axis] == -32768 ? 1U << axis : 0U;
            high |= axes[axis] == 32767 ? 1U << axis : 0U;
        }
        high |= event->left_trigger == 255U ? 0x10U : 0U;
        high |= event->right_trigger == 255U ? 0x20U : 0U;
        if (event->state != 0U && !present[event->id]) {
            connections++;
            connected++;
        } else if (event->state == 0U) {
            connected--;
        }
        present[event->id] = event->state != 0U;
        most = connected > most ? connected : most;
    }
    PP_CHECK_EQUAL(alone, (uint32_t)PP_PAD_ALL);
    PP_CHECK_EQUAL(low, 0xfU);
    PP_CHECK_EQUAL(high, 0x3fU);
    PP_CHECK_EQUAL(most, (unsigned)PP_INPUT_GAMEPAD_SLOTS);
    PP_CHECK(connections > (unsigned)PP_INPUT_GAMEPAD_SLOTS);
}

static void gaming_is_well_formed(void) {
    check_pad_script(pp_input_gaming_count(), pp_input_gaming_step);
}

static void expect_line(FILE *file, const char *want) {
    char line[512] = "";
    char whole[512];
    (void)snprintf(whole, sizeof whole, "%s\n", want);
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK_TEXT(line, whole);
}

// The expected file of a case holds the program's first lines, the script's lines, the lists at the
// end, the two counts of events and the result.
static void expect_gaming_file(const char *name, const char *const *start, size_t count,
                               unsigned listed, unsigned calls) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/%s", PP_REPOSITORY_ROOT, name);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    for (size_t index = 0U; index < count; index++) {
        expect_line(file, start[index]);
    }
    for (size_t index = 0U; index < pp_input_gaming_count(); index++) {
        const pp_input_step_t *step = pp_input_gaming_step(index);
        for (size_t line = 0U; line < pp_input_step_line_count(step); line++) {
            char want[512];
            (void)snprintf(want, sizeof want, "= %s", step->lines[line]);
            expect_line(file, want);
        }
    }
    char want[128];
    expect_line(file, "= last lists hold 0 gamepads and 0 raw controllers");
    (void)snprintf(want, sizeof want, "= added events of gamepads from the first list: %u", listed);
    expect_line(file, want);
    (void)snprintf(want, sizeof want, "= calls of a handler that takes itself off: %u", calls);
    expect_line(file, want);
    expect_line(file, "= result: pass");
    PP_CHECK(fgetc(file) == EOF);
    (void)fclose(file);
}

static void gaming_matches_expected_output(void) {
    static const char ready[] = "= " PP_INPUT_READY_LINE;
    static const char activation[] = "~ first activation: [0-9]+ ms";
    const char *const empty_start[] = {
        activation,
        "= first lists hold 0 gamepads and 0 raw controllers",
        ready,
    };
    expect_gaming_file("gaming_input.txt", empty_start, 3U, 0U, 1U);
    expect_case("gaming_input.json", PP_CASE_INPUT_GAMING);
    // With --late the program is ready before it asks for the interface, and finds the gamepad.
    const char *const late_start[] = {
        ready,
        activation,
        "= first lists hold 1 gamepads and 1 raw controllers",
    };
    expect_gaming_file("gaming_input_xinput.txt", late_start, 3U, 1U, 1U);
    expect_case("gaming_input_xinput.json", PP_CASE_INPUT_GAMING);
    // With --lists it registers no handler.
    expect_gaming_file("gaming_input_lists.txt", late_start, 3U, 0U, 0U);
    expect_case("gaming_input_lists.json", PP_CASE_INPUT_GAMING);
}

// --- The scripts of DirectInput -------------------------------------------------------------

// What the program knows of each slot, and the lines that it must print for the events so far.
typedef struct direct_model_t {
    pp_input_event_t last[PP_INPUT_GAMEPAD_SLOTS];
    bool known[PP_INPUT_GAMEPAD_SLOTS];
    bool here[PP_INPUT_GAMEPAD_SLOTS];
    unsigned connected;
    size_t count;
    char lines[GAMING_LINES][160];
} direct_model_t;

static char *next_direct_line(direct_model_t *model) {
    PP_CHECK(model->count < GAMING_LINES);
    return model->lines[model->count < GAMING_LINES ? model->count++ : GAMING_LINES - 1U];
}

// The left stick's X as an axis from -1000 to 1000 with a dead zone of 2000 and a saturation of
// 8000, both in ten thousandths of the way from the center, as Microsoft documents them.
static int scaled_axis(int32_t value) {
    const double way = stick(value);
    const double length = way < 0.0 ? -way : way;
    if (length <= 0.2) {
        return 0;
    }
    const int size = length >= 0.8 ? 1000 : (int)(((length - 0.2) * 1000.0 / 0.6) + 0.5);
    return way < 0.0 ? -size : size;
}

// A hat in hundredths of a degree, clockwise from up, and -1 in the middle.
static int hat_of(const pp_input_event_t *event) {
    const unsigned position = gaming_switch(event);
    return position == 0U ? -1 : (int)(position - 1U) * 4500;
}

static int trigger_axis(const pp_input_event_t *event) {
    return 32768 + (((int)event->left_trigger - (int)event->right_trigger) * 128);
}

static void add_direct_state(direct_model_t *model, const pp_input_event_t *event) {
    char buttons[GAMING_BUTTONS + 1U] = "";
    for (size_t index = 0U; index < GAMING_BUTTONS; index++) {
        buttons[index] = is_down(event, k_gaming_buttons[index].xinput) ? '1' : '0';
    }
    (void)snprintf(next_direct_line(model), 160,
                   "input: pad %u x=%d y=%d z=%d rx=%d ry=%d hat=%d buttons=%s scaled=%d",
                   event->id, 32768 + event->x, 32767 - event->y, trigger_axis(event),
                   32768 + event->right_x, 32767 - event->right_y, hat_of(event), buttons,
                   scaled_axis(event->x));
}

static void add_direct_event(direct_model_t *model, const pp_input_event_t *event) {
    const unsigned slot = event->id;
    const pp_input_event_t rest = {.code = 0U};
    const bool here = event->state != 0U;
    if (here != model->here[slot]) {
        const char *what = here ? "back" : "lost";
        if (here && !model->known[slot]) {
            what = "added: 045e:028e, axes 5, buttons 10, hats 1";
        }
        model->here[slot] = here;
        model->known[slot] = true;
        model->last[slot] = rest;
        model->connected = here ? model->connected + 1U : model->connected - 1U;
        (void)snprintf(next_direct_line(model), 160, "input: pad %u %s", slot, what);
        (void)snprintf(next_direct_line(model), 160, "input: a game counts %u gamepads",
                       model->connected);
    }
    if (here && !same_pad(event, &model->last[slot])) {
        add_direct_state(model, event);
    }
    model->last[slot] = *event;
}

static void check_lines(const pp_input_step_t *step, const char lines[][160], size_t from,
                        size_t to) {
    PP_CHECK_EQUAL(to - from, pp_input_step_line_count(step));
    for (size_t line = 0U; line < pp_input_step_line_count(step); line++) {
        PP_CHECK_TEXT(from + line < to ? lines[from + line] : "nothing", step->lines[line]);
    }
}

static void check_direct_script(size_t count, pp_step_function_t step_at, unsigned left) {
    static direct_model_t model;
    memset(&model, 0, sizeof model);
    for (size_t index = 0U; index < count; index++) {
        const size_t from = model.count;
        add_direct_event(&model, &step_at(index)->events[0]);
        check_lines(step_at(index), model.lines, from, model.count);
    }
    PP_CHECK_EQUAL(model.connected, left);
}

// The lines of each step are those that follow from its event. The script of the count ends with
// one gamepad.
static void direct_follows_the_program(void) {
    check_direct_script(pp_input_direct_count(), pp_input_direct_step, 0U);
    check_direct_script(pp_input_one_pad_count(), pp_input_one_pad_step, 1U);
}

// Besides what every script of gamepad states has: the hat's eight directions, the middle by two
// opposite ones, and every button at once.
static void direct_is_well_formed(void) {
    check_pad_script(pp_input_direct_count(), pp_input_direct_step);
    PP_CHECK(pp_input_one_pad_step(pp_input_one_pad_count()) == NULL);
    unsigned directions = 0U;
    bool every_button = false;
    for (size_t index = 0U; index < pp_input_direct_count(); index++) {
        const pp_input_event_t *event = &pp_input_direct_step(index)->events[0];
        if (hat_of(event) >= 0) {
            directions |= 1U << (unsigned)(hat_of(event) / 4500);
        }
        // Every button but the four of the d-pad.
        if (event->code == 0xf3f0U) {
            every_button = true;
        }
    }
    PP_CHECK_EQUAL(directions, 0xffU);
    PP_CHECK(every_button);
}

static void joysticks_follow_the_program(void) {
    static char lines[GAMING_LINES][160];
    bool known[PP_INPUT_GAMEPAD_SLOTS] = {false};
    bool here[PP_INPUT_GAMEPAD_SLOTS] = {false};
    PP_CHECK(pp_input_joysticks_step(pp_input_joysticks_count()) == NULL);
    for (size_t index = 0U; index < pp_input_joysticks_count(); index++) {
        const pp_input_step_t *step = pp_input_joysticks_step(index);
        const pp_input_event_t *event = &step->events[0];
        size_t count = 0U;
        check_event(event);
        if (event->state == 0U) {
            // 167 is JOYERR_UNPLUGGED.
            (void)snprintf(lines[count++], 160, "input: joystick %u gone, code 167", event->id);
            here[event->id] = false;
            check_lines(step, lines, 0U, count);
            continue;
        }
        if (!here[event->id]) {
            (void)snprintf(lines[count++], 160, "input: joystick %u %s", event->id,
                           known[event->id] ? "back" : "found");
        }
        here[event->id] = true;
        known[event->id] = true;
        unsigned buttons = 0U;
        for (size_t button = 0U; button < GAMING_BUTTONS; button++) {
            buttons |= is_down(event, k_gaming_buttons[button].xinput) ? 1U << button : 0U;
        }
        (void)snprintf(lines[count++], 160,
                       "input: joystick %u x=%d y=%d z=%d r=%d u=%d v=0 hat=%d buttons=%03x",
                       event->id, 32768 + event->x, 32767 - event->y, trigger_axis(event),
                       32767 - event->right_y, 32768 + event->right_x,
                       hat_of(event) < 0 ? 65535 : hat_of(event), buttons);
        check_lines(step, lines, 0U, count);
    }
}

// The lines of the transcript in an expected file are the ready line and those of the script, and
// the file ends with the wanted line and the result.
static void expect_direct_file(const char *name, pp_case_input_t input, size_t count,
                               pp_step_function_t step_at, const char *last) {
    static const char prefix[] = "= " PP_INPUT_TRANSCRIPT_PREFIX;
    char path[1024];
    (void)snprintf(path, sizeof path, "%s.json", name);
    expect_case(path, input);
    (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/%s.txt", PP_REPOSITORY_ROOT, name);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    char before[512] = "";
    char line[512] = "";
    size_t step = 0U;
    size_t place = 0U;
    bool ready = false;
    while (fgets(line, sizeof line, file) != NULL) {
        char *end = strchr(line, '\n');
        if (end != NULL) {
            *end = '\0';
        }
        if (strncmp(line, prefix, strlen(prefix)) == 0) {
            if (!ready) {
                PP_CHECK_TEXT(line + 2U, PP_INPUT_READY_LINE);
                ready = true;
            } else {
                PP_CHECK(step < count);
                PP_CHECK_TEXT(line + 2U, step < count ? step_at(step)->lines[place] : "nothing");
                place++;
                if (step < count && place == pp_input_step_line_count(step_at(step))) {
                    step++;
                    place = 0U;
                }
            }
        }
        if (strcmp(line, "= result: pass") != 0) {
            (void)snprintf(before, sizeof before, "%s", line);
        }
    }
    PP_CHECK_TEXT(line, "= result: pass");
    PP_CHECK_EQUAL(step, count);
    if (last != NULL) {
        PP_CHECK_TEXT(before, last);
    }
    (void)fclose(file);
}

static void direct_matches_expected_output(void) {
    static const char *const names[] = {
        "direct_input",
        "direct_input_xinput_first",
        "direct_input_old",
    };
    for (size_t index = 0U; index < sizeof names / sizeof names[0]; index++) {
        expect_direct_file(names[index], PP_CASE_INPUT_DIRECT, pp_input_direct_count(),
                           pp_input_direct_step, "= at the end a game counts 0 gamepads by wmi");
    }
    static const char *const ways[] = {"wmi", "setup", "raw", "path", "ids"};
    for (size_t index = 0U; index < sizeof ways / sizeof ways[0]; index++) {
        char name[64];
        char last[64];
        (void)snprintf(name, sizeof name, "direct_input_by_%s", ways[index]);
        (void)snprintf(last, sizeof last, "= at the end a game counts 1 gamepads by %s",
                       ways[index]);
        expect_direct_file(name, PP_CASE_INPUT_ONE_PAD, pp_input_one_pad_count(),
                           pp_input_one_pad_step, last);
    }
    expect_direct_file("direct_input_joysticks", PP_CASE_INPUT_JOYSTICKS,
                       pp_input_joysticks_count(), pp_input_joysticks_step, NULL);
}

// --- The script of kill_in_input_drain -----------------------------------------------------

// The virtual key of a usage of HID page 7 that is a letter.
static unsigned letter_of(uint32_t usage) {
    PP_CHECK(usage >= 0x04U && usage <= 0x1dU);
    return 'A' + (usage - 0x04U);
}

// Whether the text ends the line.
static bool ends_line(const char *line, const char *text) {
    const size_t length = strlen(line);
    const size_t size = strlen(text);
    if (length < size) {
        return false;
    }
    return strcmp(line + length - size, text) == 0;
}

// Every step answers what the program asked for with the last line of the step before: a key for
// the parent, one move for a child that waits, and moves for a child that takes them. The lines of
// a key name it.
static void drain_follows_the_program(void) {
    const char *asked = PP_INPUT_READY_LINE;
    size_t keys = 0U;
    size_t floods = 0U;
    size_t single_moves = 0U;
    for (size_t index = 0U; index < pp_input_drain_count(); index++) {
        const pp_input_step_t *step = pp_input_drain_step(index);
        PP_CHECK(step->name != NULL && step->name[0] != '\0');
        const size_t events = pp_input_step_event_count(step);
        const size_t lines = pp_input_step_line_count(step);
        PP_CHECK(lines >= 2U);
        for (size_t event = 0U; event < events; event++) {
            check_event(&step->events[event]);
        }
        if (ends_line(asked, " takes input")) {
            PP_CHECK(step->kind == PP_INPUT_STEP_MOVES);
            PP_CHECK_EQUAL(events, 0U);
            floods++;
        } else if (ends_line(asked, " a child waits for input")) {
            PP_CHECK(step->kind == PP_INPUT_STEP_DEVICE);
            PP_CHECK_EQUAL(events, 1U);
            PP_CHECK_EQUAL(step->events[0].kind, (uint32_t)PP_INPUT_MOUSE_MOVE);
            single_moves++;
        } else {
            PP_CHECK(ends_line(asked, "ready") || ends_line(asked, "the parent waits for input"));
            PP_CHECK(step->kind == PP_INPUT_STEP_DEVICE);
            PP_CHECK_EQUAL(events, 2U);
            // The keys go through the alphabet, down and up.
            PP_CHECK_EQUAL(letter_of(step->events[0].code), 'A' + (unsigned)keys);
            PP_CHECK_EQUAL(step->events[1].code, step->events[0].code);
            PP_CHECK(step->events[0].state == 1U && step->events[1].state == 0U);
            char want[64];
            (void)snprintf(want, sizeof want, "input: key down vk=%02x ", 'A' + (unsigned)keys);
            PP_CHECK(strncmp(step->lines[0], want, strlen(want)) == 0);
            (void)snprintf(want, sizeof want, "input: key up vk=%02x ", 'A' + (unsigned)keys);
            PP_CHECK(strncmp(step->lines[1], want, strlen(want)) == 0);
            keys++;
        }
        asked = step->lines[lines - 1U];
    }
    PP_CHECK(pp_input_drain_step(pp_input_drain_count()) == NULL);
    // The last line asks for nothing: it is the parent's last key.
    PP_CHECK(strstr(asked, "key up") != NULL);
    PP_CHECK_EQUAL(keys, 7U);
    PP_CHECK_EQUAL(single_moves, 1U);
    PP_CHECK_EQUAL(floods, 5U);
}

// The expected output of the case is the ready line, the lines of the script and the result.
static void drain_matches_expected_output(void) {
    static const char name[] = "tests/runtime/expected/kill_in_input_drain.txt";
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/%s", PP_REPOSITORY_ROOT, name);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    char line[512];
    char want[512];
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK_TEXT(line, "= " PP_INPUT_READY_LINE "\n");
    for (size_t index = 0U; index < pp_input_drain_count(); index++) {
        const pp_input_step_t *step = pp_input_drain_step(index);
        for (size_t at = 0U; at < pp_input_step_line_count(step); at++) {
            (void)snprintf(want, sizeof want, "= %s\n", step->lines[at]);
            PP_CHECK(fgets(line, sizeof line, file) != NULL);
            PP_CHECK_TEXT(line, want);
        }
    }
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK_TEXT(line, "= result: pass\n");
    PP_CHECK(fgets(line, sizeof line, file) == NULL);
    (void)fclose(file);
}

// The case has the display that the script assumes, one child for each that the script names, and
// more time than the sequence.
static void drain_case_matches_script(void) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/cases/kill_in_input_drain.json",
                   PP_REPOSITORY_ROOT);
    pp_case_t test;
    char error[256] = "";
    PP_CHECK(pp_case_read(path, &test, error, sizeof error));
    PP_CHECK(test.input == PP_CASE_INPUT_DRAIN);
    PP_CHECK(test.has_display);
    PP_CHECK_EQUAL(test.display.width * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_WIDTH);
    PP_CHECK_EQUAL(test.display.height * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_HEIGHT);
    unsigned ended = 0U;
    for (size_t index = 0U; index < pp_input_drain_count(); index++) {
        if (strstr(pp_input_drain_step(index)->lines[0], " was terminated") != NULL) {
            ended++;
        }
    }
    PP_CHECK_EQUAL(test.children.ended, ended);
    PP_CHECK(test.timeout_seconds > PP_INPUT_DRAIN_SEQUENCE_SECONDS);
    PP_CHECK(PP_INPUT_DRAIN_SEQUENCE_SECONDS > PP_INPUT_DRAIN_STEP_SECONDS);
    pp_case_free(&test);
}

// The moves are valid events, never leave the range of one turn, and any that the driver takes at
// once add up to a motion, except where a stretch turns back over itself.
static void drain_moves_stay_on_the_monitor(void) {
    int32_t place = 0;
    int32_t furthest = 0;
    int32_t before = 0;
    unsigned turns = 0U;
    for (size_t index = 0U; index < (size_t)5U * PP_INPUT_DRAIN_TURN; index++) {
        pp_input_event_t move;
        pp_input_drain_move(index, &move);
        check_event(&move);
        PP_CHECK_EQUAL(move.kind, (uint32_t)PP_INPUT_MOUSE_MOVE);
        if (index > 0U && move.x != before) {
            turns++;
        }
        before = move.x;
        place += move.x;
        PP_CHECK(place >= 0);
        furthest = place > furthest ? place : furthest;
    }
    PP_CHECK_EQUAL(turns, 4U);
    PP_CHECK_EQUAL(furthest, (int32_t)PP_INPUT_DRAIN_TURN);
    // The pointer may start in the middle of the monitor, and the move for the first child goes the
    // same way.
    PP_CHECK(furthest + 16 < PP_INPUT_SCRIPT_WIDTH / 2);
}

// A window above small_window.exe's own, from the corner of that one's client area, or one of no
// width for none.
typedef struct {
    int left;
    int top;
    int width;
    int height;
} box_t;

static bool in_box(const box_t *box, double x, double y) {
    return (x >= box->left && x < box->left + box->width && y >= box->top &&
            y < box->top + box->height) != 0;
}

// The pixels of small_window.exe's client area that a place on the layer is, by the rule of
// display-driver.md section 6: the window, and the box that stands out of it to the right and
// below, as large as fits in a drawable of the layer's shape, which is twice as wide as high, and
// centered. A place in neither is the nearest pixel of the window, which is nearer than the box in
// every step.
static void client_pixel(int width, int height, const box_t *box, const pp_input_event_t *event,
                         int *x, int *y) {
    const double shown_width = fmax(width, box->left + box->width);
    const double shown_height = fmax(height, box->top + box->height);
    const double canvas_height = fmax(shown_height, shown_width / 2.0);
    const double canvas_width = canvas_height * 2.0;
    double pixel_x = ((event->x / 65536.0) * canvas_width) - ((canvas_width - shown_width) / 2.0);
    double pixel_y =
        ((event->y / 65536.0) * canvas_height) - ((canvas_height - shown_height) / 2.0);
    if (!in_box(box, pixel_x, pixel_y)) {
        pixel_x = fmin(fmax(pixel_x, 0.0), width - 1);
        pixel_y = fmin(fmax(pixel_y, 0.0), height - 1);
    }
    *x = (int)pixel_x;
    *y = (int)pixel_y;
}

static void window_is_well_formed(void) {
    PP_CHECK(pp_input_window_count() >= 1U);
    PP_CHECK(pp_input_window_step(pp_input_window_count()) == NULL);
    for (size_t index = 0U; index < pp_input_window_count(); index++) {
        const pp_input_step_t *step = pp_input_window_step(index);
        PP_CHECK(step->name != NULL && step->name[0] != '\0');
        PP_CHECK(step->kind == PP_INPUT_STEP_DEVICE);
        PP_CHECK(pp_input_step_event_count(step) >= 2U);
        PP_CHECK(pp_input_step_line_count(step) >= 1U);
        for (size_t event = 0U; event < pp_input_step_event_count(step); event++) {
            check_event(&step->events[event]);
        }
        for (size_t line = 0U; line < pp_input_step_line_count(step); line++) {
            PP_CHECK(strncmp(step->lines[line], "input: ", 7U) == 0);
            PP_CHECK(strlen(step->lines[line]) < PP_INPUT_LOG_LINE_SIZE);
        }
        PP_CHECK(step->picture != NULL);
        if (step->picture == NULL) {
            continue;
        }
        // A letter for each of the nine points of the harness's layer host.
        PP_CHECK_EQUAL(strlen(step->picture->points), 9U);
        PP_CHECK_EQUAL(strspn(step->picture->points, "ibk"), 9U);
        PP_CHECK(step->picture->width == 2U * step->picture->height);
    }
}

// Writes the line that small_window.exe prints for the left button at a pixel of its client area.
static void touch_line(const box_t *box, bool down, int x, int y, char *line, size_t size) {
    const char *state = down ? "down" : "up";
    if (in_box(box, x, y)) {
        (void)snprintf(line, size, "input: box button left %s x=%d y=%d", state, x - box->left,
                       y - box->top);
    } else {
        (void)snprintf(line, size, "input: button left %s x=%d y=%d", state, x, y);
    }
}

// Compares the lines of a step's touches with those that the rule gives. A step that starts with a
// mouse move has its place from the step before, and is left out.
static void check_touches(const pp_input_step_t *step, int width, int height, const box_t *box) {
    size_t at = 0U;
    int x = -1;
    int y = -1;
    for (size_t event = 0U; event < pp_input_step_event_count(step); event++) {
        const pp_input_event_t *sent = &step->events[event];
        if (sent->kind == PP_INPUT_MOUSE_POSITION) {
            client_pixel(width, height, box, sent, &x, &y);
        }
        if (sent->kind != PP_INPUT_MOUSE_BUTTON || sent->code != PP_MOUSE_LEFT || x < 0) {
            continue;
        }
        char want[160];
        touch_line(box, sent->state != 0U, x, y, want, sizeof want);
        PP_CHECK_TEXT(step->lines[at], want);
        at++;
    }
}

// The lines of the touches name the pixels that the rule gives.
static void window_follows_the_picture(void) {
    int width = 640;
    int height = 360;
    static const box_t k_none = {0, 0, 0, 0};
    static const box_t k_near = {200, 60, 240, 200};
    static const box_t k_far = {600, 300, 240, 120};
    const box_t *box = &k_none;
    for (size_t index = 0U; index < pp_input_window_count(); index++) {
        const pp_input_step_t *step = pp_input_window_step(index);
        const char *line = step->lines[0];
        if (strcmp(line, "input: window 256x384") == 0) {
            width = 256;
            height = 384;
        } else if (strcmp(line, "input: window 1024x512") == 0) {
            width = 1024;
            height = 512;
        } else if (strcmp(line, "input: window 640x360") == 0) {
            width = 640;
            height = 360;
        } else if (strcmp(line, "input: box shown") == 0) {
            box = &k_near;
        } else if (strcmp(line, "input: far box shown") == 0) {
            box = &k_far;
        } else if (strcmp(line, "input: box closed") == 0) {
            box = &k_none;
        }
        PP_CHECK(step->picture != NULL && (step->picture->box != NULL) == (box != &k_none));
        check_touches(step, width, height, box);
    }
}

// The cases of small_window.exe have the display that the script assumes, and the files of their
// expected output hold the ready line, the script's lines and the result.
static void window_cases_match_script(void) {
    static const char *const k_cases[] = {
        "small_window",
        "small_window_upscaled",
        "x86_small_window",
    };
    for (size_t which = 0U; which < sizeof k_cases / sizeof k_cases[0]; which++) {
        char path[1024];
        (void)snprintf(path, sizeof path, "%s/tests/runtime/cases/%s.json", PP_REPOSITORY_ROOT,
                       k_cases[which]);
        pp_case_t test;
        char error[256] = "";
        PP_CHECK(pp_case_read(path, &test, error, sizeof error));
        PP_CHECK(test.input == PP_CASE_INPUT_WINDOW);
        PP_CHECK_EQUAL(test.display.width * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_WIDTH);
        PP_CHECK_EQUAL(test.display.height * test.display.scale, (uint32_t)PP_INPUT_SCRIPT_HEIGHT);
        PP_CHECK_TEXT(test.expected, "small_window.txt");
        pp_case_free(&test);
    }
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/small_window.txt",
                   PP_REPOSITORY_ROOT);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    char line[512] = "";
    char want[512];
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK_TEXT(line, "= " PP_INPUT_READY_LINE "\n");
    for (size_t index = 0U; index < pp_input_window_count(); index++) {
        const pp_input_step_t *step = pp_input_window_step(index);
        for (size_t at = 0U; at < pp_input_step_line_count(step); at++) {
            (void)snprintf(want, sizeof want, "= %s\n", step->lines[at]);
            PP_CHECK(fgets(line, sizeof line, file) != NULL);
            PP_CHECK_TEXT(line, want);
        }
    }
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK_TEXT(line, "= result: pass\n");
    PP_CHECK(fgets(line, sizeof line, file) == NULL);
    (void)fclose(file);
}

// The monitor of the script of screen_sizes.exe, that of the owner's phone.
#define SIZES_WIDTH 2622
#define SIZES_HEIGHT 1206

// The pixel of a mode that a position of 65536 across the layer is, by the rule of
// display-driver.md section 6: the mode as large as fits in a drawable of the screen's shape and
// centered, and a place beside it the nearest pixel of its edge. The driver maps a touch with the
// exact sizes (whole false). whole rounds the drawable's size and cuts the black beside the mode
// down to whole pixels, only as a margin: no position of the script may lie so near the edge of a
// pixel that this changes it.
static int mode_pixel(int position, int mode, int other, bool horizontal, bool whole) {
    const double shape = (double)SIZES_WIDTH / SIZES_HEIGHT;
    const int width = horizontal ? mode : other;
    const int height = horizontal ? other : mode;
    const double canvas_height = fmax(height, width / shape);
    double canvas = horizontal ? canvas_height * shape : canvas_height;
    if (whole) {
        canvas = round(canvas);
    }
    double beside = (canvas - mode) / 2.0;
    if (whole) {
        beside = floor(beside);
    }
    const double pixel = floor(((position / 65536.0) * canvas) - beside);
    return (int)fmin(fmax(pixel, 0.0), mode - 1);
}

static void screen_sizes_is_well_formed(void) {
    PP_CHECK(pp_input_screen_sizes_count() >= 1U);
    PP_CHECK(pp_input_screen_sizes_step(pp_input_screen_sizes_count()) == NULL);
    for (size_t index = 0U; index < pp_input_screen_sizes_count(); index++) {
        const pp_input_step_t *step = pp_input_screen_sizes_step(index);
        PP_CHECK(step->name != NULL && step->name[0] != '\0');
        PP_CHECK(step->kind == PP_INPUT_STEP_DEVICE);
        PP_CHECK(pp_input_step_event_count(step) >= 2U);
        PP_CHECK(pp_input_step_line_count(step) >= 1U);
        for (size_t event = 0U; event < pp_input_step_event_count(step); event++) {
            check_event(&step->events[event]);
        }
        for (size_t line = 0U; line < pp_input_step_line_count(step); line++) {
            PP_CHECK(strncmp(step->lines[line], "input: ", 7U) == 0);
            PP_CHECK(strlen(step->lines[line]) < PP_INPUT_LOG_LINE_SIZE);
        }
        PP_CHECK(step->picture != NULL);
        if (step->picture == NULL) {
            continue;
        }
        PP_CHECK_EQUAL(strlen(step->picture->points), 9U);
        PP_CHECK_EQUAL(strspn(step->picture->points, "ikm."), 9U);
        PP_CHECK(step->picture->box == NULL);
    }
}

// The pictures have the sizes of the modes that the program says it shows, and the lines of the
// touches name the pixels that the rule gives, with the drawable's exact size and with its whole
// one.
static void screen_sizes_follows_the_picture(void) {
    int width = 640;
    int height = 480;
    for (size_t index = 0U; index < pp_input_screen_sizes_count(); index++) {
        const pp_input_step_t *step = pp_input_screen_sizes_step(index);
        if (strcmp(step->lines[0], "input: shown swapchain") == 0) {
            width = 1280;
            height = 720;
        } else if (strcmp(step->lines[0], "input: shown ddraw 16") == 0) {
            width = 640;
            height = 480;
        } else if (strcmp(step->lines[0], "input: shown back") == 0) {
            width = SIZES_WIDTH;
            height = SIZES_HEIGHT;
        }
        const double shape = (double)SIZES_WIDTH / SIZES_HEIGHT;
        const double canvas_height = fmax(height, width / shape);
        PP_CHECK(step->picture != NULL);
        if (step->picture == NULL) {
            continue;
        }
        PP_CHECK_EQUAL(step->picture->width, (uint32_t)lround(canvas_height * shape));
        PP_CHECK_EQUAL(step->picture->height, (uint32_t)lround(canvas_height));
        size_t at = 0U;
        for (size_t event = 0U; event < pp_input_step_event_count(step); event++) {
            const pp_input_event_t *sent = &step->events[event];
            if (sent->kind != PP_INPUT_MOUSE_POSITION) {
                continue;
            }
            for (int whole = 0; whole < 2; whole++) {
                const int x = mode_pixel(sent->x, width, height, true, whole != 0);
                const int y = mode_pixel(sent->y, height, width, false, whole != 0);
                char want[160];
                (void)snprintf(want, sizeof want, "input: button left down x=%d y=%d", x, y);
                PP_CHECK_TEXT(step->lines[at], want);
                (void)snprintf(want, sizeof want, "input: button left up x=%d y=%d", x, y);
                PP_CHECK_TEXT(step->lines[at + 1U], want);
            }
            at += 2U;
        }
    }
}

// The cases of screen_sizes.exe have the display that the script assumes, and the lines that start
// with "input: " in the files of their expected output are the ready line and the script's.
static void screen_sizes_cases_match_script(void) {
    static const char *const k_cases[] = {"screen_sizes", "x86_screen_sizes"};
    for (size_t which = 0U; which < sizeof k_cases / sizeof k_cases[0]; which++) {
        char path[1024];
        (void)snprintf(path, sizeof path, "%s/tests/runtime/cases/%s.json", PP_REPOSITORY_ROOT,
                       k_cases[which]);
        pp_case_t test;
        char error[256] = "";
        PP_CHECK(pp_case_read(path, &test, error, sizeof error));
        PP_CHECK(test.input == PP_CASE_INPUT_SCREEN_SIZES);
        PP_CHECK_EQUAL(test.display.width * test.display.scale, (uint32_t)SIZES_WIDTH);
        PP_CHECK_EQUAL(test.display.height * test.display.scale, (uint32_t)SIZES_HEIGHT);
        char expected[64];
        (void)snprintf(expected, sizeof expected, "%s.txt", k_cases[which]);
        PP_CHECK_TEXT(test.expected, expected);
        pp_case_free(&test);

        (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/%s.txt", PP_REPOSITORY_ROOT,
                       k_cases[which]);
        FILE *file = fopen(path, "r");
        PP_CHECK(file != NULL);
        if (file == NULL) {
            continue;
        }
        char line[512] = "";
        char want[512];
        size_t index = 0U;
        size_t at = 0U;
        bool ready = false;
        while (fgets(line, sizeof line, file) != NULL) {
            if (strncmp(line, "= input: ", 9U) != 0) {
                continue;
            }
            if (!ready) {
                PP_CHECK_TEXT(line, "= " PP_INPUT_READY_LINE "\n");
                ready = true;
                continue;
            }
            const pp_input_step_t *step = pp_input_screen_sizes_step(index);
            PP_CHECK(step != NULL);
            if (step == NULL) {
                break;
            }
            (void)snprintf(want, sizeof want, "= %s\n", step->lines[at]);
            PP_CHECK_TEXT(line, want);
            at++;
            if (at == pp_input_step_line_count(step)) {
                index++;
                at = 0U;
            }
        }
        PP_CHECK_EQUAL(index, pp_input_screen_sizes_count());
        PP_CHECK_TEXT(line, "= result: pass\n");
        (void)fclose(file);
    }
}

// --- The log ------------------------------------------------------------------------------

typedef struct feeder_t {
    pp_input_log_t *log;
    const char *const *lines;
    size_t count;
    unsigned pause_milliseconds;
} feeder_t;

static void *feed(void *argument) {
    feeder_t *feeder = argument;
    for (size_t index = 0U; index < feeder->count; index++) {
        const struct timespec pause = {0, (long)feeder->pause_milliseconds * 1000000L};
        (void)nanosleep(&pause, NULL);
        pp_input_log_add(feeder->log, feeder->lines[index]);
    }
    return NULL;
}

static bool never(void *context) {
    (void)context;
    return false;
}

static bool always(void *context) {
    (void)context;
    return true;
}

static void log_waits_for_lines(void) {
    static pp_input_log_t log;
    PP_CHECK(pp_input_log_init(&log));
    const char *const lines[] = {"input: a", "input: b", "input: c"};
    pp_input_log_add(&log, "input: ready");
    feeder_t feeder = {&log, lines, 3U, 20U};
    pthread_t thread;
    char message[256] = "";
    uint64_t first = 0U;
    const uint64_t before = pp_input_now_nanoseconds();
    PP_CHECK_EQUAL(pthread_create(&thread, NULL, feed, &feeder), 0);
    PP_CHECK(pp_input_log_wait(&log, 1U, lines, 3U, 5000U, never, NULL, NULL, &first, message,
                               sizeof message) == PP_INPUT_WAIT_OK);
    // The first line came after the 20 ms pause and before the wait ended.
    PP_CHECK(first >= before + 15000000U);
    PP_CHECK(first <= pp_input_now_nanoseconds());
    (void)pthread_join(thread, NULL);
    PP_CHECK_EQUAL(pp_input_log_count(&log), 4U);
    // Lines that are already there end the wait at once, and extra lines are not looked at.
    pp_input_log_add(&log, "input: more");
    PP_CHECK(pp_input_log_wait(&log, 1U, lines, 3U, 100U, NULL, NULL, NULL, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_OK);
    // A wait for no lines is done.
    PP_CHECK(pp_input_log_wait(&log, 1U, lines, 0U, 100U, NULL, NULL, NULL, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_OK);
    // A line longer than the log holds is cut, so it differs from every line of the script.
    char long_line[400];
    memset(long_line, 'x', sizeof long_line);
    long_line[sizeof long_line - 1U] = '\0';
    pp_input_log_add(&log, long_line);
    const char *const wanted[] = {long_line};
    PP_CHECK(pp_input_log_wait(&log, 5U, wanted, 1U, 100U, NULL, NULL, NULL, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_MISMATCH);
    pp_input_log_destroy(&log);
}

static void log_names_a_wrong_line(void) {
    static pp_input_log_t log;
    PP_CHECK(pp_input_log_init(&log));
    const char *const lines[] = {"input: a", "input: b", "input: c"};
    pp_input_log_add(&log, "input: a");
    pp_input_log_add(&log, "input: x");
    char message[256] = "";
    // The wrong second line ends the wait before the third arrives or the time passes.
    const uint64_t before = pp_input_now_nanoseconds();
    PP_CHECK(pp_input_log_wait(&log, 0U, lines, 3U, 5000U, never, NULL, NULL, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_MISMATCH);
    PP_CHECK(pp_input_now_nanoseconds() - before < 1000000000U);
    PP_CHECK(strstr(message, "line 2") != NULL);
    PP_CHECK(strstr(message, "input: x") != NULL);
    PP_CHECK(strstr(message, "input: b") != NULL);
    pp_input_log_destroy(&log);
}

static void log_times_out_and_cancels(void) {
    static pp_input_log_t log;
    PP_CHECK(pp_input_log_init(&log));
    const char *const lines[] = {"input: a", "input: b"};
    pp_input_log_add(&log, "input: a");
    char message[256] = "";
    const uint64_t before = pp_input_now_nanoseconds();
    PP_CHECK(pp_input_log_wait(&log, 0U, lines, 2U, 120U, never, NULL, NULL, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_TIMEOUT);
    PP_CHECK(pp_input_now_nanoseconds() - before >= 100000000U);
    PP_CHECK(strstr(message, "input: b") != NULL);
    PP_CHECK(strstr(message, "1 of 2") != NULL);
    PP_CHECK(pp_input_log_wait(&log, 0U, lines, 2U, 5000U, always, NULL, NULL, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_CANCELLED);
    PP_CHECK(strstr(message, "input: b") != NULL);
    // A line that arrives is found even where the program has ended, as long as it is there.
    PP_CHECK(pp_input_log_wait(&log, 0U, lines, 1U, 5000U, always, NULL, NULL, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_OK);
    pp_input_log_destroy(&log);
}

// What the idle callback of a wait was given.
typedef struct idle_calls_t {
    unsigned count;
    long nanoseconds;
} idle_calls_t;

static void note_idle(void *context, long nanoseconds) {
    idle_calls_t *calls = context;
    calls->count++;
    calls->nanoseconds = nanoseconds;
    const struct timespec pause = {0, nanoseconds};
    (void)nanosleep(&pause, NULL);
}

// A wait with an idle callback hands it the time between two looks at the log, 10 ms each, as the
// harness's child runs its main loop there, and still finds the lines and keeps its timeout.
static void log_wait_hands_time_to_idle(void) {
    static pp_input_log_t log;
    PP_CHECK(pp_input_log_init(&log));
    const char *const lines[] = {"input: a", "input: b"};
    feeder_t feeder = {&log, lines, 2U, 30U};
    pthread_t thread;
    char message[256] = "";
    idle_calls_t calls = {0U, 0L};
    PP_CHECK_EQUAL(pthread_create(&thread, NULL, feed, &feeder), 0);
    PP_CHECK(pp_input_log_wait(&log, 0U, lines, 2U, 5000U, NULL, note_idle, &calls, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_OK);
    (void)pthread_join(thread, NULL);
    PP_CHECK(calls.count > 0U);
    PP_CHECK_EQUAL(calls.nanoseconds, 10000000L);
    const char *const more[] = {"input: c"};
    const uint64_t before = pp_input_now_nanoseconds();
    PP_CHECK(pp_input_log_wait(&log, 2U, more, 1U, 100U, never, note_idle, &calls, NULL, message,
                               sizeof message) == PP_INPUT_WAIT_TIMEOUT);
    PP_CHECK(pp_input_now_nanoseconds() - before >= 100000000U);
    pp_input_log_destroy(&log);
}

static void log_keeps_what_it_can(void) {
    static pp_input_log_t log;
    PP_CHECK(pp_input_log_init(&log));
    for (size_t index = 0U; index < PP_INPUT_LOG_LINES + 3U; index++) {
        pp_input_log_add(&log, "input: line");
    }
    PP_CHECK_EQUAL(pp_input_log_count(&log), (size_t)PP_INPUT_LOG_LINES);
    PP_CHECK_EQUAL(pp_input_log_overflow(&log), 3U);
    pp_input_log_destroy(&log);
}

// Says that the program is gone, after its lines arrived: they came between the wait's look at the
// log and the news of the end, as those of a program that ends right after its last line may.
static bool gone_after_its_lines(void *context) {
    pp_input_log_t *log = context;
    pp_input_log_add(log, "input: one");
    pp_input_log_add(log, "input: two");
    return true;
}

static void log_takes_lines_that_came_with_the_end(void) {
    static const char *const lines[] = {"input: one", "input: two"};
    pp_input_log_t *log = calloc(1U, sizeof *log);
    PP_CHECK(log != NULL && pp_input_log_init(log));
    char message[256] = "";
    PP_CHECK_EQUAL(pp_input_log_wait(log, 0U, lines, 2U, 5000U, gone_after_its_lines, NULL, log,
                                     NULL, message, sizeof message),
                   PP_INPUT_WAIT_OK);
    pp_input_log_destroy(log);
    free(log);
}

// --- The script of closing.exe -------------------------------------------------------------

// Alt+F4: Left Alt goes down, F4 goes down and up, and Left Alt goes up, and the program then says
// what it did.
static void close_is_well_formed(void) {
    static const uint32_t k_usages[] = {0xe2U, 0x3dU, 0x3dU, 0xe2U};
    static const uint32_t k_states[] = {1U, 1U, 0U, 0U};
    static const char *const k_lines[] = {
        "input: asked to close",
        "input: the save is written",
        "input: the registry value is written",
    };
    PP_CHECK_EQUAL(pp_input_close_count(), 1U);
    PP_CHECK(pp_input_close_step(1U) == NULL);
    const pp_input_step_t *step = pp_input_close_step(0U);
    PP_CHECK(step->name != NULL && step->name[0] != '\0');
    PP_CHECK_EQUAL(step->kind, PP_INPUT_STEP_DEVICE);
    PP_CHECK_EQUAL(pp_input_step_event_count(step), 4U);
    for (size_t event = 0U; event < 4U; event++) {
        check_event(&step->events[event]);
        check_key(&step->events[event], k_usages[event], k_states[event]);
    }
    PP_CHECK_EQUAL(pp_input_step_line_count(step), 3U);
    for (size_t line = 0U; line < 3U; line++) {
        PP_CHECK_TEXT(step->lines[line], k_lines[line]);
        PP_CHECK(strlen(step->lines[line]) < PP_INPUT_LOG_LINE_SIZE);
    }
}

static void close_matches_expected_output(void) {
    expect_file("closing.txt", pp_input_close_step, false);
}

// The cases of closing.exe play the script into a window on a display, and their timeout is above
// the time that the script has and above the 120 seconds after which the program gives up.
static void close_cases_match_script(void) {
    static const char *const k_names[] = {"closing.json", "x86_closing.json"};
    for (size_t index = 0U; index < sizeof k_names / sizeof k_names[0]; index++) {
        char path[1024];
        (void)snprintf(path, sizeof path, "%s/tests/runtime/cases/%s", PP_REPOSITORY_ROOT,
                       k_names[index]);
        pp_case_t test;
        char error[256] = "";
        PP_CHECK(pp_case_read(path, &test, error, sizeof error));
        PP_CHECK(test.input == PP_CASE_INPUT_CLOSE);
        PP_CHECK(test.has_display);
        PP_CHECK_EQUAL(test.argument_count, 0U);
        PP_CHECK(test.timeout_seconds > PP_INPUT_SEQUENCE_SECONDS + PP_INPUT_CLOSE_STEP_SECONDS);
        PP_CHECK(test.timeout_seconds > 120U);
        pp_case_free(&test);
    }
}

// --- The scripts of the check program ------------------------------------------------------

#define CHECK_LIT_PREFIX "input: lit "

// The keys that close the program: Left Alt goes down, F4 goes down and up, and Left Alt goes up,
// and no line follows.
static void check_alt_and_f4(const pp_input_step_t *step) {
    static const uint32_t k_usages[] = {0xe2U, 0x3dU, 0x3dU, 0xe2U};
    static const uint32_t k_states[] = {1U, 1U, 0U, 0U};
    PP_CHECK_EQUAL(step->kind, PP_INPUT_STEP_DEVICE);
    PP_CHECK_EQUAL(pp_input_step_event_count(step), 4U);
    for (size_t event = 0U; event < 4U; event++) {
        check_key(&step->events[event], k_usages[event], k_states[event]);
    }
    PP_CHECK_EQUAL(pp_input_step_line_count(step), 0U);
}

// A step of the lit script changes one thing: one event, and one line that names all that is lit
// then, or two for what goes dark by itself. The program that ships gets a few events and then
// Alt+F4, or Alt+F4 alone.
static void gamecheck_is_well_formed(void) {
    const pp_input_step_t *step = NULL;
    for (size_t index = 0U; (step = pp_input_gamecheck_step(index)) != NULL; index++) {
        PP_CHECK(step->name != NULL && step->name[0] != '\0');
        PP_CHECK_EQUAL(pp_input_step_event_count(step), 1U);
        check_event(&step->events[0]);
        PP_CHECK_EQUAL(step->kind, step->events[0].kind == PP_INPUT_GAMEPAD ? PP_INPUT_STEP_PAD
                                                                            : PP_INPUT_STEP_DEVICE);
        const size_t lines = pp_input_step_line_count(step);
        PP_CHECK(lines == 1U || lines == 2U);
        for (size_t line = 0U; line < lines; line++) {
            PP_CHECK(strncmp(step->lines[line], CHECK_LIT_PREFIX, sizeof CHECK_LIT_PREFIX - 1U) ==
                     0);
            PP_CHECK(strlen(step->lines[line]) < PP_INPUT_LOG_LINE_SIZE);
        }
    }
    PP_CHECK(pp_input_gamecheck_step(pp_input_gamecheck_count()) == NULL);

    PP_CHECK_EQUAL(pp_input_quit_count(), 1U);
    check_alt_and_f4(pp_input_quit_step(0U));
    PP_CHECK(pp_input_quit_step(1U) == NULL);
    const size_t count = pp_input_product_count();
    PP_CHECK_EQUAL(count, 4U);
    for (size_t index = 0U; index + 1U < count; index++) {
        const pp_input_step_t *before = pp_input_product_step(index);
        for (size_t event = 0U; event < pp_input_step_event_count(before); event++) {
            check_event(&before->events[event]);
        }
        PP_CHECK(pp_input_step_line_count(before) >= 1U);
    }
    check_alt_and_f4(pp_input_product_step(count - 1U));
    PP_CHECK(pp_input_product_step(count) == NULL);
}

// The four steps from this one on: Alt goes down, Enter goes down and up while it is held, and Alt
// goes up.
static void check_alt_and_enter(size_t first) {
    static const uint32_t k_usages[4] = {0xe2U, 0x28U, 0x28U, 0xe2U};
    static const uint32_t k_states[4] = {1U, 1U, 0U, 0U};
    static const char *const k_lines[4] = {
        CHECK_LIT_PREFIX "key 038",
        CHECK_LIT_PREFIX "key 01C, key 038",
        CHECK_LIT_PREFIX "key 038",
        CHECK_LIT_PREFIX "nothing",
    };
    for (size_t at = 0U; at < 4U; at++) {
        const pp_input_step_t *step = pp_input_gamecheck_step(first + at);
        PP_CHECK(step != NULL);
        if (step == NULL) {
            return;
        }
        check_key(&step->events[0], k_usages[at], k_states[at]);
        PP_CHECK_TEXT(step->lines[0], k_lines[at]);
    }
}

// Each place of a key in the picture goes down once, alone, and up again, and its number is its
// own. After the last of them comes Enter with Alt held.
static void gamecheck_presses_every_key(void) {
    uint32_t usages[KEY_COUNT];
    const char *numbers[KEY_COUNT];
    size_t keys = 0U;
    size_t combined = 0U;
    const pp_input_step_t *step = NULL;
    for (size_t index = 0U; (step = pp_input_gamecheck_step(index)) != NULL; index++) {
        if (step->events[0].kind != PP_INPUT_KEY) {
            continue;
        }
        if (keys == KEY_COUNT) {
            check_alt_and_enter(index);
            combined++;
            index += 3U;
            continue;
        }
        const pp_input_step_t *up = pp_input_gamecheck_step(++index);
        PP_CHECK(up != NULL && keys < KEY_COUNT);
        if (up == NULL || keys >= KEY_COUNT) {
            return;
        }
        check_key(&up->events[0], step->events[0].code, 0U);
        PP_CHECK_EQUAL(step->events[0].state, 1U);
        PP_CHECK_TEXT(up->lines[0], CHECK_LIT_PREFIX "nothing");
        static const char k_key[] = CHECK_LIT_PREFIX "key ";
        PP_CHECK(strncmp(step->lines[0], k_key, sizeof k_key - 1U) == 0);
        numbers[keys] = step->lines[0];
        usages[keys] = step->events[0].code;
        for (size_t before = 0U; before < keys; before++) {
            PP_CHECK(usages[before] != usages[keys]);
            PP_CHECK(strcmp(numbers[before], numbers[keys]) != 0);
        }
        keys++;
    }
    PP_CHECK_EQUAL(keys, KEY_COUNT);
    PP_CHECK_EQUAL(combined, 1U);
}

// The expected output of the lit case holds, among the lines of the program itself, the "input: "
// lines of the script, and ends with the result. The planted case rests on its fourth line.
static void gamecheck_matches_expected_output(void) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/gamecheck_input.txt",
                   PP_REPOSITORY_ROOT);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    size_t index = 0U;
    size_t at = 0U;
    size_t number = 0U;
    bool ready = false;
    char line[512];
    char last[512] = "";
    while (fgets(line, sizeof line, file) != NULL) {
        number++;
        (void)snprintf(last, sizeof last, "%s", line);
        if (number == 4U) {
            PP_CHECK_TEXT(line, "= " CHECK_LIT_PREFIX "key 001\n");
        }
        if (strncmp(line, "= input: ", 9U) != 0) {
            continue;
        }
        char want[512] = "= " PP_INPUT_READY_LINE "\n";
        if (ready) {
            const pp_input_step_t *step = pp_input_gamecheck_step(index);
            PP_CHECK(step != NULL);
            if (step == NULL) {
                break;
            }
            (void)snprintf(want, sizeof want, "= %s\n", step->lines[at]);
            at++;
            if (at == pp_input_step_line_count(step)) {
                index++;
                at = 0U;
            }
        }
        ready = true;
        PP_CHECK_TEXT(line, want);
    }
    PP_CHECK_EQUAL(index, pp_input_gamecheck_count());
    PP_CHECK_TEXT(last, "= result: pass\n");
    (void)fclose(file);
}

// The expected output of a case of the program that ships holds the lines that the child waits for
// before the first step, those of the steps, and the line of the sums.
static void expect_program_file(const char *name, script_t script) {
    char path[1024];
    (void)snprintf(path, sizeof path, "%s/tests/runtime/expected/%s", PP_REPOSITORY_ROOT, name);
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    if (file == NULL) {
        return;
    }
    char line[512];
    char want[512];
    for (size_t at = 0U; at < PP_INPUT_CHECK_READY_LINES; at++) {
        (void)snprintf(want, sizeof want, "= %s\n", pp_input_check_ready[at]);
        PP_CHECK(fgets(line, sizeof line, file) != NULL);
        PP_CHECK_TEXT(line, want);
    }
    const pp_input_step_t *step = NULL;
    for (size_t index = 0U; (step = script(index)) != NULL; index++) {
        for (size_t at = 0U; at < pp_input_step_line_count(step); at++) {
            (void)snprintf(want, sizeof want, "= %s\n", step->lines[at]);
            PP_CHECK(fgets(line, sizeof line, file) != NULL);
            PP_CHECK_TEXT(line, want);
        }
    }
    PP_CHECK(fgets(line, sizeof line, file) != NULL);
    PP_CHECK(strncmp(line, "~ " PP_INPUT_CHECK_SUMS, sizeof PP_INPUT_CHECK_SUMS + 1U) == 0);
    PP_CHECK(fgets(line, sizeof line, file) == NULL);
    (void)fclose(file);
}

static void product_matches_expected_output(void) {
    expect_program_file("gamecheck_product.txt", pp_input_product_step);
    expect_program_file("gamecheck_quit_only.txt", pp_input_quit_step);
}

// The cases of the check program that the child plays into: each has a display, and more time than
// its script may take.
static void gamecheck_cases_match_script(void) {
    static const struct {
        const char *path;
        const char *program;
        pp_case_input_t input;
        pp_case_audio_t audio;
    } k_cases[] = {
        {
            "cases/gamecheck_input.json",
            "gamecheck_test.exe",
            PP_CASE_INPUT_GAMECHECK,
            PP_CASE_AUDIO_NONE,
        },
        {
            "planted/gamecheck_wrong_line.json",
            "gamecheck_test.exe",
            PP_CASE_INPUT_GAMECHECK,
            PP_CASE_AUDIO_NONE,
        },
        {
            "cases/gamecheck_product.json",
            "gamecheck.exe",
            PP_CASE_INPUT_GAMECHECK_PRODUCT,
            PP_CASE_AUDIO_UNCHECKED,
        },
        {
            "cases/gamecheck_quit_only.json",
            "gamecheck.exe",
            PP_CASE_INPUT_GAMECHECK_QUIT,
            PP_CASE_AUDIO_UNCHECKED,
        },
    };
    for (size_t index = 0U; index < sizeof k_cases / sizeof k_cases[0]; index++) {
        char path[1024];
        (void)snprintf(path, sizeof path, "%s/tests/runtime/%s", PP_REPOSITORY_ROOT,
                       k_cases[index].path);
        pp_case_t test;
        char error[256] = "";
        PP_CHECK(pp_case_read(path, &test, error, sizeof error));
        PP_CHECK_TEXT(test.program, k_cases[index].program);
        PP_CHECK_EQUAL(test.input, k_cases[index].input);
        PP_CHECK_EQUAL(test.audio, k_cases[index].audio);
        PP_CHECK(test.has_display);
        PP_CHECK_EQUAL(test.display.width * test.display.scale, PP_INPUT_SCRIPT_WIDTH);
        PP_CHECK_EQUAL(test.display.height * test.display.scale, PP_INPUT_SCRIPT_HEIGHT);
        PP_CHECK(test.timeout_seconds >
                 PP_INPUT_GAMECHECK_SEQUENCE_SECONDS + PP_INPUT_STEP_SECONDS);
        pp_case_free(&test);
    }
}

static void latency_summary(void) {
    pp_input_latency_t latency = {.count = 0U};
    char text[256];
    pp_input_latency_summary(&latency, "pads", text, sizeof text);
    PP_CHECK_TEXT(text, "pads: no steps");
    PP_CHECK_EQUAL(pp_input_latency_percentile(&latency, 50U), 0U);
    // 1 to 100 ms, added in an order that is not sorted.
    for (uint64_t value = 100U; value >= 1U; value--) {
        pp_input_latency_add(&latency, (value % 2U == 0U ? value : 101U - value) * 1000000U);
    }
    PP_CHECK_EQUAL(latency.count, 100U);
    // Odd values were replaced by 101 - value, which is even for odd value, so the samples are
    // the even numbers 2 to 100 twice over; check the percentiles by rank instead of by value.
    PP_CHECK_EQUAL(pp_input_latency_percentile(&latency, 100U), 100000000U);
    PP_CHECK(pp_input_latency_percentile(&latency, 50U) <=
             pp_input_latency_percentile(&latency, 95U));
    PP_CHECK(pp_input_latency_percentile(&latency, 95U) <= 100000000U);

    pp_input_latency_t exact = {.count = 0U};
    for (uint64_t value = 1U; value <= 20U; value++) {
        pp_input_latency_add(&exact, (21U - value) * 1000000U);
    }
    // The nearest rank of 20 samples: the 10th is 10 ms, the 19th is 19 ms.
    PP_CHECK_EQUAL(pp_input_latency_percentile(&exact, 50U), 10000000U);
    PP_CHECK_EQUAL(pp_input_latency_percentile(&exact, 95U), 19000000U);
    PP_CHECK_EQUAL(pp_input_latency_percentile(&exact, 100U), 20000000U);
    pp_input_latency_summary(&exact, "keys", text, sizeof text);
    PP_CHECK_TEXT(text, "keys: 20 steps, median 10.0 ms, 95th percentile 19.0 ms, maximum 20.0 ms");
    // The samples stay in the order they were added in.
    PP_CHECK_EQUAL(exact.samples[0], 20000000U);
    // Samples past the capacity are not kept.
    for (size_t count = 0U; count < PP_INPUT_LATENCY_SAMPLES + 5U; count++) {
        pp_input_latency_add(&exact, 1U);
    }
    PP_CHECK_EQUAL(exact.count, (size_t)PP_INPUT_LATENCY_SAMPLES);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"script_is_well_formed", script_is_well_formed},
        {"pads_follow_the_program", pads_follow_the_program},
        {"lines_match_expected_output", lines_match_expected_output},
        {"text_is_well_formed", text_is_well_formed},
        {"loss_drops_the_releases", loss_drops_the_releases},
        {"loss_needs_a_full_queue", loss_needs_a_full_queue},
        {"smoke_is_well_formed", smoke_is_well_formed},
        {"smoke_follows_the_program", smoke_follows_the_program},
        {"smoke_matches_expected_output", smoke_matches_expected_output},
        {"smoke_case_matches_script", smoke_case_matches_script},
        {"gaming_is_well_formed", gaming_is_well_formed},
        {"gaming_follows_the_program", gaming_follows_the_program},
        {"gaming_matches_expected_output", gaming_matches_expected_output},
        {"direct_is_well_formed", direct_is_well_formed},
        {"direct_follows_the_program", direct_follows_the_program},
        {"joysticks_follow_the_program", joysticks_follow_the_program},
        {"direct_matches_expected_output", direct_matches_expected_output},
        {"window_is_well_formed", window_is_well_formed},
        {"window_follows_the_picture", window_follows_the_picture},
        {"window_cases_match_script", window_cases_match_script},
        {"screen_sizes_is_well_formed", screen_sizes_is_well_formed},
        {"screen_sizes_follows_the_picture", screen_sizes_follows_the_picture},
        {"screen_sizes_cases_match_script", screen_sizes_cases_match_script},
        {"drain_follows_the_program", drain_follows_the_program},
        {"drain_matches_expected_output", drain_matches_expected_output},
        {"drain_case_matches_script", drain_case_matches_script},
        {"drain_moves_stay_on_the_monitor", drain_moves_stay_on_the_monitor},
        {"log_waits_for_lines", log_waits_for_lines},
        {"log_names_a_wrong_line", log_names_a_wrong_line},
        {"log_times_out_and_cancels", log_times_out_and_cancels},
        {"log_wait_hands_time_to_idle", log_wait_hands_time_to_idle},
        {"log_keeps_what_it_can", log_keeps_what_it_can},
        {"log_takes_lines_that_came_with_the_end", log_takes_lines_that_came_with_the_end},
        {"close_is_well_formed", close_is_well_formed},
        {"close_matches_expected_output", close_matches_expected_output},
        {"close_cases_match_script", close_cases_match_script},
        {"gamecheck_is_well_formed", gamecheck_is_well_formed},
        {"gamecheck_presses_every_key", gamecheck_presses_every_key},
        {"gamecheck_matches_expected_output", gamecheck_matches_expected_output},
        {"product_matches_expected_output", product_matches_expected_output},
        {"gamecheck_cases_match_script", gamecheck_cases_match_script},
        {"latency_summary", latency_summary},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}

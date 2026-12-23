// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.1.3, S6.1.4, S6.0.1, S8.1.4: the scripted input of the cases "input", "input_text", "smoke"
// and "kill_in_input_drain" (harness/input_script.c) is well formed, follows the rules of the
// host's input queue and the program's format, and equals the expected output of the case; the
// log and the summary of the delays that the child uses work.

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
    PP_CHECK(test.has_display == (input != PP_CASE_INPUT_PADS));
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
    PP_CHECK(seconds > (unsigned long)PP_INPUT_SEQUENCE_SECONDS + PP_INPUT_STEP_SECONDS);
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
        {"window_is_well_formed", window_is_well_formed},
        {"window_follows_the_picture", window_follows_the_picture},
        {"window_cases_match_script", window_cases_match_script},
        {"drain_follows_the_program", drain_follows_the_program},
        {"drain_matches_expected_output", drain_matches_expected_output},
        {"drain_case_matches_script", drain_case_matches_script},
        {"drain_moves_stay_on_the_monitor", drain_moves_stay_on_the_monitor},
        {"log_waits_for_lines", log_waits_for_lines},
        {"log_names_a_wrong_line", log_names_a_wrong_line},
        {"log_times_out_and_cancels", log_times_out_and_cancels},
        {"log_wait_hands_time_to_idle", log_wait_hands_time_to_idle},
        {"log_keeps_what_it_can", log_keeps_what_it_can},
        {"latency_summary", latency_summary},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "tracker.h"

#include <stdio.h>
#include <string.h>

#include "beep.h"

// The scan codes of Alt, on both sides, and of F4. The app's Quit sends Alt and F4 as real keys, so
// these light up but never count.
#define SCAN_LEFT_ALT 0x38U
#define SCAN_RIGHT_ALT (KEY_EXTENDED | 0x38U)
#define SCAN_F4 0x3eU

// How far a stick has to leave its middle, and how far a trigger has to be pulled, to count as
// used. A gamepad at rest may report small values. These are about what XInput's header suggests.
// The picture shows every value as it is.
#define STICK_PUSHED 8000
#define TRIGGER_PULLED 30
#define STICK_END 32767.0F
#define TRIGGER_END 255.0F
// The bits that the two triggers get beside those of the buttons.
#define LEFT_TRIGGER_BIT 0x10000U
#define RIGHT_TRIGGER_BIT 0x20000U

// How many counts of raw motion take the ball to the edge of its room.
#define MOTION_END 40.0F

// The sound counts as running while its position grew within this time.
#define SOUND_MOVING_MS 100U

// The longest line.
#define LINE_MAX_BYTES 192U

// The place of the ball of the mouse among the moments, after the four ways of the wheel.
#define MOMENT_MOTION 4U

// The part of each button of XInput, by its bit.
static const struct {
    uint16_t bit;
    unsigned part;
} pad_buttons[] = {
    {0x0001U, PART_PAD_UP},         {0x0002U, PART_PAD_DOWN},    {0x0004U, PART_PAD_LEFT},
    {0x0008U, PART_PAD_RIGHT},      {0x0010U, PART_PAD_MENU},    {0x0020U, PART_PAD_VIEW},
    {0x0040U, PART_LEFT_STICK},     {0x0080U, PART_RIGHT_STICK}, {0x0100U, PART_LEFT_SHOULDER},
    {0x0200U, PART_RIGHT_SHOULDER}, {0x1000U, PART_PAD_A},       {0x2000U, PART_PAD_B},
    {0x4000U, PART_PAD_X},          {0x8000U, PART_PAD_Y},
};

#define PAD_BUTTONS (sizeof pad_buttons / sizeof pad_buttons[0])

static const char *const arrival_lines[ARRIVAL_COUNT] = {
    [ARRIVAL_PICTURE] = "picture",
    [ARRIVAL_SOUND_PLAYED] = "sound played",
    [ARRIVAL_SOUND_FAILED] = "sound failed",
    [ARRIVAL_SOUND_STILL] = "sound does not move on",
    [ARRIVAL_PAD_CONNECTED] = "pad connected",
    [ARRIVAL_PAD_PRESSED] = "pad pressed",
    [ARRIVAL_KEY] = "key",
    [ARRIVAL_POINTER] = "mouse pointer",
    [ARRIVAL_MOTION] = "mouse motion",
    [ARRIVAL_BUTTON] = "mouse button",
    [ARRIVAL_WHEEL] = "mouse wheel",
};

static void say_once(struct tracker *tracker, enum arrival arrival) {
    if (!tracker->said[arrival]) {
        tracker->said[arrival] = true;
        tracker->say(tracker->context, arrival_lines[arrival]);
    }
}

// A part that is held is used from then on too.
static void set_held(struct tracker *tracker, unsigned part, bool held) {
    if (held) {
        tracker->scene.marks[part] |= MARK_HELD | MARK_USED;
    } else {
        tracker->scene.marks[part] &= (uint8_t)~MARK_HELD;
    }
}

static float clamped(float value) {
    if (value > 1.0F) {
        return 1.0F;
    }
    return value < -1.0F ? -1.0F : value;
}

// ---- The sums -------------------------------------------------------------------------------

// The frames a second of the frame time below which this share of all frames stayed, in hundredths.
static unsigned rate_at(const struct tracker *tracker, unsigned share) {
    const uint64_t wanted = ((tracker->frame_count * share) + 99U) / 100U;
    uint64_t counted = 0U;
    for (unsigned step = 0U; step < TRACKER_FRAME_STEPS && wanted > 0U; step++) {
        counted += tracker->frame_steps[step];
        if (counted >= wanted) {
            // The middle of the step, in microseconds.
            const unsigned time = (step * 100U) + 50U;
            return (1000000U + (time / 2U)) / time;
        }
    }
    return 0U;
}

static unsigned count_keys(const struct tracker *tracker) {
    unsigned keys = 0U;
    for (unsigned scan = 0U; scan < TRACKER_SCAN_CODES; scan++) {
        keys += tracker->keys_counted[scan] ? 1U : 0U;
    }
    return keys;
}

// Numbers alone: no line names a key, a text or a gamepad (C-0008 section 7).
static void say_sums(struct tracker *tracker) {
    char line[LINE_MAX_BYTES];
    (void)snprintf(line, sizeof line,
                   "sums: pads %u, pad buttons %u, keys %u, mouse buttons %u, wheel ways %u, "
                   "frames per second %u, 1 percent low %u",
                   (unsigned)__builtin_popcount(tracker->slots_used),
                   (unsigned)__builtin_popcount(tracker->pad_buttons_used), count_keys(tracker),
                   (unsigned)__builtin_popcount(tracker->buttons_used),
                   (unsigned)__builtin_popcount(tracker->wheel_ways_used), rate_at(tracker, 50U),
                   rate_at(tracker, 99U));
    tracker->say(tracker->context, line);
}

// ---- The keys -------------------------------------------------------------------------------

// The scan code of a key message, with KEY_EXTENDED for the second set.
static unsigned scan_of(LPARAM lparam) {
    const uint64_t bits = (uint64_t)lparam;
    const unsigned scan = (unsigned)((bits >> 16U) & 0xffU);
    return ((bits >> 24U) & 1U) != 0U ? scan | KEY_EXTENDED : scan;
}

static bool is_key_of_quit(unsigned scan) {
    return (scan == SCAN_LEFT_ALT || scan == SCAN_RIGHT_ALT || scan == SCAN_F4) != 0;
}

static void press_key(struct tracker *tracker, unsigned scan) {
    const unsigned part = layout_part_of_key(scan);
    if (part == PART_OTHER_KEY && !tracker->keys_down[scan]) {
        tracker->other_keys_down++;
    }
    tracker->keys_down[scan] = true;
    set_held(tracker, part, true);
    if (!is_key_of_quit(scan)) {
        tracker->keys_counted[scan] = true;
        say_once(tracker, ARRIVAL_KEY);
    }
}

static void release_key(struct tracker *tracker, unsigned scan) {
    if (!tracker->keys_down[scan]) {
        return;
    }
    const unsigned part = layout_part_of_key(scan);
    tracker->keys_down[scan] = false;
    if (part == PART_OTHER_KEY) {
        tracker->other_keys_down--;
    }
    set_held(tracker, part, (part == PART_OTHER_KEY && tracker->other_keys_down > 0U) != 0);
}

// ---- The mouse ------------------------------------------------------------------------------

// The coordinates of a mouse message, as signed numbers.
static int x_of(LPARAM lparam) { return (int16_t)(uint16_t)((uint64_t)lparam & 0xffffU); }

static int y_of(LPARAM lparam) { return (int16_t)(uint16_t)(((uint64_t)lparam >> 16U) & 0xffffU); }

static void place_pointer(struct tracker *tracker, LPARAM lparam) {
    tracker->scene.pointer_x = (float)x_of(lparam);
    tracker->scene.pointer_y = (float)y_of(lparam);
}

// Windows sends a move to a new window under the pointer. So a move counts only once the pointer
// has been at another place than where it was when the window became ready, or, when that is not
// known, than where the first move put it.
static void move_pointer(struct tracker *tracker, LPARAM lparam) {
    if (!tracker->ready) {
        return;
    }
    if (!tracker->has_start) {
        tracker->has_start = true;
        tracker->start_x = x_of(lparam);
        tracker->start_y = y_of(lparam);
    }
    const bool at_start =
        (x_of(lparam) == tracker->start_x && y_of(lparam) == tracker->start_y) != 0;
    if (!tracker->pointer_left_start && at_start) {
        return;
    }
    tracker->pointer_left_start = true;
    tracker->scene.has_pointer = true;
    place_pointer(tracker, lparam);
    say_once(tracker, ARRIVAL_POINTER);
}

static void use_button(struct tracker *tracker, unsigned part, bool down, LPARAM lparam) {
    const unsigned bit = 1U << (part - PART_MOUSE_LEFT);
    if (down) {
        tracker->buttons_down |= bit;
        tracker->buttons_used |= bit;
        tracker->scene.has_pointer = true;
        say_once(tracker, ARRIVAL_BUTTON);
    } else {
        tracker->buttons_down &= ~bit;
    }
    place_pointer(tracker, lparam);
    tracker->scene.pointer_held = tracker->buttons_down != 0U;
    set_held(tracker, part, down);
}

// The first side button is the one that goes back, the second the one that goes forward.
static unsigned side_button_of(WPARAM wparam) {
    return HIWORD(wparam) == XBUTTON1 ? PART_MOUSE_BACK : PART_MOUSE_FORWARD;
}

static void use_mouse_button(struct tracker *tracker, UINT message, WPARAM wparam, LPARAM lparam) {
    switch (message) {
    case WM_LBUTTONDOWN:
    case WM_LBUTTONUP:
        use_button(tracker, PART_MOUSE_LEFT, message == WM_LBUTTONDOWN, lparam);
        break;
    case WM_RBUTTONDOWN:
    case WM_RBUTTONUP:
        use_button(tracker, PART_MOUSE_RIGHT, message == WM_RBUTTONDOWN, lparam);
        break;
    case WM_MBUTTONDOWN:
    case WM_MBUTTONUP:
        use_button(tracker, PART_MOUSE_MIDDLE, message == WM_MBUTTONDOWN, lparam);
        break;
    default:
        use_button(tracker, side_button_of(wparam), message == WM_XBUTTONDOWN, lparam);
        break;
    }
}

static void light_for_a_moment(struct tracker *tracker, uint64_t now_ms, unsigned moment,
                               unsigned part) {
    tracker->moment_ends[moment] = now_ms + TRACKER_MOMENT_MS;
    set_held(tracker, part, true);
}

// Up or to the right for a positive delta, as Windows has it. Any delta counts as a notch.
static void turn_wheel(struct tracker *tracker, uint64_t now_ms, UINT message, WPARAM wparam) {
    const int delta = (int16_t)HIWORD(wparam);
    if (delta == 0) {
        return;
    }
    unsigned part = delta > 0 ? PART_WHEEL_UP : PART_WHEEL_DOWN;
    if (message == WM_MOUSEHWHEEL) {
        part = delta > 0 ? PART_WHEEL_RIGHT : PART_WHEEL_LEFT;
    }
    tracker->wheel_ways_used |= 1U << (part - PART_WHEEL_UP);
    light_for_a_moment(tracker, now_ms, part - PART_WHEEL_UP, part);
    say_once(tracker, ARRIVAL_WHEEL);
}

void tracker_motion(struct tracker *tracker, uint64_t now_ms, long dx, long dy) {
    if (dx == 0 && dy == 0) {
        return;
    }
    tracker->scene.motion = (struct push){
        .x = clamped((float)dx / MOTION_END),
        .y = clamped((float)-dy / MOTION_END),
    };
    light_for_a_moment(tracker, now_ms, MOMENT_MOTION, PART_MOTION);
    say_once(tracker, ARRIVAL_MOTION);
}

// ---- The gamepads ---------------------------------------------------------------------------

// The buttons and triggers of a reading, a bit for each.
static uint32_t buttons_of(const struct pad_reading *reading) {
    uint32_t bits = 0U;
    for (size_t at = 0U; at < PAD_BUTTONS; at++) {
        bits |= (uint32_t)reading->buttons & pad_buttons[at].bit;
    }
    if (reading->left_trigger > TRIGGER_PULLED) {
        bits |= LEFT_TRIGGER_BIT;
    }
    if (reading->right_trigger > TRIGGER_PULLED) {
        bits |= RIGHT_TRIGGER_BIT;
    }
    return bits;
}

static bool is_pushed(int x, int y) {
    return (x > STICK_PUSHED || x < -STICK_PUSHED || y > STICK_PUSHED || y < -STICK_PUSHED) != 0;
}

// Whether anything of a gamepad is pressed, pulled or pushed.
static bool is_in_use(const struct pad_reading *reading) {
    return (buttons_of(reading) != 0U || is_pushed(reading->left_x, reading->left_y) ||
            is_pushed(reading->right_x, reading->right_y)) != 0;
}

static bool differ(const struct pad_reading *one, const struct pad_reading *other) {
    return (one->buttons != other->buttons || one->left_trigger != other->left_trigger ||
            one->right_trigger != other->right_trigger || one->left_x != other->left_x ||
            one->left_y != other->left_y || one->right_x != other->right_x ||
            one->right_y != other->right_y) != 0;
}

static void show_stick(struct tracker *tracker, unsigned side, int x, int y) {
    tracker->scene.sticks[side] = (struct push){
        .x = clamped((float)x / STICK_END),
        .y = clamped((float)y / STICK_END),
    };
    if (is_pushed(x, y)) {
        tracker->scene.stick_moved[side] = true;
    }
}

// Lights the lamps of the slots, and draws the gamepad of the slot that was used last. While the
// window is not active, the gamepad is drawn at rest.
static void show_pads(struct tracker *tracker) {
    for (unsigned slot = 0U; slot < TRACKER_SLOTS; slot++) {
        set_held(tracker, PART_FIRST_SLOT + slot, tracker->slots[slot].connected);
    }
    const struct pad_reading rest = {0};
    const struct pad_slot *current = &tracker->slots[tracker->current];
    const struct pad_reading *shown =
        current->connected && !tracker->inactive ? &current->reading : &rest;
    for (size_t at = 0U; at < PAD_BUTTONS; at++) {
        set_held(tracker, pad_buttons[at].part, (shown->buttons & pad_buttons[at].bit) != 0U);
    }
    set_held(tracker, PART_LEFT_TRIGGER, shown->left_trigger > TRIGGER_PULLED);
    set_held(tracker, PART_RIGHT_TRIGGER, shown->right_trigger > TRIGGER_PULLED);
    tracker->scene.triggers[0] = (float)shown->left_trigger / TRIGGER_END;
    tracker->scene.triggers[1] = (float)shown->right_trigger / TRIGGER_END;
    show_stick(tracker, 0U, shown->left_x, shown->left_y);
    show_stick(tracker, 1U, shown->right_x, shown->right_y);
}

// Counts a reading of a connected slot, and takes that slot for the drawing when it was used.
// Nothing counts while the window is not active, but a change of that time counts with the first
// reading after it.
static void count_reading(struct tracker *tracker, unsigned slot, const struct pad_reading *reading,
                          bool changed) {
    struct pad_slot *at = &tracker->slots[slot];
    if (tracker->inactive) {
        at->changed_unseen = (at->changed_unseen || changed) != 0;
        return;
    }
    const bool is_new = (changed || at->changed_unseen) != 0;
    at->changed_unseen = false;
    if (!is_in_use(reading)) {
        return;
    }
    tracker->pad_buttons_used |= buttons_of(reading);
    if (is_new) {
        tracker->current = slot;
    }
    say_once(tracker, ARRIVAL_PAD_PRESSED);
}

// When the drawn slot has no gamepad any more, the first one that has is drawn.
static void leave_empty_slot(struct tracker *tracker) {
    for (unsigned slot = 0U; slot < TRACKER_SLOTS && !tracker->slots[tracker->current].connected;
         slot++) {
        if (tracker->slots[slot].connected) {
            tracker->current = slot;
        }
    }
}

void tracker_pad(struct tracker *tracker, unsigned slot, const struct pad_reading *reading) {
    struct pad_slot *at = &tracker->slots[slot];
    if (reading == NULL) {
        *at = (struct pad_slot){.connected = false};
    } else {
        const bool changed = differ(&at->reading, reading);
        at->connected = true;
        at->reading = *reading;
        tracker->slots_used |= 1U << slot;
        say_once(tracker, ARRIVAL_PAD_CONNECTED);
        count_reading(tracker, slot, reading, changed);
    }
    leave_empty_slot(tracker);
    show_pads(tracker);
}

// ---- The window -----------------------------------------------------------------------------

// Lets go of everything that a key, the mouse or a gamepad holds. A gamepad stays connected.
static void let_go(struct tracker *tracker) {
    memset(tracker->keys_down, 0, sizeof tracker->keys_down);
    tracker->other_keys_down = 0U;
    for (unsigned part = PART_FIRST_KEY; part < KEY_COUNT; part++) {
        set_held(tracker, part, false);
    }
    for (unsigned part = PART_MOUSE_LEFT; part <= PART_MOTION; part++) {
        set_held(tracker, part, false);
    }
    tracker->buttons_down = 0U;
    tracker->scene.pointer_held = false;
    tracker->scene.motion = (struct push){0};
}

static void activate(struct tracker *tracker, bool active) {
    if (active) {
        tracker->inactive = false;
    } else {
        tracker->inactive = true;
        let_go(tracker);
    }
    show_pads(tracker);
}

void tracker_message(struct tracker *tracker, uint64_t now_ms, UINT message, WPARAM wparam,
                     LPARAM lparam) {
    switch (message) {
    case WM_KEYDOWN:
    case WM_SYSKEYDOWN:
        press_key(tracker, scan_of(lparam));
        break;
    case WM_KEYUP:
    case WM_SYSKEYUP:
        release_key(tracker, scan_of(lparam));
        break;
    case WM_MOUSEMOVE:
        move_pointer(tracker, lparam);
        break;
    case WM_LBUTTONDOWN:
    case WM_LBUTTONUP:
    case WM_RBUTTONDOWN:
    case WM_RBUTTONUP:
    case WM_MBUTTONDOWN:
    case WM_MBUTTONUP:
    case WM_XBUTTONDOWN:
    case WM_XBUTTONUP:
        use_mouse_button(tracker, message, wparam, lparam);
        break;
    case WM_MOUSEWHEEL:
    case WM_MOUSEHWHEEL:
        turn_wheel(tracker, now_ms, message, wparam);
        break;
    case WM_ACTIVATE:
        activate(tracker, LOWORD(wparam) != WA_INACTIVE);
        break;
    default:
        break;
    }
}

// ---- The sound and the picture --------------------------------------------------------------

static void light_speakers(struct tracker *tracker, enum beep_side side) {
    set_held(tracker, PART_LEFT_SPEAKER, side == BEEP_LEFT);
    set_held(tracker, PART_RIGHT_SPEAKER, side == BEEP_RIGHT);
}

// A speaker lights by the position that the stream has played, and only while that grows.
void tracker_sound(struct tracker *tracker, uint64_t now_ms, enum sound_state state,
                   uint64_t played_ms) {
    // A step counts for no more than this, so that a program that the phone held still for a while
    // does not take that time for silence.
    const uint64_t since = now_ms - tracker->sound_checked_at;
    tracker->sound_checked_at = now_ms;
    if (state == SOUND_FAILED) {
        say_once(tracker, ARRIVAL_SOUND_FAILED);
        light_speakers(tracker, BEEP_NONE);
        return;
    }
    if (played_ms > tracker->sound_played_ms) {
        tracker->sound_played_ms = played_ms;
        tracker->sound_moved_at = now_ms;
        tracker->sound_still_ms = 0U;
    } else if (state == SOUND_PLAYING) {
        // A stream that is still being opened has no position that could stand.
        tracker->sound_still_ms += since < SOUND_MOVING_MS ? since : SOUND_MOVING_MS;
    }
    const bool moving =
        (tracker->sound_played_ms > 0U && now_ms - tracker->sound_moved_at < SOUND_MOVING_MS) != 0;
    light_speakers(tracker, moving ? beep_side_at(tracker->sound_played_ms) : BEEP_NONE);
    // A whole beep has to be played before the sound counts.
    if (tracker->sound_played_ms >= BEEP_LENGTH_MS) {
        say_once(tracker, ARRIVAL_SOUND_PLAYED);
    }
    if (tracker->sound_still_ms >= TRACKER_STILL_MS) {
        say_once(tracker, ARRIVAL_SOUND_STILL);
    }
}

void tracker_picture(struct tracker *tracker, uint64_t frame_us) {
    say_once(tracker, ARRIVAL_PICTURE);
    if (frame_us == 0U) {
        return;
    }
    const uint64_t step = frame_us / 100U;
    tracker->frame_steps[step < TRACKER_FRAME_STEPS ? step : TRACKER_FRAME_STEPS - 1U]++;
    tracker->frame_count++;
}

// ---- The run --------------------------------------------------------------------------------

void tracker_start(struct tracker *tracker, uint64_t now_ms, tracker_say say, void *context) {
    *tracker = (struct tracker){
        .scene = {.frames = -1},
        .say = say,
        .context = context,
        .sound_checked_at = now_ms,
        .next_sums_at = now_ms + TRACKER_SUMS_MS,
    };
}

void tracker_ready(struct tracker *tracker, bool has_place, int x, int y) {
    tracker->ready = true;
    tracker->has_start = has_place;
    tracker->start_x = x;
    tracker->start_y = y;
}

void tracker_tick(struct tracker *tracker, uint64_t now_ms) {
    for (unsigned moment = 0U; moment < TRACKER_MOMENTS; moment++) {
        const unsigned part = moment == MOMENT_MOTION ? PART_MOTION : PART_WHEEL_UP + moment;
        if ((tracker->scene.marks[part] & MARK_HELD) != 0U &&
            now_ms >= tracker->moment_ends[moment]) {
            set_held(tracker, part, false);
            if (moment == MOMENT_MOTION) {
                tracker->scene.motion = (struct push){0};
            }
        }
    }
    if (now_ms >= tracker->next_sums_at) {
        tracker->next_sums_at = now_ms + TRACKER_SUMS_MS;
        say_sums(tracker);
    }
}

void tracker_end(struct tracker *tracker) { say_sums(tracker); }

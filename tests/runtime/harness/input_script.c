// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "input_script.h"
#include "layer_host.h"

#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

// --- The script ----------------------------------------------------------------------------
//
// Where a line is not plain, the comment says what in the sources makes it so. The sources are the
// Wine fork's dlls/wineios.drv/input.c (the table of keys, the batches, the flush of motion),
// dlls/win32u/input.c and message.c (the tables of the US layout, the mapping of scan codes, what
// is kept of motion, the translation of keys into characters), server/queue.c (the messages that
// the server makes of an input, the order of the raw input and the messages, the clamping of the
// cursor, the merging of queued messages) and tests/win32/programs/input.c (the format of the
// lines, and what it leaves out). Order within a step, as the program reads it: a raw input
// message comes before the message of the same input, because the server queues it first; the
// character of a key comes right after its key-down message, because TranslateMessage posts it
// and posted messages come before hardware messages.

#define EVENT_SIZE ((uint32_t)sizeof(pp_input_event_t))

#define PAD(slot, connected, buttons, left, right, lx, ly, rx, ry)                                 \
    {.struct_size = EVENT_SIZE,                                                                    \
     .kind = PP_INPUT_GAMEPAD,                                                                     \
     .id = (slot),                                                                                 \
     .code = (buttons),                                                                            \
     .state = (connected),                                                                         \
     .x = (lx),                                                                                    \
     .y = (ly),                                                                                    \
     .right_x = (rx),                                                                              \
     .right_y = (ry),                                                                              \
     .left_trigger = (left),                                                                       \
     .right_trigger = (right)}

#define KEY_DOWN(usage)                                                                            \
    {.struct_size = EVENT_SIZE, .kind = PP_INPUT_KEY, .code = (usage), .state = 1U}
#define KEY_UP(usage)                                                                              \
    {.struct_size = EVENT_SIZE, .kind = PP_INPUT_KEY, .code = (usage), .state = 0U}
#define KEY_TAP(usage) KEY_DOWN(usage), KEY_UP(usage)
#define MOVE(dx, dy) {.struct_size = EVENT_SIZE, .kind = PP_INPUT_MOUSE_MOVE, .x = (dx), .y = (dy)}
#define POSITION(x_position, y_position)                                                           \
    {.struct_size = EVENT_SIZE,                                                                    \
     .kind = PP_INPUT_MOUSE_POSITION,                                                              \
     .x = (x_position),                                                                            \
     .y = (y_position)}
// The position of a pixel of the monitor of 1024 x 512: the driver takes (x * 1024) >> 16 and
// (y * 512) >> 16 of the monitor, which these multiples give back exactly.
#define AT(pixel_x, pixel_y) POSITION((pixel_x) * 64, (pixel_y) * 128)
#define BUTTON_DOWN(button)                                                                        \
    {.struct_size = EVENT_SIZE, .kind = PP_INPUT_MOUSE_BUTTON, .code = (button), .state = 1U}
#define BUTTON_UP(button)                                                                          \
    {.struct_size = EVENT_SIZE, .kind = PP_INPUT_MOUSE_BUTTON, .code = (button), .state = 0U}
#define WHEEL(horizontal, vertical)                                                                \
    {.struct_size = EVENT_SIZE, .kind = PP_INPUT_MOUSE_WHEEL, .x = (horizontal), .y = (vertical)}

// The usages of the keys on HID page 7.
enum {
    USAGE_A = 0x04,
    USAGE_B = 0x05,
    USAGE_C = 0x06,
    USAGE_D = 0x07,
    USAGE_E = 0x08,
    USAGE_F = 0x09,
    USAGE_G = 0x0a,
    USAGE_M = 0x10,
    USAGE_Q = 0x14,
    USAGE_Z = 0x1d,
    USAGE_1 = 0x1e,
    USAGE_5 = 0x22,
    USAGE_0 = 0x27,
    USAGE_RETURN = 0x28,
    USAGE_ESCAPE = 0x29,
    USAGE_BACKSPACE = 0x2a,
    USAGE_TAB = 0x2b,
    USAGE_SPACE = 0x2c,
    USAGE_F2 = 0x3b,
    USAGE_F4 = 0x3d,
    USAGE_F5 = 0x3e,
    USAGE_F6 = 0x3f,
    USAGE_F9 = 0x42,
    USAGE_F11 = 0x44,
    USAGE_F12 = 0x45,
    USAGE_HOME = 0x4a,
    USAGE_DELETE = 0x4c,
    USAGE_END = 0x4d,
    USAGE_RIGHT = 0x4f,
    USAGE_LEFT = 0x50,
    USAGE_DOWN = 0x51,
    USAGE_UP = 0x52,
    USAGE_KEYPAD_DIVIDE = 0x54,
    USAGE_KEYPAD_MULTIPLY = 0x55,
    USAGE_KEYPAD_MINUS = 0x56,
    USAGE_KEYPAD_PLUS = 0x57,
    USAGE_KEYPAD_ENTER = 0x58,
    USAGE_KEYPAD_1 = 0x59,
    USAGE_KEYPAD_7 = 0x5f,
    USAGE_KEYPAD_0 = 0x62,
    USAGE_KEYPAD_PERIOD = 0x63,
    USAGE_LEFT_CONTROL = 0xe0,
    USAGE_LEFT_SHIFT = 0xe1,
    USAGE_LEFT_ALT = 0xe2,
    USAGE_RIGHT_CONTROL = 0xe4,
    USAGE_RIGHT_SHIFT = 0xe5,
};

// The lines of a key. The virtual key and the scan code are the program's own format: vk in two
// hex digits, scan in three with the extended bit as 0x100. A modifier's message carries
// VK_SHIFT, VK_CONTROL (win32u turns the left and right virtual keys into these before the
// program sees them), and the scan code of its key; the right shift key is not extended in a
// message or in a raw input, the right control key is.
#define RAW_DOWN(vk, scan) "input: raw key vk=" vk " scan=" scan " down"
#define RAW_UP(vk, scan) "input: raw key vk=" vk " scan=" scan " up"
#define KEY_DOWN_LINE(vk, scan) "input: key down vk=" vk " scan=" scan
#define KEY_UP_LINE(vk, scan) "input: key up vk=" vk " scan=" scan
#define PRESS(vk, scan) RAW_DOWN(vk, scan), KEY_DOWN_LINE(vk, scan)
#define RELEASE(vk, scan) RAW_UP(vk, scan), KEY_UP_LINE(vk, scan)
#define TAP(vk, scan) PRESS(vk, scan), RELEASE(vk, scan)
#define TAP_CHAR(vk, scan, character) PRESS(vk, scan), "input: char " character, RELEASE(vk, scan)

// What a button or a wheel makes: its raw input, then its message.
#define RAW_BUTTONS(flags, data) "input: raw buttons=" flags " data=" data
#define RAW_MOVE(dx, dy) "input: raw move dx=" dx " dy=" dy
#define MOVED(x, y) "input: move x=" x " y=" y
#define BUTTON_LINE(name, state, x, y) "input: button " name " " state " x=" x " y=" y

// The braces of a list of lines. clang-format 22 and 23 lay them out differently inside a macro.
// clang-format off
#define LINES(...) {__VA_ARGS__}
// clang-format on

// A gamepad step: one state in the slot, and the lines that the program's poll makes of it. The
// program prints "connected" for a slot that was not connected, and then the state when it is not
// neutral, and prints the state whenever it differs from the last one; a slot that goes prints
// "gone".
#define PAD_STEP(step_name, slot, buttons, left, right, lx, ly, rx, ry, ...)                       \
    {.name = (step_name),                                                                          \
     .kind = PP_INPUT_STEP_PAD,                                                                    \
     .events = {PAD(slot, 1U, buttons, left, right, lx, ly, rx, ry)},                              \
     .lines = LINES(__VA_ARGS__)}
#define PAD_GONE_STEP(step_name, slot, ...)                                                        \
    {.name = (step_name),                                                                          \
     .kind = PP_INPUT_STEP_PAD,                                                                    \
     .events = {PAD(slot, 0U, 0U, 0U, 0U, 0, 0, 0, 0)},                                            \
     .lines = LINES(__VA_ARGS__)}

static const pp_input_step_t k_script[] = {
    // --- Gamepads. Slot 0 first: every button alone, some together, the triggers, the sticks.
    // The values are XInput's own, so every line is exact; no step repeats the last state of its
    // slot, or the program would print nothing and the wait would end in a timeout.
    PAD_STEP("pad 0 connects", 0, 0x0000, 0, 0, 0, 0, 0, 0, "input: pad 0 connected"),
    PAD_STEP("pad 0 button up", 0, 0x0001, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0001 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button down", 0, 0x0002, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0002 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button left", 0, 0x0004, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0004 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button right", 0, 0x0008, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0008 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button start", 0, 0x0010, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0010 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button back", 0, 0x0020, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0020 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button left-thumb", 0, 0x0040, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0040 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button right-thumb", 0, 0x0080, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0080 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button left-shoulder", 0, 0x0100, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0100 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button right-shoulder", 0, 0x0200, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0200 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button a", 0, 0x1000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=1000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button b", 0, 0x2000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=2000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button x", 0, 0x4000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=4000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 button y", 0, 0x8000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=8000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 buttons a and b", 0, 0x3000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=3000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 buttons up and right", 0, 0x0009, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0009 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 both shoulders", 0, 0x0300, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0300 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 whole d-pad", 0, 0x000f, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=000f lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 every button", 0, 0xf3ff, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=f3ff lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 neutral after buttons", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left trigger 1", 0, 0x0000, 1, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=1 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left trigger 127", 0, 0x0000, 127, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=127 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left trigger 128", 0, 0x0000, 128, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=128 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left trigger 255", 0, 0x0000, 255, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=255 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left trigger 0", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 right trigger 1", 0, 0x0000, 0, 1, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=1 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 right trigger 127", 0, 0x0000, 0, 127, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=127 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 right trigger 128", 0, 0x0000, 0, 128, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=128 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 right trigger 255", 0, 0x0000, 0, 255, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=255 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 right trigger 0", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 both triggers 255", 0, 0x0000, 255, 255, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=255 rt=255 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 triggers 128 and 127", 0, 0x0000, 128, 127, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=128 rt=127 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 neutral after triggers", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick x 1", 0, 0x0000, 0, 0, 1, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=1 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick x -1", 0, 0x0000, 0, 0, -1, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=-1 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick x 32767", 0, 0x0000, 0, 0, 32767, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=32767 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick x -32768", 0, 0x0000, 0, 0, -32768, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=-32768 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick x 0", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick y 1", 0, 0x0000, 0, 0, 0, 1, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=1 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick y -1", 0, 0x0000, 0, 0, 0, -1, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=-1 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick y 32767", 0, 0x0000, 0, 0, 0, 32767, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=32767 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick y -32768", 0, 0x0000, 0, 0, 0, -32768, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=-32768 rx=0 ry=0"),
    PAD_STEP("pad 0 left stick y 0", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 right stick x 1", 0, 0x0000, 0, 0, 0, 0, 1, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=1 ry=0"),
    PAD_STEP("pad 0 right stick x -1", 0, 0x0000, 0, 0, 0, 0, -1, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=-1 ry=0"),
    PAD_STEP("pad 0 right stick x 32767", 0, 0x0000, 0, 0, 0, 0, 32767, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=32767 ry=0"),
    PAD_STEP("pad 0 right stick x -32768", 0, 0x0000, 0, 0, 0, 0, -32768, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=-32768 ry=0"),
    PAD_STEP("pad 0 right stick x 0", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 right stick y 1", 0, 0x0000, 0, 0, 0, 0, 0, 1,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=1"),
    PAD_STEP("pad 0 right stick y -1", 0, 0x0000, 0, 0, 0, 0, 0, -1,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=-1"),
    PAD_STEP("pad 0 right stick y 32767", 0, 0x0000, 0, 0, 0, 0, 0, 32767,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=32767"),
    PAD_STEP("pad 0 right stick y -32768", 0, 0x0000, 0, 0, 0, 0, 0, -32768,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=-32768"),
    PAD_STEP("pad 0 right stick y 0", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 sticks mixed", 0, 0x0000, 0, 0, 12345, -23456, -1, 32767,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=12345 ly=-23456 rx=-1 ry=32767"),
    PAD_STEP("pad 0 sticks at their ends", 0, 0x0000, 0, 0, -32768, 32767, 32767, -32768,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=-32768 ly=32767 rx=32767 ry=-32768"),
    PAD_STEP("pad 0 neutral after sticks", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 everything at once", 0, 0x1100, 200, 50, 1000, -1000, 2000, -2000,
             "input: pad 0 buttons=1100 lt=200 rt=50 lx=1000 ly=-1000 rx=2000 ry=-2000"),
    PAD_STEP("pad 0 neutral after everything", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 1 connects", 1, 0x0000, 0, 0, 0, 0, 0, 0, "input: pad 1 connected"),
    PAD_STEP("pad 1 b and left trigger", 1, 0x2000, 255, 0, 0, 0, 0, 0,
             "input: pad 1 buttons=2000 lt=255 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 1 sticks while b is held", 1, 0x2000, 255, 0, -32768, 32767, 5, -5,
             "input: pad 1 buttons=2000 lt=255 rt=0 lx=-32768 ly=32767 rx=5 ry=-5"),
    PAD_STEP("pad 0 a while pad 1 is held", 0, 0x1000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=1000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 0 neutral again", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("pad 3 connects", 3, 0x0000, 0, 0, 0, 0, 0, 0, "input: pad 3 connected"),
    PAD_STEP("pad 3 start and right trigger", 3, 0x0010, 0, 77, 0, 0, 0, 0,
             "input: pad 3 buttons=0010 lt=0 rt=77 lx=0 ly=0 rx=0 ry=0"),
    PAD_GONE_STEP("pad 3 goes", 3, "input: pad 3 gone"),
    PAD_GONE_STEP("pad 1 goes", 1, "input: pad 1 gone"),
    PAD_GONE_STEP("pad 0 goes", 0, "input: pad 0 gone"),
    PAD_STEP("pad 0 comes back holding x", 0, 0x4000, 9, 0, 0, 0, 0, 0, "input: pad 0 connected",
             "input: pad 0 buttons=4000 lt=9 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_GONE_STEP("pad 0 goes again", 0, "input: pad 0 gone"),

    // --- Keys. Each key goes down and up in one batch, because the server repeats a key that is
    // held for 250 to 500 ms, and the program would print "key repeat". A letter or digit makes
    // its character with the shift state that the program has read so far, the US table of
    // win32u. Alt is left out: its release would reach DefWindowProc and the menu mode.
    {
        .name = "key a",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_A)},
        .lines = {TAP_CHAR("41", "01e", "0061")},
    },
    {
        .name = "key z",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_Z)},
        .lines = {TAP_CHAR("5a", "02c", "007a")},
    },
    {
        .name = "key m",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_M)},
        .lines = {TAP_CHAR("4d", "032", "006d")},
    },
    {
        .name = "digit 1",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_1)},
        .lines = {TAP_CHAR("31", "002", "0031")},
    },
    {
        .name = "digit 5",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_5)},
        .lines = {TAP_CHAR("35", "006", "0035")},
    },
    {
        .name = "digit 0",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_0)},
        .lines = {TAP_CHAR("30", "00b", "0030")},
    },
    // Shift and a letter makes the capital, and shift and 1 makes "!" (0x21).
    {
        .name = "left shift and b",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_DOWN(USAGE_LEFT_SHIFT), KEY_TAP(USAGE_B), KEY_UP(USAGE_LEFT_SHIFT)},
        .lines = {PRESS("10", "02a"), TAP_CHAR("42", "030", "0042"), RELEASE("10", "02a")},
    },
    {
        .name = "left shift and 1",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_DOWN(USAGE_LEFT_SHIFT), KEY_TAP(USAGE_1), KEY_UP(USAGE_LEFT_SHIFT)},
        .lines = {PRESS("10", "02a"), TAP_CHAR("31", "002", "0021"), RELEASE("10", "02a")},
    },
    // The right shift key has scan code 0x36 and no extended bit.
    {
        .name = "right shift and q",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_DOWN(USAGE_RIGHT_SHIFT), KEY_TAP(USAGE_Q), KEY_UP(USAGE_RIGHT_SHIFT)},
        .lines = {PRESS("10", "036"), TAP_CHAR("51", "010", "0051"), RELEASE("10", "036")},
    },
    // Control and C makes the control character 3, the table's rule for control and a letter.
    {
        .name = "left control and c",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_DOWN(USAGE_LEFT_CONTROL), KEY_TAP(USAGE_C), KEY_UP(USAGE_LEFT_CONTROL)},
        .lines = {PRESS("11", "01d"), TAP_CHAR("43", "02e", "0003"), RELEASE("11", "01d")},
    },
    // The right control key is the left one's scan code with the extended bit.
    {
        .name = "right control",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_RIGHT_CONTROL)},
        .lines = {TAP("11", "11d")},
    },
    {
        .name = "return",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_RETURN)},
        .lines = {TAP_CHAR("0d", "01c", "000d")},
    },
    {
        .name = "escape",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_ESCAPE)},
        .lines = {TAP_CHAR("1b", "001", "001b")},
    },
    {
        .name = "tab",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_TAB)},
        .lines = {TAP_CHAR("09", "00f", "0009")},
    },
    {
        .name = "backspace",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_BACKSPACE)},
        .lines = {TAP_CHAR("08", "00e", "0008")},
    },
    {
        .name = "space",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_SPACE)},
        .lines = {TAP_CHAR("20", "039", "0020")},
    },
    // The arrows and the keys of the block above them are extended keys: scan code 0xe0 and the
    // code of the key, which the program prints as 0x1xx. They make no character.
    {
        .name = "arrows left and right",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_LEFT), KEY_TAP(USAGE_RIGHT)},
        .lines = {TAP("25", "14b"), TAP("27", "14d")},
    },
    {
        .name = "arrows up and down",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_UP), KEY_TAP(USAGE_DOWN)},
        .lines = {TAP("26", "148"), TAP("28", "150")},
    },
    {
        .name = "home end delete",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_HOME), KEY_TAP(USAGE_END), KEY_TAP(USAGE_DELETE)},
        .lines = {TAP("24", "147"), TAP("23", "14f"), TAP("2e", "153")},
    },
    {
        .name = "f2 and f5",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_F2), KEY_TAP(USAGE_F5)},
        .lines = {TAP("71", "03c"), TAP("74", "03f")},
    },
    {
        .name = "f11 and f12",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_F11), KEY_TAP(USAGE_F12)},
        .lines = {TAP("7a", "057"), TAP("7b", "058")},
    },
    // The keypad's operators have their own virtual keys and characters; only the divide key is
    // extended, with scan code 0x135.
    {
        .name = "keypad operators",
        .kind = PP_INPUT_STEP_DEVICE,
        .events =
            {
                KEY_TAP(USAGE_KEYPAD_DIVIDE),
                KEY_TAP(USAGE_KEYPAD_MULTIPLY),
                KEY_TAP(USAGE_KEYPAD_MINUS),
                KEY_TAP(USAGE_KEYPAD_PLUS),
            },
        .lines =
            {
                TAP_CHAR("6f", "135", "002f"),
                TAP_CHAR("6a", "037", "002a"),
                TAP_CHAR("6d", "04a", "002d"),
                TAP_CHAR("6b", "04e", "002b"),
            },
    },
    // The keypad's Enter is the main Enter with the extended bit.
    {
        .name = "keypad enter",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_KEYPAD_ENTER)},
        .lines = {TAP_CHAR("0d", "11c", "000d")},
    },
    // NumLock is off, so the keypad's digits are the navigation keys that share their scan codes
    // (End, Home, Insert and Delete), not extended, and make no character.
    {
        .name = "keypad digits with num lock off",
        .kind = PP_INPUT_STEP_DEVICE,
        .events =
            {
                KEY_TAP(USAGE_KEYPAD_1),
                KEY_TAP(USAGE_KEYPAD_7),
                KEY_TAP(USAGE_KEYPAD_0),
                KEY_TAP(USAGE_KEYPAD_PERIOD),
            },
        .lines = {TAP("23", "04f"), TAP("24", "047"), TAP("2d", "052"), TAP("2e", "053")},
    },

    // --- The mouse. Absolute positions go to the pixel of the monitor; no raw input is made of
    // them, since the server makes none of a move that has no counts. A relative motion makes a
    // raw input with its counts, and moves the cursor by them, up to the monitor's edge.
    {
        .name = "position 100 60",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {AT(100, 60)},
        .lines = {MOVED("100", "60")},
    },
    {
        .name = "relative 5 -3",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(5, -3)},
        .lines = {RAW_MOVE("5", "-3"), MOVED("105", "57")},
    },
    // The raw input has the counts as sent, and the message the cursor where the server clamped it.
    {
        .name = "relative into the left edge",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(-200, 0)},
        .lines = {RAW_MOVE("-200", "0"), MOVED("0", "57")},
    },
    // 65535 is the right and bottom edge, which is the last pixel of the monitor.
    {
        .name = "position far corner",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {POSITION(PP_INPUT_POSITION_MAX, PP_INPUT_POSITION_MAX)},
        .lines = {MOVED("1023", "511")},
    },
    {
        .name = "position origin",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {AT(0, 0)},
        .lines = {MOVED("0", "0")},
    },
    {
        .name = "position center",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {POSITION(32768, 32768)},
        .lines = {MOVED("512", "256")},
    },
    {
        .name = "relative 1 1",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(1, 1)},
        .lines = {RAW_MOVE("1", "1"), MOVED("513", "257")},
    },
    {
        .name = "relative -1 -1",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(-1, -1)},
        .lines = {RAW_MOVE("-1", "-1"), MOVED("512", "256")},
    },
    {
        .name = "relative 30 -40",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(30, -40)},
        .lines = {RAW_MOVE("30", "-40"), MOVED("542", "216")},
    },
    {
        .name = "relative 0 100",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(0, 100)},
        .lines = {RAW_MOVE("0", "100"), MOVED("542", "316")},
    },
    // A button has no counts, so its raw input holds the button's flag only, and its message the
    // cursor's place. The raw flags are those of RAWMOUSE: left down 1, up 2; right 4, 8; middle
    // 0x10, 0x20; the first extra button 0x40, 0x80; the second 0x100, 0x200.
    {
        .name = "left button",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {BUTTON_DOWN(PP_MOUSE_LEFT), BUTTON_UP(PP_MOUSE_LEFT)},
        .lines =
            {
                RAW_BUTTONS("0001", "0"),
                BUTTON_LINE("left", "down", "542", "316"),
                RAW_BUTTONS("0002", "0"),
                BUTTON_LINE("left", "up", "542", "316"),
            },
    },
    {
        .name = "right button",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {BUTTON_DOWN(PP_MOUSE_RIGHT), BUTTON_UP(PP_MOUSE_RIGHT)},
        .lines =
            {
                RAW_BUTTONS("0004", "0"),
                BUTTON_LINE("right", "down", "542", "316"),
                RAW_BUTTONS("0008", "0"),
                BUTTON_LINE("right", "up", "542", "316"),
            },
    },
    {
        .name = "middle button",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {BUTTON_DOWN(PP_MOUSE_MIDDLE), BUTTON_UP(PP_MOUSE_MIDDLE)},
        .lines =
            {
                RAW_BUTTONS("0010", "0"),
                BUTTON_LINE("middle", "down", "542", "316"),
                RAW_BUTTONS("0020", "0"),
                BUTTON_LINE("middle", "up", "542", "316"),
            },
    },
    {
        .name = "first extra button",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {BUTTON_DOWN(PP_MOUSE_EXTRA_1), BUTTON_UP(PP_MOUSE_EXTRA_1)},
        .lines =
            {
                RAW_BUTTONS("0040", "0"),
                BUTTON_LINE("x1", "down", "542", "316"),
                RAW_BUTTONS("0080", "0"),
                BUTTON_LINE("x1", "up", "542", "316"),
            },
    },
    {
        .name = "second extra button",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {BUTTON_DOWN(PP_MOUSE_EXTRA_2), BUTTON_UP(PP_MOUSE_EXTRA_2)},
        .lines =
            {
                RAW_BUTTONS("0100", "0"),
                BUTTON_LINE("x2", "down", "542", "316"),
                RAW_BUTTONS("0200", "0"),
                BUTTON_LINE("x2", "up", "542", "316"),
            },
    },
    // The wheel's raw input is flagged 0x400 and the horizontal wheel's 0x800, each with the
    // delta as a signed 16-bit number; one notch is 120, positive away from the user and to the
    // right. Each step is read before the next is sent, so the server has nothing to merge.
    {
        .name = "wheel up",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {WHEEL(0, 120)},
        .lines = {RAW_BUTTONS("0400", "120"), "input: wheel 120"},
    },
    {
        .name = "wheel down",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {WHEEL(0, -120)},
        .lines = {RAW_BUTTONS("0400", "-120"), "input: wheel -120"},
    },
    {
        .name = "wheel two notches",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {WHEEL(0, 240)},
        .lines = {RAW_BUTTONS("0400", "240"), "input: wheel 240"},
    },
    {
        .name = "wheel right",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {WHEEL(120, 0)},
        .lines = {RAW_BUTTONS("0800", "120"), "input: hwheel 120"},
    },
    {
        .name = "wheel left",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {WHEEL(-120, 0)},
        .lines = {RAW_BUTTONS("0800", "-120"), "input: hwheel -120"},
    },
    {
        .name = "position center again",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {POSITION(32768, 32768)},
        .lines = {MOVED("512", "256")},
    },

    // --- Bursts: one batch each, whose lines show that nothing is reordered, doubled or lost.
    // win32u keeps a relative or absolute motion until a key, a button or a wheel follows (the
    // driver ends a drain with the same flush), and then sends it first, so the motion keeps its
    // place before the event that follows it. Two motions are never next to each other here: they
    // would make one message, or two, by where the host's queue was cut into drains. Nor are two
    // wheel turns, which the server would add up if the program had not read the first.
    //
    // Burst 1, from the cursor at (512, 256): relative motions, with keys, a button that is held
    // while a key goes, and the wheel.
    {
        .name = "burst of relative motions, keys, a button and the wheel",
        .kind = PP_INPUT_STEP_BURST,
        .events =
            {
                MOVE(10, 0),
                KEY_TAP(USAGE_A),
                MOVE(0, 10),
                BUTTON_DOWN(PP_MOUSE_LEFT),
                MOVE(-10, 0),
                KEY_TAP(USAGE_B),
                MOVE(0, -10),
                WHEEL(0, 120),
                BUTTON_UP(PP_MOUSE_LEFT),
                MOVE(5, 5),
            },
        .lines =
            {
                RAW_MOVE("10", "0"),
                MOVED("522", "256"),
                TAP_CHAR("41", "01e", "0061"),
                RAW_MOVE("0", "10"),
                MOVED("522", "266"),
                RAW_BUTTONS("0001", "0"),
                BUTTON_LINE("left", "down", "522", "266"),
                RAW_MOVE("-10", "0"),
                MOVED("512", "266"),
                TAP_CHAR("42", "030", "0062"),
                RAW_MOVE("0", "-10"),
                MOVED("512", "256"),
                RAW_BUTTONS("0400", "120"),
                "input: wheel 120",
                RAW_BUTTONS("0002", "0"),
                BUTTON_LINE("left", "up", "512", "256"),
                RAW_MOVE("5", "5"),
                MOVED("517", "261"),
            },
    },
    // Burst 2: absolute positions, with keys, the right and the middle button and the horizontal
    // wheel. A position ends at the pixel of its event; the last one is kept until the middle
    // button follows it.
    {
        .name = "burst of positions, keys, buttons and the horizontal wheel",
        .kind = PP_INPUT_STEP_BURST,
        .events =
            {
                AT(100, 60),
                KEY_TAP(USAGE_F5),
                AT(200, 100),
                BUTTON_DOWN(PP_MOUSE_RIGHT),
                BUTTON_UP(PP_MOUSE_RIGHT),
                AT(300, 50),
                KEY_TAP(USAGE_RETURN),
                AT(400, 100),
                WHEEL(120, 0),
                AT(0, 0),
                BUTTON_DOWN(PP_MOUSE_MIDDLE),
                BUTTON_UP(PP_MOUSE_MIDDLE),
            },
        .lines =
            {
                MOVED("100", "60"),
                TAP("74", "03f"),
                MOVED("200", "100"),
                RAW_BUTTONS("0004", "0"),
                BUTTON_LINE("right", "down", "200", "100"),
                RAW_BUTTONS("0008", "0"),
                BUTTON_LINE("right", "up", "200", "100"),
                MOVED("300", "50"),
                TAP_CHAR("0d", "01c", "000d"),
                MOVED("400", "100"),
                RAW_BUTTONS("0800", "120"),
                "input: hwheel 120",
                MOVED("0", "0"),
                RAW_BUTTONS("0010", "0"),
                BUTTON_LINE("middle", "down", "0", "0"),
                RAW_BUTTONS("0020", "0"),
                BUTTON_LINE("middle", "up", "0", "0"),
            },
    },

    // --- A loss. F5 and the left button go down and stay down, and F9 makes the program stop
    // reading (input.exe --stall), so nobody drains the host's queue from here on. One batch, so
    // that F9 follows F5 at once: the server repeats only the key that went down last, and the
    // release of F9 ends that, so F5 makes no repeats. The release of F9 is at the server or in the
    // host's queue when the program stops, and shows after the pause in both cases.
    {
        .name = "a key and a button are held while the program stops reading",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_DOWN(USAGE_F5), BUTTON_DOWN(PP_MOUSE_LEFT), KEY_TAP(USAGE_F9)},
        .lines =
            {
                PRESS("74", "03f"),
                RAW_BUTTONS("0001", "0"),
                BUTTON_LINE("left", "down", "0", "0"),
                PRESS("78", "043"),
                "input: stops reading",
            },
    },
    // F6 waits in the middle of the full queue, and the releases of F5, F6 and the button are lost.
    // The pad ends the pause. The host reports the loss behind everything that the queue held, and
    // the driver then lets go of what it holds, the keys in the order of their usages and then the
    // button. Without that the three would stay down, and with a report before F6 it would.
    {
        .name = "the releases are lost in a full queue",
        .kind = PP_INPUT_STEP_LOSS,
        .events =
            {
                KEY_DOWN(USAGE_F6),
                KEY_UP(USAGE_F5),
                KEY_UP(USAGE_F6),
                BUTTON_UP(PP_MOUSE_LEFT),
                PAD(0, 1U, 0x0000, 0, 0, 0, 0, 0, 0),
            },
        .lines =
            {
                "input: pad 0 connected",
                "input: reads again",
                RELEASE("78", "043"),
                PRESS("75", "040"),
                RELEASE("74", "03f"),
                RELEASE("75", "040"),
                RAW_BUTTONS("0002", "0"),
                BUTTON_LINE("left", "up", "0", "0"),
            },
    },
    // Input goes on after the loss.
    {
        .name = "key a after the loss",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_A)},
        .lines = {TAP_CHAR("41", "01e", "0061")},
    },
};

// --- The smoke script ----------------------------------------------------------------------
//
// The steps of the case "smoke", which tests/win32/programs/smoke.c answers. Only the slot 0 of
// XInput is played. The program prints the state line, in the format of input.c, when the state
// differs from the last one, then the new spin when the level of the left stick changed, then the
// new color when A went down. The spin is 90 + 90 x level degrees per second, with the level 2 from
// lx 24576 on, 1 from 8192, 0 above -8192, -1 above -24576 and -2 below. The palette's color 1 is
// 40 200 90. A step that leaves the level as it was prints no spin line.

static const pp_input_step_t k_smoke[] = {
    PAD_STEP("pad 0 connects", 0, 0x0000, 0, 0, 0, 0, 0, 0, "input: pad 0 connected"),
    PAD_STEP("left stick right", 0, 0x0000, 0, 0, 32767, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=32767 ly=0 rx=0 ry=0",
             "input: spin 270 degrees per second"),
    PAD_STEP("left stick half right", 0, 0x0000, 0, 0, 16384, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=16384 ly=0 rx=0 ry=0",
             "input: spin 180 degrees per second"),
    PAD_STEP("left stick below the slow threshold", 0, 0x0000, 0, 0, 4096, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=4096 ly=0 rx=0 ry=0",
             "input: spin 90 degrees per second"),
    PAD_STEP("left stick left", 0, 0x0000, 0, 0, -32768, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=-32768 ly=0 rx=0 ry=0",
             "input: spin -90 degrees per second"),
    PAD_STEP("left stick half left", 0, 0x0000, 0, 0, -16384, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=-16384 ly=0 rx=0 ry=0",
             "input: spin 0 degrees per second"),
    PAD_STEP("left stick centered", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0",
             "input: spin 90 degrees per second"),
    PAD_STEP("left stick up", 0, 0x0000, 0, 0, 0, 32767, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=32767 rx=0 ry=0"),
    PAD_STEP("left stick back", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("button a down", 0, 0x1000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=1000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0",
             "input: color 1 = 40 200 90"),
    PAD_STEP("button a up", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("button b down", 0, 0x2000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=2000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
    PAD_STEP("button b up", 0, 0x0000, 0, 0, 0, 0, 0, 0,
             "input: pad 0 buttons=0000 lt=0 rt=0 lx=0 ly=0 rx=0 ry=0"),
};

// --- The script of Windows.Gaming.Input -------------------------------------------------------
//
// The lines are those of tests/win32/programs/gaming_input.c: a line for the gamepad and one for
// the raw controller of the same pad, each when its reading changed. The values follow from the
// fork's dlls/windows.gaming.input/bridge.c, which gives a stick exactly 0, 0.5 and 1 at its low
// end, at rest and at its high end, and gamepad.c, which makes -1, 0 and 1 of them.

#define GAMEPAD_AXES(slot, left, right, lx, ly, rx, ry)                                            \
    "input: pad " #slot " gamepad buttons=00000000 lt=" left " rt=" right " lx=" lx " ly=" ly      \
    " rx=" rx " ry=" ry
#define GAMEPAD_BUTTONS(slot, buttons)                                                             \
    "input: pad " #slot " gamepad buttons=" buttons                                                \
    " lt=0.000000 rt=0.000000 lx=0.000000 ly=0.000000 rx=0.000000 ry=0.000000"
// The raw controller's axes stand in Wine's order.
#define RAW_PAD_AXES(slot, ly, lx, ry, rx, left, right)                                            \
    "input: pad " #slot " raw buttons=0000000000 switch=0 axes=" ly " " lx " " ry " " rx " " left  \
    " " right
#define RAW_PAD_BUTTONS(slot, buttons, position)                                                   \
    "input: pad " #slot " raw buttons=" buttons " switch=" position                                \
    " axes=0.500000 0.500000 0.500000 0.500000 0.000000 0.000000"
// A pad that comes or goes, with the number of pads that the two lists then hold.
#define PAD_COMES(slot, count)                                                                     \
    "input: pad " #slot " raw added: 045e:028e, buttons 10, switches 1, axes 6",                   \
        "input: pad " #slot " is \"Xbox 360 Controller for Windows\", {wgi/nrid/paneport-" #slot   \
        "}",                                                                                       \
        "input: pad " #slot " gamepad added",                                                      \
        "input: lists hold " count " gamepads and " count " raw controllers"
#define PAD_GOES(slot, count)                                                                      \
    "input: pad " #slot " raw removed", "input: pad " #slot " gamepad removed",                    \
        "input: lists hold " count " gamepads and " count " raw controllers"

static const pp_input_step_t k_gaming[] = {
    // Slot 0: every button alone, in the order of the raw controller's numbers.
    PAD_STEP("pad 0 connects", 0, 0x0000, 0, 0, 0, 0, 0, 0, PAD_COMES(0, "1")),
    PAD_STEP("pad 0 button a", 0, 0x1000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000004"),
             RAW_PAD_BUTTONS(0, "1000000000", "0")),
    PAD_STEP("pad 0 button b", 0, 0x2000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000008"),
             RAW_PAD_BUTTONS(0, "0100000000", "0")),
    PAD_STEP("pad 0 button x", 0, 0x4000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000010"),
             RAW_PAD_BUTTONS(0, "0010000000", "0")),
    PAD_STEP("pad 0 button y", 0, 0x8000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000020"),
             RAW_PAD_BUTTONS(0, "0001000000", "0")),
    PAD_STEP("pad 0 button left shoulder", 0, 0x0100, 0, 0, 0, 0, 0, 0,
             GAMEPAD_BUTTONS(0, "00000400"), RAW_PAD_BUTTONS(0, "0000100000", "0")),
    PAD_STEP("pad 0 button right shoulder", 0, 0x0200, 0, 0, 0, 0, 0, 0,
             GAMEPAD_BUTTONS(0, "00000800"), RAW_PAD_BUTTONS(0, "0000010000", "0")),
    PAD_STEP("pad 0 button view", 0, 0x0020, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000002"),
             RAW_PAD_BUTTONS(0, "0000001000", "0")),
    PAD_STEP("pad 0 button menu", 0, 0x0010, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000001"),
             RAW_PAD_BUTTONS(0, "0000000100", "0")),
    PAD_STEP("pad 0 button left thumb", 0, 0x0040, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00001000"),
             RAW_PAD_BUTTONS(0, "0000000010", "0")),
    PAD_STEP("pad 0 button right thumb", 0, 0x0080, 0, 0, 0, 0, 0, 0,
             GAMEPAD_BUTTONS(0, "00002000"), RAW_PAD_BUTTONS(0, "0000000001", "0")),
    // The d-pad, which the raw controller has as a switch of nine positions. Two opposite
    // directions cancel each other.
    PAD_STEP("pad 0 up", 0, 0x0001, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000040"),
             RAW_PAD_BUTTONS(0, "0000000000", "1")),
    PAD_STEP("pad 0 up and right", 0, 0x0009, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000240"),
             RAW_PAD_BUTTONS(0, "0000000000", "2")),
    PAD_STEP("pad 0 right", 0, 0x0008, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000200"),
             RAW_PAD_BUTTONS(0, "0000000000", "3")),
    PAD_STEP("pad 0 right and down", 0, 0x000a, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000280"),
             RAW_PAD_BUTTONS(0, "0000000000", "4")),
    PAD_STEP("pad 0 down", 0, 0x0002, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000080"),
             RAW_PAD_BUTTONS(0, "0000000000", "5")),
    PAD_STEP("pad 0 down and left", 0, 0x0006, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000180"),
             RAW_PAD_BUTTONS(0, "0000000000", "6")),
    PAD_STEP("pad 0 left", 0, 0x0004, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000100"),
             RAW_PAD_BUTTONS(0, "0000000000", "7")),
    PAD_STEP("pad 0 left and up", 0, 0x0005, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000140"),
             RAW_PAD_BUTTONS(0, "0000000000", "8")),
    PAD_STEP("pad 0 up and down", 0, 0x0003, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000000"),
             RAW_PAD_BUTTONS(0, "0000000000", "0")),
    PAD_STEP("pad 0 left, right and down", 0, 0x000e, 0, 0, 0, 0, 0, 0,
             GAMEPAD_BUTTONS(0, "00000080"), RAW_PAD_BUTTONS(0, "0000000000", "5")),
    PAD_STEP("pad 0 every button", 0, 0xf3ff, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00003c3f"),
             RAW_PAD_BUTTONS(0, "1111111111", "0")),
    PAD_STEP("pad 0 no button", 0, 0x0000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000000"),
             RAW_PAD_BUTTONS(0, "0000000000", "0")),
    // The triggers and the axes: the smallest step, both ends and, last, all at rest.
    PAD_STEP(
        "pad 0 left trigger touched", 0, 0x0000, 1, 0, 0, 0, 0, 0,
        GAMEPAD_AXES(0, "0.003922", "0.000000", "0.000000", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "0.500000", "0.003922", "0.000000")),
    PAD_STEP(
        "pad 0 left trigger pulled", 0, 0x0000, 255, 0, 0, 0, 0, 0,
        GAMEPAD_AXES(0, "1.000000", "0.000000", "0.000000", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "0.500000", "1.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right trigger touched", 0, 0x0000, 0, 1, 0, 0, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.003922", "0.000000", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "0.500000", "0.000000", "0.003922")),
    PAD_STEP(
        "pad 0 right trigger pulled", 0, 0x0000, 0, 255, 0, 0, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "1.000000", "0.000000", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "0.500000", "0.000000", "1.000000")),
    PAD_STEP(
        "pad 0 left stick x at its low end", 0, 0x0000, 0, 0, -32768, 0, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "-1.000000", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.000000", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 left stick x at its high end", 0, 0x0000, 0, 0, 32767, 0, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "1.000000", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "1.000000", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 left stick x one step above rest", 0, 0x0000, 0, 0, 1, 0, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000031", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500015", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 left stick x one step below rest", 0, 0x0000, 0, 0, -1, 0, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "-0.000031", "0.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.499985", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 left stick y at its low end", 0, 0x0000, 0, 0, 0, -32768, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "-1.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.000000", "0.500000", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 left stick y at its high end", 0, 0x0000, 0, 0, 0, 32767, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "1.000000", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "1.000000", "0.500000", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 left stick y one step above rest", 0, 0x0000, 0, 0, 0, 1, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000031", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500015", "0.500000", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 left stick y one step below rest", 0, 0x0000, 0, 0, 0, -1, 0, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "-0.000031", "0.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.499985", "0.500000", "0.500000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick x at its low end", 0, 0x0000, 0, 0, 0, 0, -32768, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "-1.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "0.000000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick x at its high end", 0, 0x0000, 0, 0, 0, 0, 32767, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "1.000000", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "1.000000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick x one step above rest", 0, 0x0000, 0, 0, 0, 0, 1, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "0.000031", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "0.500015", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick x one step below rest", 0, 0x0000, 0, 0, 0, 0, -1, 0,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "-0.000031", "0.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500000", "0.499985", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick y at its low end", 0, 0x0000, 0, 0, 0, 0, 0, -32768,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "0.000000", "-1.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.000000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick y at its high end", 0, 0x0000, 0, 0, 0, 0, 0, 32767,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "0.000000", "1.000000"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "1.000000", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick y one step above rest", 0, 0x0000, 0, 0, 0, 0, 0, 1,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "0.000000", "0.000031"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.500015", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 right stick y one step below rest", 0, 0x0000, 0, 0, 0, 0, 0, -1,
        GAMEPAD_AXES(0, "0.000000", "0.000000", "0.000000", "0.000000", "0.000000", "-0.000031"),
        RAW_PAD_AXES(0, "0.500000", "0.500000", "0.499985", "0.500000", "0.000000", "0.000000")),
    PAD_STEP(
        "pad 0 half way", 0, 0x0000, 128, 64, 16384, -16384, 8192, -8192,
        GAMEPAD_AXES(0, "0.501961", "0.250980", "0.500015", "-0.500000", "0.250008", "-0.250000"),
        RAW_PAD_AXES(0, "0.250000", "0.750008", "0.375000", "0.625004", "0.501961", "0.250980")),
    PAD_STEP("pad 0 at rest", 0, 0x0000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000000"),
             RAW_PAD_BUTTONS(0, "0000000000", "0")),
    // Two pads at once: neither shows the state of the other.
    PAD_STEP("pad 0 holds y", 0, 0x8000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000020"),
             RAW_PAD_BUTTONS(0, "0001000000", "0")),
    PAD_STEP("pad 1 connects", 1, 0x0000, 0, 0, 0, 0, 0, 0, PAD_COMES(1, "2")),
    PAD_STEP("pad 1 button x", 1, 0x4000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(1, "00000010"),
             RAW_PAD_BUTTONS(1, "0010000000", "0")),
    PAD_STEP("pad 0 lets go of y", 0, 0x0000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000000"),
             RAW_PAD_BUTTONS(0, "0000000000", "0")),
    // All four slots.
    PAD_STEP("pad 2 connects", 2, 0x0000, 0, 0, 0, 0, 0, 0, PAD_COMES(2, "3")),
    PAD_STEP("pad 3 connects", 3, 0x0000, 0, 0, 0, 0, 0, 0, PAD_COMES(3, "4")),
    PAD_STEP("pad 3 button b", 3, 0x2000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(3, "00000008"),
             RAW_PAD_BUTTONS(3, "0100000000", "0")),
    PAD_STEP("pad 2 button a", 2, 0x1000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(2, "00000004"),
             RAW_PAD_BUTTONS(2, "1000000000", "0")),
    // Pad 1 leaves with X held: its readings come to rest at once, before the events. It comes back
    // as a new controller with A held, which the raw controller shows at once, while the gamepad
    // reads all zero until its state changes for the first time. The objects of the old one stay at
    // rest.
    PAD_GONE_STEP("pad 1 leaves with x held", 1, GAMEPAD_BUTTONS(1, "00000000"),
                  RAW_PAD_BUTTONS(1, "0000000000", "0"), PAD_GOES(1, "3")),
    PAD_STEP("pad 1 comes back with a held", 1, 0x1000, 0, 0, 0, 0, 0, 0, PAD_COMES(1, "4"),
             RAW_PAD_BUTTONS(1, "1000000000", "0")),
    PAD_STEP("pad 1 button b", 1, 0x2000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(1, "00000008"),
             RAW_PAD_BUTTONS(1, "0100000000", "0")),
    PAD_STEP("pad 1 no button", 1, 0x0000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(1, "00000000"),
             RAW_PAD_BUTTONS(1, "0000000000", "0")),
    // The same between two looks of the thread that raises the events, which come 250 ms apart. The
    // program read the empty slot, so the pad that comes back is a new one all the same.
    PAD_STEP("pad 1 button y", 1, 0x8000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(1, "00000020"),
             RAW_PAD_BUTTONS(1, "0001000000", "0")),
    PAD_GONE_STEP("pad 1 leaves with y held", 1, GAMEPAD_BUTTONS(1, "00000000"),
                  RAW_PAD_BUTTONS(1, "0000000000", "0")),
    PAD_STEP("pad 1 comes straight back with a held", 1, 0x1000, 0, 0, 0, 0, 0, 0, PAD_GOES(1, "3"),
             PAD_COMES(1, "4"), RAW_PAD_BUTTONS(1, "1000000000", "0")),
    PAD_STEP("pad 1 lets go of a", 1, 0x0000, 0, 0, 0, 0, 0, 0,
             RAW_PAD_BUTTONS(1, "0000000000", "0")),
    // Every pad leaves, and one comes back to the empty lists.
    PAD_STEP("pad 3 no button", 3, 0x0000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(3, "00000000"),
             RAW_PAD_BUTTONS(3, "0000000000", "0")),
    PAD_STEP("pad 2 no button", 2, 0x0000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(2, "00000000"),
             RAW_PAD_BUTTONS(2, "0000000000", "0")),
    PAD_GONE_STEP("pad 3 leaves", 3, PAD_GOES(3, "3")),
    PAD_GONE_STEP("pad 0 leaves", 0, PAD_GOES(0, "2")),
    PAD_GONE_STEP("pad 2 leaves", 2, PAD_GOES(2, "1")),
    PAD_GONE_STEP("pad 1 leaves", 1, PAD_GOES(1, "0")),
    PAD_STEP("pad 0 comes back", 0, 0x0000, 0, 0, 0, 0, 0, 0, PAD_COMES(0, "1")),
    PAD_STEP("pad 0 button a again", 0, 0x1000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000004"),
             RAW_PAD_BUTTONS(0, "1000000000", "0")),
    PAD_STEP("pad 0 no button again", 0, 0x0000, 0, 0, 0, 0, 0, 0, GAMEPAD_BUTTONS(0, "00000000"),
             RAW_PAD_BUTTONS(0, "0000000000", "0")),
    PAD_GONE_STEP("pad 0 leaves again", 0, PAD_GOES(0, "0")),
};

// --- The scripts of DirectInput ----------------------------------------------------------------
//
// The lines are those of tests/win32/programs/direct_input.c. The values follow from the fork's
// dlls/dinput/joystick_bridge.c: an axis runs from 0 to 65535 with its rest at 32768, or at 32767
// where the direction is turned around.

#define DIRECT_STATE(slot, x, y, z, rx, ry, hat, buttons, scaled)                                  \
    "input: pad " #slot " x=" x " y=" y " z=" z " rx=" rx " ry=" ry " hat=" hat                    \
    " buttons=" buttons " scaled=" scaled
#define DIRECT_AXES(slot, x, y, z, rx, ry, scaled)                                                 \
    DIRECT_STATE(slot, x, y, z, rx, ry, "-1", "0000000000", scaled)
#define DIRECT_BUTTONS(slot, buttons)                                                              \
    DIRECT_STATE(slot, "32768", "32767", "32768", "32768", "32767", "-1", buttons, "0")
#define DIRECT_HAT(slot, hat)                                                                      \
    DIRECT_STATE(slot, "32768", "32767", "32768", "32768", "32767", hat, "0000000000", "0")
// A pad that comes, goes or comes back, with the number of pads that a game then counts which reads
// XInput too.
#define DIRECT_COUNT(count) "input: a game counts " count " gamepads"
#define DIRECT_COMES(slot, count)                                                                  \
    "input: pad " #slot " added: 045e:028e, axes 5, buttons 10, hats 1", DIRECT_COUNT(count)
#define DIRECT_LOST(slot, count) "input: pad " #slot " lost", DIRECT_COUNT(count)
#define DIRECT_BACK(slot, count) "input: pad " #slot " back", DIRECT_COUNT(count)

static const pp_input_step_t k_direct[] = {
    // Slot 0: every button alone, in DirectInput's order.
    PAD_STEP("pad 0 connects", 0, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_COMES(0, "1")),
    PAD_STEP("pad 0 button a", 0, 0x1000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "1000000000")),
    PAD_STEP("pad 0 button b", 0, 0x2000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0100000000")),
    PAD_STEP("pad 0 button x", 0, 0x4000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0010000000")),
    PAD_STEP("pad 0 button y", 0, 0x8000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0001000000")),
    PAD_STEP("pad 0 button left shoulder", 0, 0x0100, 0, 0, 0, 0, 0, 0,
             DIRECT_BUTTONS(0, "0000100000")),
    PAD_STEP("pad 0 button right shoulder", 0, 0x0200, 0, 0, 0, 0, 0, 0,
             DIRECT_BUTTONS(0, "0000010000")),
    PAD_STEP("pad 0 button back", 0, 0x0020, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0000001000")),
    PAD_STEP("pad 0 button start", 0, 0x0010, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0000000100")),
    PAD_STEP("pad 0 button left thumb", 0, 0x0040, 0, 0, 0, 0, 0, 0,
             DIRECT_BUTTONS(0, "0000000010")),
    PAD_STEP("pad 0 button right thumb", 0, 0x0080, 0, 0, 0, 0, 0, 0,
             DIRECT_BUTTONS(0, "0000000001")),
    // The hat's eight directions. Two opposite ones cancel each other, and the middle is -1.
    PAD_STEP("pad 0 up", 0, 0x0001, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "0")),
    PAD_STEP("pad 0 up and right", 0, 0x0009, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "4500")),
    PAD_STEP("pad 0 right", 0, 0x0008, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "9000")),
    PAD_STEP("pad 0 right and down", 0, 0x000a, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "13500")),
    PAD_STEP("pad 0 down", 0, 0x0002, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "18000")),
    PAD_STEP("pad 0 down and left", 0, 0x0006, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "22500")),
    PAD_STEP("pad 0 left", 0, 0x0004, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "27000")),
    PAD_STEP("pad 0 left and up", 0, 0x0005, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "31500")),
    PAD_STEP("pad 0 up and down", 0, 0x0003, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "-1")),
    PAD_STEP("pad 0 up, down and right", 0, 0x000b, 0, 0, 0, 0, 0, 0, DIRECT_HAT(0, "9000")),
    // Every button at once fills the buffer that is too small.
    PAD_STEP("pad 0 every button", 0, 0xf3f0, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "1111111111")),
    // The triggers share an axis: the left one raises it, the right one lowers it, and both leave
    // it.
    PAD_STEP("pad 0 left trigger", 0, 0x0000, 255, 0, 0, 0, 0, 0,
             DIRECT_AXES(0, "32768", "32767", "65408", "32768", "32767", "0")),
    PAD_STEP("pad 0 left trigger, the smallest pull", 0, 0x0000, 1, 0, 0, 0, 0, 0,
             DIRECT_AXES(0, "32768", "32767", "32896", "32768", "32767", "0")),
    PAD_STEP("pad 0 right trigger", 0, 0x0000, 0, 255, 0, 0, 0, 0,
             DIRECT_AXES(0, "32768", "32767", "128", "32768", "32767", "0")),
    PAD_STEP("pad 0 right trigger, the smallest pull", 0, 0x0000, 0, 1, 0, 0, 0, 0,
             DIRECT_AXES(0, "32768", "32767", "32640", "32768", "32767", "0")),
    PAD_STEP("pad 0 left trigger more than the right one", 0, 0x0000, 128, 64, 0, 0, 0, 0,
             DIRECT_AXES(0, "32768", "32767", "40960", "32768", "32767", "0")),
    PAD_STEP("pad 0 both triggers", 0, 0x0000, 255, 255, 0, 0, 0, 0,
             DIRECT_AXES(0, "32768", "32767", "32768", "32768", "32767", "0")),
    // Each stick axis at both ends and one step beside its rest. Y grows downward. The device with
    // a
    // range from -1000 to 1000, a dead zone of 20% and a saturation of 80% has the last value.
    PAD_STEP("pad 0 left stick x at its low end", 0, 0x0000, 0, 0, -32768, 0, 0, 0,
             DIRECT_AXES(0, "0", "32767", "32768", "32768", "32767", "-1000")),
    PAD_STEP("pad 0 left stick x at its high end", 0, 0x0000, 0, 0, 32767, 0, 0, 0,
             DIRECT_AXES(0, "65535", "32767", "32768", "32768", "32767", "1000")),
    PAD_STEP("pad 0 left stick x half way", 0, 0x0000, 0, 0, 16384, 0, 0, 0,
             DIRECT_AXES(0, "49152", "32767", "32768", "32768", "32767", "500")),
    PAD_STEP("pad 0 left stick x half way back", 0, 0x0000, 0, 0, -16384, 0, 0, 0,
             DIRECT_AXES(0, "16384", "32767", "32768", "32768", "32767", "-500")),
    PAD_STEP("pad 0 left stick x at its saturation", 0, 0x0000, 0, 0, 26300, 0, 0, 0,
             DIRECT_AXES(0, "59068", "32767", "32768", "32768", "32767", "1000")),
    PAD_STEP("pad 0 left stick x in its dead zone", 0, 0x0000, 0, 0, 6000, 0, 0, 0,
             DIRECT_AXES(0, "38768", "32767", "32768", "32768", "32767", "0")),
    PAD_STEP("pad 0 left stick x one step above rest", 0, 0x0000, 0, 0, 1, 0, 0, 0,
             DIRECT_AXES(0, "32769", "32767", "32768", "32768", "32767", "0")),
    PAD_STEP("pad 0 left stick x one step below rest", 0, 0x0000, 0, 0, -1, 0, 0, 0,
             DIRECT_AXES(0, "32767", "32767", "32768", "32768", "32767", "0")),
    PAD_STEP("pad 0 left stick y at its low end", 0, 0x0000, 0, 0, 0, -32768, 0, 0,
             DIRECT_AXES(0, "32768", "65535", "32768", "32768", "32767", "0")),
    PAD_STEP("pad 0 left stick y at its high end", 0, 0x0000, 0, 0, 0, 32767, 0, 0,
             DIRECT_AXES(0, "32768", "0", "32768", "32768", "32767", "0")),
    PAD_STEP("pad 0 left stick y one step above rest", 0, 0x0000, 0, 0, 0, 1, 0, 0,
             DIRECT_AXES(0, "32768", "32766", "32768", "32768", "32767", "0")),
    PAD_STEP("pad 0 left stick y one step below rest", 0, 0x0000, 0, 0, 0, -1, 0, 0,
             DIRECT_AXES(0, "32768", "32768", "32768", "32768", "32767", "0")),
    PAD_STEP("pad 0 right stick x at its low end", 0, 0x0000, 0, 0, 0, 0, -32768, 0,
             DIRECT_AXES(0, "32768", "32767", "32768", "0", "32767", "0")),
    PAD_STEP("pad 0 right stick x at its high end", 0, 0x0000, 0, 0, 0, 0, 32767, 0,
             DIRECT_AXES(0, "32768", "32767", "32768", "65535", "32767", "0")),
    PAD_STEP("pad 0 right stick x one step above rest", 0, 0x0000, 0, 0, 0, 0, 1, 0,
             DIRECT_AXES(0, "32768", "32767", "32768", "32769", "32767", "0")),
    PAD_STEP("pad 0 right stick x one step below rest", 0, 0x0000, 0, 0, 0, 0, -1, 0,
             DIRECT_AXES(0, "32768", "32767", "32768", "32767", "32767", "0")),
    PAD_STEP("pad 0 right stick y at its low end", 0, 0x0000, 0, 0, 0, 0, 0, -32768,
             DIRECT_AXES(0, "32768", "32767", "32768", "32768", "65535", "0")),
    PAD_STEP("pad 0 right stick y at its high end", 0, 0x0000, 0, 0, 0, 0, 0, 32767,
             DIRECT_AXES(0, "32768", "32767", "32768", "32768", "0", "0")),
    PAD_STEP("pad 0 right stick y one step above rest", 0, 0x0000, 0, 0, 0, 0, 0, 1,
             DIRECT_AXES(0, "32768", "32767", "32768", "32768", "32766", "0")),
    PAD_STEP("pad 0 right stick y one step below rest", 0, 0x0000, 0, 0, 0, 0, 0, -1,
             DIRECT_AXES(0, "32768", "32767", "32768", "32768", "32768", "0")),
    PAD_STEP("pad 0 at rest", 0, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0000000000")),
    // Two pads at once: neither shows the state of the other.
    PAD_STEP("pad 0 holds y", 0, 0x8000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0001000000")),
    PAD_STEP("pad 1 connects", 1, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_COMES(1, "2")),
    PAD_STEP("pad 1 button x", 1, 0x4000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(1, "0010000000")),
    PAD_STEP("pad 0 lets go of y", 0, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0000000000")),
    // All four slots.
    PAD_STEP("pad 2 connects", 2, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_COMES(2, "3")),
    PAD_STEP("pad 3 connects", 3, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_COMES(3, "4")),
    PAD_STEP("pad 3 button b", 3, 0x2000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(3, "0100000000")),
    PAD_STEP("pad 2 button a", 2, 0x1000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(2, "1000000000")),
    // Pad 1 leaves with X held and comes back with A held: the objects that the program kept find
    // it
    // again and show its state at once.
    PAD_GONE_STEP("pad 1 leaves with x held", 1, DIRECT_LOST(1, "3")),
    PAD_STEP("pad 1 comes back with a held", 1, 0x1000, 0, 0, 0, 0, 0, 0, DIRECT_BACK(1, "4"),
             DIRECT_BUTTONS(1, "1000000000")),
    PAD_STEP("pad 1 no button", 1, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(1, "0000000000")),
    // Every pad leaves, and one comes back to the empty lists.
    PAD_STEP("pad 3 no button", 3, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(3, "0000000000")),
    PAD_STEP("pad 2 no button", 2, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(2, "0000000000")),
    PAD_GONE_STEP("pad 3 leaves", 3, DIRECT_LOST(3, "3")),
    PAD_GONE_STEP("pad 0 leaves", 0, DIRECT_LOST(0, "2")),
    PAD_GONE_STEP("pad 2 leaves", 2, DIRECT_LOST(2, "1")),
    PAD_GONE_STEP("pad 1 leaves", 1, DIRECT_LOST(1, "0")),
    PAD_STEP("pad 0 comes back", 0, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BACK(0, "1")),
    PAD_STEP("pad 0 button a again", 0, 0x1000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "1000000000")),
    PAD_STEP("pad 0 no button again", 0, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "0000000000")),
    PAD_GONE_STEP("pad 0 leaves again", 0, DIRECT_LOST(0, "0")),
};

// A gamepad that a game sees through XInput and through DirectInput, a second one that comes and
// goes, and one that is left at the end. Every way to tell that they are the same plays it.
static const pp_input_step_t k_one_pad[] = {
    PAD_STEP("pad 0 connects", 0, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_COMES(0, "1")),
    PAD_STEP("pad 1 connects", 1, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_COMES(1, "2")),
    PAD_GONE_STEP("pad 1 leaves", 1, DIRECT_LOST(1, "1")),
    PAD_STEP("pad 1 comes back", 1, 0x0000, 0, 0, 0, 0, 0, 0, DIRECT_BACK(1, "2")),
    PAD_GONE_STEP("pad 1 leaves again", 1, DIRECT_LOST(1, "1")),
    PAD_STEP("pad 0 button a", 0, 0x1000, 0, 0, 0, 0, 0, 0, DIRECT_BUTTONS(0, "1000000000")),
};

// joyGetPosEx of winmm.dll, which stands on DirectInput: R is the right stick's Y and U its X.
#define JOYSTICK(slot, x, y, z, r, u, hat, buttons)                                                \
    "input: joystick " #slot " x=" x " y=" y " z=" z " r=" r " u=" u " v=0 hat=" hat               \
    " buttons=" buttons

static const pp_input_step_t k_joysticks[] = {
    PAD_STEP("joystick 0 connects", 0, 0x0000, 0, 0, 0, 0, 0, 0, "input: joystick 0 found",
             JOYSTICK(0, "32768", "32767", "32768", "32767", "32768", "65535", "000")),
    PAD_STEP("joystick 0 every button", 0, 0xf3f0, 0, 0, 0, 0, 0, 0,
             JOYSTICK(0, "32768", "32767", "32768", "32767", "32768", "65535", "3ff")),
    PAD_STEP("joystick 0 button b", 0, 0x2000, 0, 0, 0, 0, 0, 0,
             JOYSTICK(0, "32768", "32767", "32768", "32767", "32768", "65535", "002")),
    PAD_STEP("joystick 0 up", 0, 0x0001, 0, 0, 0, 0, 0, 0,
             JOYSTICK(0, "32768", "32767", "32768", "32767", "32768", "0", "000")),
    PAD_STEP("joystick 0 left and up", 0, 0x0005, 0, 0, 0, 0, 0, 0,
             JOYSTICK(0, "32768", "32767", "32768", "32767", "32768", "31500", "000")),
    PAD_STEP("joystick 0 left trigger", 0, 0x0000, 255, 0, 0, 0, 0, 0,
             JOYSTICK(0, "32768", "32767", "65408", "32767", "32768", "65535", "000")),
    PAD_STEP("joystick 0 right trigger", 0, 0x0000, 0, 255, 0, 0, 0, 0,
             JOYSTICK(0, "32768", "32767", "128", "32767", "32768", "65535", "000")),
    PAD_STEP("joystick 0 every axis at its low end", 0, 0x0000, 0, 0, -32768, -32768, -32768,
             -32768, JOYSTICK(0, "0", "65535", "32768", "65535", "0", "65535", "000")),
    PAD_STEP("joystick 0 every axis at its high end", 0, 0x0000, 0, 0, 32767, 32767, 32767, 32767,
             JOYSTICK(0, "65535", "0", "32768", "0", "65535", "65535", "000")),
    PAD_STEP("joystick 0 left stick to the right", 0, 0x0000, 0, 0, 32767, 0, 0, 0,
             JOYSTICK(0, "65535", "32767", "32768", "32767", "32768", "65535", "000")),
    PAD_STEP("joystick 0 left stick down", 0, 0x0000, 0, 0, 0, -32768, 0, 0,
             JOYSTICK(0, "32768", "65535", "32768", "32767", "32768", "65535", "000")),
    PAD_STEP("joystick 0 right stick to the right", 0, 0x0000, 0, 0, 0, 0, 32767, 0,
             JOYSTICK(0, "32768", "32767", "32768", "32767", "65535", "65535", "000")),
    PAD_STEP("joystick 0 right stick down", 0, 0x0000, 0, 0, 0, 0, 0, -32768,
             JOYSTICK(0, "32768", "32767", "32768", "65535", "32768", "65535", "000")),
    PAD_STEP("joystick 1 connects with a held", 1, 0x1000, 0, 0, 0, 0, 0, 0,
             "input: joystick 1 found",
             JOYSTICK(1, "32768", "32767", "32768", "32767", "32768", "65535", "001")),
    PAD_GONE_STEP("joystick 0 leaves", 0, "input: joystick 0 gone, code 167"),
    PAD_STEP("joystick 0 comes back", 0, 0x4000, 0, 0, 0, 0, 0, 0, "input: joystick 0 back",
             JOYSTICK(0, "32768", "32767", "32768", "32767", "32768", "65535", "004")),
    PAD_GONE_STEP("joystick 1 leaves", 1, "input: joystick 1 gone, code 167"),
    PAD_GONE_STEP("joystick 0 leaves again", 0, "input: joystick 0 gone, code 167"),
};

// --- The script of kill_in_input_drain -----------------------------------------------------
//
// The steps of the case "kill_in_input_drain", which tests/win32/programs/proc_input.c answers: it
// asks for the input of each step with the last line of the step before. Its windows cover the
// monitor, and the process that asks has the foreground. The parent prints its keys alone, and
// every other line says what became of a child. The step of the first child has one move, whose
// delay in the statistics is the time that the program lets the child block.

// The key for which the parent waits after the end of a child, or at the start, and the line with
// which it asks for the next input.
#define DRAIN_KEY(letter, usage, vk, scan, ...)                                                    \
    {.name = "key " letter,                                                                        \
     .kind = PP_INPUT_STEP_DEVICE,                                                                 \
     .events = {KEY_TAP(usage)},                                                                   \
     .lines = LINES(KEY_DOWN_LINE(vk, scan), KEY_UP_LINE(vk, scan), __VA_ARGS__)}
// The moves in which a child is ended.
#define DRAIN_MOVES(number)                                                                        \
    {.name = "moves for child " number,                                                            \
     .kind = PP_INPUT_STEP_MOVES,                                                                  \
     .lines =                                                                                      \
         LINES("input: child " number " was terminated", "input: the parent waits for input")}

static const pp_input_step_t k_drain[] = {
    DRAIN_KEY("a", USAGE_A, "41", "01e", "input: a child waits for input"),
    {
        .name = "one move for the child that blocks",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(16, 0)},
        .lines =
            {
                "input: the child was terminated in its window procedure",
                "input: the parent waits for input",
            },
    },
    DRAIN_KEY("b", USAGE_B, "42", "030", "input: child 1 takes input"),
    DRAIN_MOVES("1"),
    DRAIN_KEY("c", USAGE_C, "43", "02e", "input: child 2 takes input"),
    DRAIN_MOVES("2"),
    DRAIN_KEY("d", USAGE_D, "44", "020", "input: child 3 takes input"),
    DRAIN_MOVES("3"),
    DRAIN_KEY("e", USAGE_E, "45", "012", "input: child 4 takes input"),
    DRAIN_MOVES("4"),
    DRAIN_KEY("f", USAGE_F, "46", "021", "input: child 5 takes input"),
    DRAIN_MOVES("5"),
    {
        .name = "key g",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {KEY_TAP(USAGE_G)},
        .lines = {KEY_DOWN_LINE("47", "022"), KEY_UP_LINE("47", "022")},
    },
};

size_t pp_input_drain_count(void) { return sizeof k_drain / sizeof k_drain[0]; }

const pp_input_step_t *pp_input_drain_step(size_t index) {
    if (index >= pp_input_drain_count()) {
        return NULL;
    }
    return &k_drain[index];
}

void pp_input_drain_move(size_t index, pp_input_event_t *event) {
    const bool back = (index / PP_INPUT_DRAIN_TURN) % 2U != 0U;
    *event = (pp_input_event_t){
        .struct_size = EVENT_SIZE,
        .kind = PP_INPUT_MOUSE_MOVE,
        .x = back ? -1 : 1,
    };
}

// --- The text ------------------------------------------------------------------------------
//
// The steps of the case "input_text": one character each, as Paneport types the text of the phone's
// keyboard (docs/design/input.md section 7.1), with Shift down before the key and up after it. The
// text is every printable ASCII character in order, then Tab, Backspace and Return. The program
// runs with --no-raw, so a step makes the messages of its keys and the WM_CHAR alone. The keys go
// down and up in one batch, as above; the app's own spacing is tested in Paneport.Core.Tests, which
// also reads the rows below and holds their usages to the app's table, so a row keeps its form: the
// usage, the virtual key, the scan code and the character.

#define TYPE_STEP(usage, vk, scan, character)                                                      \
    {                                                                                              \
        .name = "character " character, .kind = PP_INPUT_STEP_DEVICE, .events = {KEY_TAP(usage)},  \
        .lines = {KEY_DOWN_LINE(vk, scan), "input: char " character, KEY_UP_LINE(vk, scan)}        \
    }
#define TYPE_SHIFTED_STEP(usage, vk, scan, character)                                              \
    {                                                                                              \
        .name = "character " character, .kind = PP_INPUT_STEP_DEVICE,                              \
        .events = {KEY_DOWN(USAGE_LEFT_SHIFT), KEY_TAP(usage), KEY_UP(USAGE_LEFT_SHIFT)},          \
        .lines = {KEY_DOWN_LINE("10", "02a"), KEY_DOWN_LINE(vk, scan), "input: char " character,   \
                  KEY_UP_LINE(vk, scan), KEY_UP_LINE("10", "02a")}                                 \
    }

static const pp_input_step_t k_text[] = {
    TYPE_STEP(0x2c, "20", "039", "0020"),         TYPE_SHIFTED_STEP(0x1e, "31", "002", "0021"),
    TYPE_SHIFTED_STEP(0x34, "de", "028", "0022"), TYPE_SHIFTED_STEP(0x20, "33", "004", "0023"),
    TYPE_SHIFTED_STEP(0x21, "34", "005", "0024"), TYPE_SHIFTED_STEP(0x22, "35", "006", "0025"),
    TYPE_SHIFTED_STEP(0x24, "37", "008", "0026"), TYPE_STEP(0x34, "de", "028", "0027"),
    TYPE_SHIFTED_STEP(0x26, "39", "00a", "0028"), TYPE_SHIFTED_STEP(0x27, "30", "00b", "0029"),
    TYPE_SHIFTED_STEP(0x25, "38", "009", "002a"), TYPE_SHIFTED_STEP(0x2e, "bb", "00d", "002b"),
    TYPE_STEP(0x36, "bc", "033", "002c"),         TYPE_STEP(0x2d, "bd", "00c", "002d"),
    TYPE_STEP(0x37, "be", "034", "002e"),         TYPE_STEP(0x38, "bf", "035", "002f"),
    TYPE_STEP(0x27, "30", "00b", "0030"),         TYPE_STEP(0x1e, "31", "002", "0031"),
    TYPE_STEP(0x1f, "32", "003", "0032"),         TYPE_STEP(0x20, "33", "004", "0033"),
    TYPE_STEP(0x21, "34", "005", "0034"),         TYPE_STEP(0x22, "35", "006", "0035"),
    TYPE_STEP(0x23, "36", "007", "0036"),         TYPE_STEP(0x24, "37", "008", "0037"),
    TYPE_STEP(0x25, "38", "009", "0038"),         TYPE_STEP(0x26, "39", "00a", "0039"),
    TYPE_SHIFTED_STEP(0x33, "ba", "027", "003a"), TYPE_STEP(0x33, "ba", "027", "003b"),
    TYPE_SHIFTED_STEP(0x36, "bc", "033", "003c"), TYPE_STEP(0x2e, "bb", "00d", "003d"),
    TYPE_SHIFTED_STEP(0x37, "be", "034", "003e"), TYPE_SHIFTED_STEP(0x38, "bf", "035", "003f"),
    TYPE_SHIFTED_STEP(0x1f, "32", "003", "0040"), TYPE_SHIFTED_STEP(0x04, "41", "01e", "0041"),
    TYPE_SHIFTED_STEP(0x05, "42", "030", "0042"), TYPE_SHIFTED_STEP(0x06, "43", "02e", "0043"),
    TYPE_SHIFTED_STEP(0x07, "44", "020", "0044"), TYPE_SHIFTED_STEP(0x08, "45", "012", "0045"),
    TYPE_SHIFTED_STEP(0x09, "46", "021", "0046"), TYPE_SHIFTED_STEP(0x0a, "47", "022", "0047"),
    TYPE_SHIFTED_STEP(0x0b, "48", "023", "0048"), TYPE_SHIFTED_STEP(0x0c, "49", "017", "0049"),
    TYPE_SHIFTED_STEP(0x0d, "4a", "024", "004a"), TYPE_SHIFTED_STEP(0x0e, "4b", "025", "004b"),
    TYPE_SHIFTED_STEP(0x0f, "4c", "026", "004c"), TYPE_SHIFTED_STEP(0x10, "4d", "032", "004d"),
    TYPE_SHIFTED_STEP(0x11, "4e", "031", "004e"), TYPE_SHIFTED_STEP(0x12, "4f", "018", "004f"),
    TYPE_SHIFTED_STEP(0x13, "50", "019", "0050"), TYPE_SHIFTED_STEP(0x14, "51", "010", "0051"),
    TYPE_SHIFTED_STEP(0x15, "52", "013", "0052"), TYPE_SHIFTED_STEP(0x16, "53", "01f", "0053"),
    TYPE_SHIFTED_STEP(0x17, "54", "014", "0054"), TYPE_SHIFTED_STEP(0x18, "55", "016", "0055"),
    TYPE_SHIFTED_STEP(0x19, "56", "02f", "0056"), TYPE_SHIFTED_STEP(0x1a, "57", "011", "0057"),
    TYPE_SHIFTED_STEP(0x1b, "58", "02d", "0058"), TYPE_SHIFTED_STEP(0x1c, "59", "015", "0059"),
    TYPE_SHIFTED_STEP(0x1d, "5a", "02c", "005a"), TYPE_STEP(0x2f, "db", "01a", "005b"),
    TYPE_STEP(0x31, "dc", "02b", "005c"),         TYPE_STEP(0x30, "dd", "01b", "005d"),
    TYPE_SHIFTED_STEP(0x23, "36", "007", "005e"), TYPE_SHIFTED_STEP(0x2d, "bd", "00c", "005f"),
    TYPE_STEP(0x35, "c0", "029", "0060"),         TYPE_STEP(0x04, "41", "01e", "0061"),
    TYPE_STEP(0x05, "42", "030", "0062"),         TYPE_STEP(0x06, "43", "02e", "0063"),
    TYPE_STEP(0x07, "44", "020", "0064"),         TYPE_STEP(0x08, "45", "012", "0065"),
    TYPE_STEP(0x09, "46", "021", "0066"),         TYPE_STEP(0x0a, "47", "022", "0067"),
    TYPE_STEP(0x0b, "48", "023", "0068"),         TYPE_STEP(0x0c, "49", "017", "0069"),
    TYPE_STEP(0x0d, "4a", "024", "006a"),         TYPE_STEP(0x0e, "4b", "025", "006b"),
    TYPE_STEP(0x0f, "4c", "026", "006c"),         TYPE_STEP(0x10, "4d", "032", "006d"),
    TYPE_STEP(0x11, "4e", "031", "006e"),         TYPE_STEP(0x12, "4f", "018", "006f"),
    TYPE_STEP(0x13, "50", "019", "0070"),         TYPE_STEP(0x14, "51", "010", "0071"),
    TYPE_STEP(0x15, "52", "013", "0072"),         TYPE_STEP(0x16, "53", "01f", "0073"),
    TYPE_STEP(0x17, "54", "014", "0074"),         TYPE_STEP(0x18, "55", "016", "0075"),
    TYPE_STEP(0x19, "56", "02f", "0076"),         TYPE_STEP(0x1a, "57", "011", "0077"),
    TYPE_STEP(0x1b, "58", "02d", "0078"),         TYPE_STEP(0x1c, "59", "015", "0079"),
    TYPE_STEP(0x1d, "5a", "02c", "007a"),         TYPE_SHIFTED_STEP(0x2f, "db", "01a", "007b"),
    TYPE_SHIFTED_STEP(0x31, "dc", "02b", "007c"), TYPE_SHIFTED_STEP(0x30, "dd", "01b", "007d"),
    TYPE_SHIFTED_STEP(0x35, "c0", "029", "007e"), TYPE_STEP(0x2b, "09", "00f", "0009"),
    TYPE_STEP(0x2a, "08", "00e", "0008"),         TYPE_STEP(0x28, "0d", "01c", "000d"),
};

size_t pp_input_text_count(void) { return sizeof k_text / sizeof k_text[0]; }

const pp_input_step_t *pp_input_text_step(size_t index) {
    if (index >= pp_input_text_count()) {
        return NULL;
    }
    return &k_text[index];
}

// --- The touches of small_window.exe -------------------------------------------------------
//
// The driver shows the client area of a window that covers a part of the monitor as large as fits,
// in its own shape and centered, and takes touches and the pointer by the same picture
// (docs/design/display-driver.md section 6). On the monitor of 1024x512, whose layer is twice as
// wide as high:
//
//   640x360   in a drawable of 720x360, from x 40 to 680
//   256x384   in a drawable of 768x384, from x 256 to 512
//   1024x512  the whole drawable
//
// A position p of 65536 across is the pixel p * 720 / 65536 - 40 of the first and
// p * 768 / 65536 - 256 of the second, cut down to a whole one, and one beside the picture is the
// nearest pixel of its edge.
//
// The points of PP_LAYER_POINTS are the center, those a sixteenth from each corner, and those a
// thirty-second from the middle of the left, the right, the top and the bottom edge. In the first
// picture those at the corners are 5 pixels inside, in its border of 8.

const uint8_t pp_input_window_border[3] = {240U, 220U, 40U};
const uint8_t pp_input_window_box[3] = {40U, 200U, 220U};

// The box is at 200, 60 with 240x200 in the client area of 640x360, which starts at 40 of the 720
// pixels that the drawable is wide. The far box is at 600, 300 with 240x120, which lies partly
// outside that drawable, so the layer shows the 840x420 around both. The drawable has the screen's
// size then, and the program's picture the first 780x439 of it.
static const double k_box_place[4] = {240.0 / 720.0, 60.0 / 360.0, 240.0 / 720.0, 200.0 / 360.0};
static const double k_far_box_place[4] = {
    600.0 / 840.0,
    300.0 / 420.0,
    240.0 / 840.0,
    120.0 / 420.0,
};

static const pp_input_picture_t k_small = {
    .width = 720U,
    .height = 360U,
    .points = "ibbbbkkii",
    .inside = {200U, 60U, 40U},
};
static const pp_input_picture_t k_small_with_box = {
    .width = 720U,
    .height = 360U,
    .points = "ibbbbkkii",
    .inside = {200U, 60U, 40U},
    .box = k_box_place,
};
static const pp_input_picture_t k_small_with_far_box = {
    .width = 1024U,
    .height = 512U,
    .points = "iikkkikik",
    .inside = {200U, 60U, 40U},
    .box = k_far_box_place,
};
static const pp_input_picture_t k_tall = {
    .width = 768U,
    .height = 384U,
    .points = "ikkkkkkii",
    .inside = {40U, 160U, 90U},
};
static const pp_input_picture_t k_full = {
    .width = 1024U,
    .height = 512U,
    .points = "iiiiiiiii",
    .inside = {60U, 90U, 200U},
};

#define LEFT_LINES(x, y)                                                                           \
    "input: button left down x=" x " y=" y, "input: button left up x=" x " y=" y
#define BOX_LINES(x, y)                                                                            \
    "input: box button left down x=" x " y=" y, "input: box button left up x=" x " y=" y

// A touch: the pointer goes to the place, and the left button goes down and up there.
#define TOUCH_STEP(step_name, x_position, y_position, shown, ...)                                  \
    {.name = (step_name),                                                                          \
     .kind = PP_INPUT_STEP_DEVICE,                                                                 \
     .events = {POSITION(x_position, y_position), BUTTON_DOWN(PP_MOUSE_LEFT),                      \
                BUTTON_UP(PP_MOUSE_LEFT)},                                                         \
     .lines = LINES(__VA_ARGS__),                                                                  \
     .picture = (shown)}
// A click of the right button where the pointer is, which starts the program's next stage.
#define STAGE_STEP(step_name, shown, line)                                                         \
    {.name = (step_name),                                                                          \
     .kind = PP_INPUT_STEP_DEVICE,                                                                 \
     .events = {BUTTON_DOWN(PP_MOUSE_RIGHT), BUTTON_UP(PP_MOUSE_RIGHT)},                           \
     .lines = LINES(line),                                                                         \
     .picture = (shown)}

static const pp_input_step_t k_window[] = {
    TOUCH_STEP("the middle", 32768, 32768, &k_small, LEFT_LINES("320", "180")),
    TOUCH_STEP("the top left corner", 4000, 500, &k_small, LEFT_LINES("3", "2")),
    TOUCH_STEP("the bottom right corner", 61500, 65000, &k_small, LEFT_LINES("635", "357")),
    TOUCH_STEP("left of the picture", 1000, 16384, &k_small, LEFT_LINES("0", "90")),
    TOUCH_STEP("right of the picture", 65535, 49152, &k_small, LEFT_LINES("639", "270")),
    {
        .name = "a drag that leaves the picture",
        .kind = PP_INPUT_STEP_DEVICE,
        .events =
            {
                POSITION(32768, 32768),
                BUTTON_DOWN(PP_MOUSE_LEFT),
                POSITION(100, 32768),
                BUTTON_UP(PP_MOUSE_LEFT),
            },
        .lines =
            {
                "input: button left down x=320 y=180",
                "input: button left up x=0 y=180",
            },
        .picture = &k_small,
    },
    TOUCH_STEP("near the left edge", 4597, 32768, &k_small, LEFT_LINES("10", "180")),
    {
        // The move of a mouse, which has no place in the layer, must not leave the picture either.
        .name = "a mouse move past the left edge",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(-60, 0), BUTTON_DOWN(PP_MOUSE_LEFT), BUTTON_UP(PP_MOUSE_LEFT)},
        .lines = {LEFT_LINES("0", "180")},
        .picture = &k_small,
    },
    STAGE_STEP("a box above the window", &k_small_with_box, "input: box shown"),
    TOUCH_STEP("the box", 32768, 32768, &k_small_with_box, BOX_LINES("120", "120")),
    TOUCH_STEP("beside the box", 4000, 500, &k_small_with_box, LEFT_LINES("3", "2")),
    STAGE_STEP("the box closes", &k_small, "input: box closed"),
    STAGE_STEP("a box that stands out", &k_small_with_far_box, "input: far box shown"),
    TOUCH_STEP("the box that stands out", 56175, 56175, &k_small_with_far_box,
               BOX_LINES("120", "60")),
    TOUCH_STEP("the picture beside it", 7841, 7880, &k_small_with_far_box, LEFT_LINES("100", "50")),
    TOUCH_STEP("between the two", 7841, 62492, &k_small_with_far_box, LEFT_LINES("100", "359")),
    {
        // The mouse drags 60 pixels down, below the window and beside the box, and lets go there.
        // The press is a step of its own: Wine picks the window of a release when it comes, and
        // only a program that has seen the press holds the mouse by then.
        .name = "a mouse button held in the window",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {POSITION(7841, 53131), BUTTON_DOWN(PP_MOUSE_LEFT)},
        .lines = {"input: button left down x=100 y=340"},
        .picture = &k_small_with_far_box,
    },
    {
        .name = "a mouse let go between the two",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {MOVE(0, 60), BUTTON_UP(PP_MOUSE_LEFT)},
        .lines = {"input: button left up x=100 y=400"},
        .picture = &k_small_with_far_box,
    },
    // The click starts where the button came up, and goes to the window, which is nearer.
    STAGE_STEP("that box closes", &k_small, "input: box closed"),
    STAGE_STEP("another size", &k_tall, "input: window 256x384"),
    TOUCH_STEP("the middle of the tall window", 32768, 32768, &k_tall, LEFT_LINES("128", "192")),
    TOUCH_STEP("the corner of the tall window", 22059, 597, &k_tall, LEFT_LINES("2", "3")),
    TOUCH_STEP("left of the tall window", 5000, 32768, &k_tall, LEFT_LINES("0", "192")),
    STAGE_STEP("the whole monitor", &k_full, "input: window 1024x512"),
    {
        .name = "a place on the whole monitor",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {AT(100, 50), BUTTON_DOWN(PP_MOUSE_LEFT), BUTTON_UP(PP_MOUSE_LEFT)},
        .lines = {LEFT_LINES("100", "50")},
        .picture = &k_full,
    },
    STAGE_STEP("the small window again", &k_small, "input: window 640x360"),
    TOUCH_STEP("its middle", 32768, 32768, &k_small, LEFT_LINES("320", "180")),
};

// --- The touches of screen_sizes.exe -------------------------------------------------------
//
// The program switches the monitor of the phone, 2622x1206, to modes of other shapes, which the
// driver shows in their own shape, as large as fits and centered
// (docs/design/display-driver.md section 6):
//
//   640x480    in a drawable of 1044x480, from x 202 to 842
//   1280x720   in a drawable of 1565x720, from about x 142.5 to 1422.5
//   2622x1206  the whole drawable
//
// A position p of 65536 across is the pixel p * w / 65536 - s of the mode, with w the drawable's
// exact width, 1043.58 and 1565.37, and s the black at its left, half of what the mode leaves of
// w; down it is p * h / 65536 of the mode's height h. Both are cut down to a whole pixel, and a
// place beside the picture is the nearest pixel of its edge. The positions below give their pixel
// with the exact width and with the drawable's whole one.
//
// Of a picture of 640x480 only the column in the middle is at points of PP_LAYER_POINTS. The top
// and the bottom one of them are in the upper and the lower border, in its mark, which is there
// only while the picture lies in the middle. The pictures of DirectDraw are four quadrants, which
// the quarters show; their borders lie on the middle column, which is not checked.

static const pp_input_picture_t k_sizes_windows = {
    .width = 1044U,
    .height = 480U,
    .points = "ikkkkkkmm",
    .inside = {200U, 60U, 40U},
};
static const pp_input_picture_t k_sizes_depths = {
    .width = 1044U,
    .height = 480U,
    .points = "ikkkkkkmm",
    .inside = {40U, 160U, 90U},
};
static const pp_input_picture_t k_sizes_swapchain = {
    .width = 1565U,
    .height = 720U,
    .points = "ikkkkkkmm",
    .inside = {60U, 90U, 200U},
};
static const uint8_t k_sizes_colors_16[PP_LAYER_QUARTERS][3] = {
    {255U, 0U, 0U},
    {0U, 255U, 0U},
    {0U, 0U, 255U},
    {255U, 255U, 255U},
};
static const uint8_t k_sizes_colors_8[PP_LAYER_QUARTERS][3] = {
    {240U, 160U, 0U},
    {0U, 144U, 96U},
    {96U, 48U, 192U},
    {208U, 208U, 208U},
};
static const pp_input_picture_t k_sizes_ddraw_16 = {
    .width = 1044U,
    .height = 480U,
    .points = ".kkkkkk..",
    .quarters = k_sizes_colors_16,
};
static const pp_input_picture_t k_sizes_ddraw_8 = {
    .width = 1044U,
    .height = 480U,
    .points = ".kkkkkk..",
    .quarters = k_sizes_colors_8,
};
static const pp_input_picture_t k_sizes_back = {
    .width = 2622U,
    .height = 1206U,
    .points = "iiiiiiimm",
    .inside = {170U, 70U, 160U},
};

static const pp_input_step_t k_screen_sizes[] = {
    TOUCH_STEP("the middle of 640x480", 32799, 32836, &k_sizes_windows, LEFT_LINES("320", "240")),
    TOUCH_STEP("its top left corner", 12896, 342, &k_sizes_windows, LEFT_LINES("3", "2")),
    TOUCH_STEP("its bottom right corner", 52640, 65195, &k_sizes_windows, LEFT_LINES("636", "477")),
    TOUCH_STEP("the black at its left", 1000, 16384, &k_sizes_windows, LEFT_LINES("0", "120")),
    TOUCH_STEP("the black at its right", 65000, 49152, &k_sizes_windows, LEFT_LINES("639", "360")),
    STAGE_STEP("16 and 8 bits", &k_sizes_depths, "input: shown depths"),
    STAGE_STEP("a swapchain in full screen", &k_sizes_swapchain, "input: shown swapchain"),
    TOUCH_STEP("the middle of 1280x720", 32778, 32814, &k_sizes_swapchain,
               LEFT_LINES("640", "360")),
    TOUCH_STEP("the top left corner of 1280x720", 6107, 228, &k_sizes_swapchain,
               LEFT_LINES("3", "2")),
    TOUCH_STEP("the black beside 1280x720", 1000, 16384, &k_sizes_swapchain,
               LEFT_LINES("0", "180")),
    STAGE_STEP("DirectDraw with 16 bits", &k_sizes_ddraw_16, "input: shown ddraw 16"),
    TOUCH_STEP("the middle of DirectDraw's mode", 32799, 32836, &k_sizes_ddraw_16,
               LEFT_LINES("320", "240")),
    TOUCH_STEP("the black beside DirectDraw's mode", 65000, 49152, &k_sizes_ddraw_16,
               LEFT_LINES("639", "360")),
    STAGE_STEP("DirectDraw with 8 bits", &k_sizes_ddraw_8, "input: shown ddraw 8"),
    STAGE_STEP("the monitor's own size", &k_sizes_back, "input: shown back"),
    // Where the black was beside the other modes.
    TOUCH_STEP("near the left edge of the monitor", 1012, 16439, &k_sizes_back,
               LEFT_LINES("40", "302")),
    TOUCH_STEP("the middle of the monitor", 32780, 32795, &k_sizes_back, LEFT_LINES("1311", "603")),
};

// --- The close of closing.exe --------------------------------------------------------------
//
// Alt+F4, as "Quit game" of the app presses it. The four events go out in one batch: the program
// closes at the press of F4 and may be gone before the releases, which the host takes all the same.

static const pp_input_step_t k_close[] = {
    {
        .name = "alt and f4",
        .kind = PP_INPUT_STEP_DEVICE,
        .events =
            {
                KEY_DOWN(USAGE_LEFT_ALT),
                KEY_DOWN(USAGE_F4),
                KEY_UP(USAGE_F4),
                KEY_UP(USAGE_LEFT_ALT),
            },
        .lines =
            {
                "input: asked to close",
                "input: the save is written",
                "input: the registry value is written",
            },
    },
};

size_t pp_input_screen_sizes_count(void) {
    return sizeof k_screen_sizes / sizeof k_screen_sizes[0];
}

const pp_input_step_t *pp_input_screen_sizes_step(size_t index) {
    if (index >= pp_input_screen_sizes_count()) {
        return NULL;
    }
    return &k_screen_sizes[index];
}

size_t pp_input_close_count(void) { return sizeof k_close / sizeof k_close[0]; }

const pp_input_step_t *pp_input_close_step(size_t index) {
    if (index >= pp_input_close_count()) {
        return NULL;
    }
    return &k_close[index];
}

size_t pp_input_window_count(void) { return sizeof k_window / sizeof k_window[0]; }

const pp_input_step_t *pp_input_window_step(size_t index) {
    if (index >= pp_input_window_count()) {
        return NULL;
    }
    return &k_window[index];
}

size_t pp_input_smoke_count(void) { return sizeof k_smoke / sizeof k_smoke[0]; }

const pp_input_step_t *pp_input_smoke_step(size_t index) {
    if (index >= pp_input_smoke_count()) {
        return NULL;
    }
    return &k_smoke[index];
}

size_t pp_input_gaming_count(void) { return sizeof k_gaming / sizeof k_gaming[0]; }

const pp_input_step_t *pp_input_gaming_step(size_t index) {
    if (index >= pp_input_gaming_count()) {
        return NULL;
    }
    return &k_gaming[index];
}

size_t pp_input_direct_count(void) { return sizeof k_direct / sizeof k_direct[0]; }

const pp_input_step_t *pp_input_direct_step(size_t index) {
    if (index >= pp_input_direct_count()) {
        return NULL;
    }
    return &k_direct[index];
}

size_t pp_input_one_pad_count(void) { return sizeof k_one_pad / sizeof k_one_pad[0]; }

const pp_input_step_t *pp_input_one_pad_step(size_t index) {
    if (index >= pp_input_one_pad_count()) {
        return NULL;
    }
    return &k_one_pad[index];
}

size_t pp_input_joysticks_count(void) { return sizeof k_joysticks / sizeof k_joysticks[0]; }

const pp_input_step_t *pp_input_joysticks_step(size_t index) {
    if (index >= pp_input_joysticks_count()) {
        return NULL;
    }
    return &k_joysticks[index];
}

size_t pp_input_script_count(void) { return sizeof k_script / sizeof k_script[0]; }

const pp_input_step_t *pp_input_script_step(size_t index) {
    if (index >= pp_input_script_count()) {
        return NULL;
    }
    return &k_script[index];
}

size_t pp_input_step_event_count(const pp_input_step_t *step) {
    size_t count = 0U;
    while (count < PP_INPUT_STEP_MAX_EVENTS && step->events[count].kind != 0U) {
        count++;
    }
    return count;
}

size_t pp_input_step_line_count(const pp_input_step_t *step) {
    size_t count = 0U;
    while (count < PP_INPUT_STEP_MAX_LINES && step->lines[count] != NULL) {
        count++;
    }
    return count;
}

// --- The scripts of the check program ------------------------------------------------------
//
// gamecheck_test.exe --lit reads each picture back and prints the names of all that is lit whenever
// that changes (tests/win32/gamecheck/watched.h), so each step changes one thing, and its line is
// the whole list. A notch of the wheel and a motion stay lit for a quarter of a second
// (TRACKER_MOMENT_MS of src/guest/gamecheck/tracker.h), so their steps have a second line. The
// names are those of tests/win32/gamecheck/gamecheck_test.c, and a key's number is its scan code,
// with 0x100 for the second set. The pointer stands at pixels of the monitor, where no part lies.

#define CHECK_STEP(step_name, event, ...)                                                          \
    {.name = (step_name),                                                                          \
     .kind = PP_INPUT_STEP_DEVICE,                                                                 \
     .events = {event},                                                                            \
     .lines = LINES(__VA_ARGS__)}

// A key goes down and lights alone, and goes up and is dark again.
#define CHECK_KEY(usage, scan)                                                                     \
    CHECK_STEP("key " scan " down", KEY_DOWN(usage), "input: lit key " scan),                      \
        CHECK_STEP("key " scan " up", KEY_UP(usage), "input: lit nothing")

// A state of the gamepad in slot 0, and the names that are lit then.
#define CHECK_PAD(step_name, buttons, left, right, lx, ly, rx, ry, names)                          \
    PAD_STEP(step_name, 0, buttons, left, right, lx, ly, rx, ry, "input: lit " names)

// A button of the gamepad, which is drawn alone beside the lamp of its slot.
#define CHECK_PAD_BUTTON(button_name, bit)                                                         \
    CHECK_PAD(button_name, bit, 0, 0, 0, 0, 0, 0, button_name ", slot 1")

// A button of the mouse at the pointer, which is at 864 384.
#define CHECK_BUTTON(button, button_name)                                                          \
    CHECK_STEP(button_name " down", BUTTON_DOWN(button),                                           \
               "input: lit slot 1, " button_name ", pointer held 864,384"),                        \
        CHECK_STEP(button_name " up", BUTTON_UP(button), "input: lit slot 1, pointer 864,384")

// A notch of a wheel, which lights for a moment.
#define CHECK_WHEEL(horizontal, vertical, way)                                                     \
    CHECK_STEP("wheel " way, WHEEL(horizontal, vertical),                                          \
               "input: lit slot 1, wheel " way ", pointer 864,384",                                \
               "input: lit slot 1, pointer 864,384")

// A relative motion, which moves the pointer too and lights for a moment.
#define CHECK_MOTION(dx, dy, way, place)                                                           \
    CHECK_STEP("motion " way, MOVE(dx, dy), "input: lit slot 1, motion " way ", pointer " place,   \
               "input: lit slot 1, pointer " place)

// Every key in the order of the picture, the lamp of the other keys through 1 of the keypad; then
// the gamepad, the four slots, and the mouse.
static const pp_input_step_t k_gamecheck[] = {
    // Esc, the function keys, Insert, Delete and another key.
    CHECK_KEY(0x29U, "001"),
    CHECK_KEY(0x3aU, "03B"),
    CHECK_KEY(0x3bU, "03C"),
    CHECK_KEY(0x3cU, "03D"),
    CHECK_KEY(0x3dU, "03E"),
    CHECK_KEY(0x3eU, "03F"),
    CHECK_KEY(0x3fU, "040"),
    CHECK_KEY(0x40U, "041"),
    CHECK_KEY(0x41U, "042"),
    CHECK_KEY(0x42U, "043"),
    CHECK_KEY(0x43U, "044"),
    CHECK_KEY(0x44U, "057"),
    CHECK_KEY(0x45U, "058"),
    CHECK_KEY(0x49U, "152"),
    CHECK_KEY(0x4cU, "153"),
    CHECK_KEY(0x59U, "000"),
    // The row of the digits and Home.
    CHECK_KEY(0x35U, "029"),
    CHECK_KEY(0x1eU, "002"),
    CHECK_KEY(0x1fU, "003"),
    CHECK_KEY(0x20U, "004"),
    CHECK_KEY(0x21U, "005"),
    CHECK_KEY(0x22U, "006"),
    CHECK_KEY(0x23U, "007"),
    CHECK_KEY(0x24U, "008"),
    CHECK_KEY(0x25U, "009"),
    CHECK_KEY(0x26U, "00A"),
    CHECK_KEY(0x27U, "00B"),
    CHECK_KEY(0x2dU, "00C"),
    CHECK_KEY(0x2eU, "00D"),
    CHECK_KEY(0x2aU, "00E"),
    CHECK_KEY(0x4aU, "147"),
    // Tab to the backslash, and Page Up.
    CHECK_KEY(0x2bU, "00F"),
    CHECK_KEY(0x14U, "010"),
    CHECK_KEY(0x1aU, "011"),
    CHECK_KEY(0x08U, "012"),
    CHECK_KEY(0x15U, "013"),
    CHECK_KEY(0x17U, "014"),
    CHECK_KEY(0x1cU, "015"),
    CHECK_KEY(0x18U, "016"),
    CHECK_KEY(0x0cU, "017"),
    CHECK_KEY(0x12U, "018"),
    CHECK_KEY(0x13U, "019"),
    CHECK_KEY(0x2fU, "01A"),
    CHECK_KEY(0x30U, "01B"),
    CHECK_KEY(0x31U, "02B"),
    CHECK_KEY(0x4bU, "149"),
    // Caps Lock to Enter, and Page Down.
    CHECK_KEY(0x39U, "03A"),
    CHECK_KEY(0x04U, "01E"),
    CHECK_KEY(0x16U, "01F"),
    CHECK_KEY(0x07U, "020"),
    CHECK_KEY(0x09U, "021"),
    CHECK_KEY(0x0aU, "022"),
    CHECK_KEY(0x0bU, "023"),
    CHECK_KEY(0x0dU, "024"),
    CHECK_KEY(0x0eU, "025"),
    CHECK_KEY(0x0fU, "026"),
    CHECK_KEY(0x33U, "027"),
    CHECK_KEY(0x34U, "028"),
    CHECK_KEY(0x28U, "01C"),
    CHECK_KEY(0x4eU, "151"),
    // Shift to Shift, Up and End.
    CHECK_KEY(0xe1U, "02A"),
    CHECK_KEY(0x1dU, "02C"),
    CHECK_KEY(0x1bU, "02D"),
    CHECK_KEY(0x06U, "02E"),
    CHECK_KEY(0x19U, "02F"),
    CHECK_KEY(0x05U, "030"),
    CHECK_KEY(0x11U, "031"),
    CHECK_KEY(0x10U, "032"),
    CHECK_KEY(0x36U, "033"),
    CHECK_KEY(0x37U, "034"),
    CHECK_KEY(0x38U, "035"),
    CHECK_KEY(0xe5U, "036"),
    CHECK_KEY(0x52U, "148"),
    CHECK_KEY(0x4dU, "14F"),
    // Control to Right.
    CHECK_KEY(0xe0U, "01D"),
    CHECK_KEY(0xe3U, "15B"),
    CHECK_KEY(0xe2U, "038"),
    CHECK_KEY(0x2cU, "039"),
    CHECK_KEY(0xe6U, "138"),
    CHECK_KEY(0x65U, "15D"),
    CHECK_KEY(0xe4U, "11D"),
    CHECK_KEY(0x50U, "14B"),
    CHECK_KEY(0x51U, "150"),
    CHECK_KEY(0x4fU, "14D"),
    // Alt held and Enter pressed, which DXGI would otherwise take for a change to full screen.
    CHECK_STEP("alt held", KEY_DOWN(USAGE_LEFT_ALT), "input: lit key 038"),
    CHECK_STEP("enter down with alt", KEY_DOWN(0x28U), "input: lit key 01C, key 038"),
    CHECK_STEP("enter up with alt", KEY_UP(0x28U), "input: lit key 038"),
    CHECK_STEP("alt let go", KEY_UP(USAGE_LEFT_ALT), "input: lit nothing"),
    CHECK_PAD("pad connects", 0x0000, 0, 0, 0, 0, 0, 0, "slot 1"),
    CHECK_PAD_BUTTON("pad up", 0x0001),
    CHECK_PAD_BUTTON("pad down", 0x0002),
    CHECK_PAD_BUTTON("pad left", 0x0004),
    CHECK_PAD_BUTTON("pad right", 0x0008),
    CHECK_PAD_BUTTON("pad menu", 0x0010),
    CHECK_PAD_BUTTON("pad view", 0x0020),
    CHECK_PAD_BUTTON("left stick", 0x0040),
    CHECK_PAD_BUTTON("right stick", 0x0080),
    CHECK_PAD_BUTTON("pad LB", 0x0100),
    CHECK_PAD_BUTTON("pad RB", 0x0200),
    CHECK_PAD_BUTTON("pad A", 0x1000),
    CHECK_PAD_BUTTON("pad B", 0x2000),
    CHECK_PAD_BUTTON("pad X", 0x4000),
    CHECK_PAD_BUTTON("pad Y", 0x8000),
    CHECK_PAD("buttons released", 0x0000, 0, 0, 0, 0, 0, 0, "slot 1"),
    CHECK_PAD("left stick right", 0, 0, 0, 32767, 0, 0, 0, "left stick right, slot 1"),
    CHECK_PAD("left stick left", 0, 0, 0, -32768, 0, 0, 0, "left stick left, slot 1"),
    CHECK_PAD("left stick up", 0, 0, 0, 0, 32767, 0, 0, "left stick up, slot 1"),
    CHECK_PAD("left stick down", 0, 0, 0, 0, -32768, 0, 0, "left stick down, slot 1"),
    CHECK_PAD("right stick right", 0, 0, 0, 0, 0, 32767, 0, "right stick right, slot 1"),
    CHECK_PAD("right stick left", 0, 0, 0, 0, 0, -32768, 0, "right stick left, slot 1"),
    CHECK_PAD("right stick up", 0, 0, 0, 0, 0, 0, 32767, "right stick up, slot 1"),
    CHECK_PAD("right stick down", 0, 0, 0, 0, 0, 0, -32768, "right stick down, slot 1"),
    CHECK_PAD("sticks released", 0, 0, 0, 0, 0, 0, 0, "slot 1"),
    CHECK_PAD("left trigger all the way", 0, 255, 0, 0, 0, 0, 0, "pad LT full, slot 1"),
    CHECK_PAD("right trigger half way", 0, 0, 128, 0, 0, 0, 0, "pad RT, slot 1"),
    CHECK_PAD("triggers released", 0, 0, 0, 0, 0, 0, 0, "slot 1"),
    PAD_STEP("slot 2 connects", 1, 0, 0, 0, 0, 0, 0, 0, "input: lit slot 1, slot 2"),
    PAD_STEP("slot 3 connects", 2, 0, 0, 0, 0, 0, 0, 0, "input: lit slot 1, slot 2, slot 3"),
    PAD_STEP("slot 4 connects", 3, 0, 0, 0, 0, 0, 0, 0,
             "input: lit slot 1, slot 2, slot 3, slot 4"),
    // The gamepad shows the slot that was used last.
    PAD_STEP("slot 4 presses A", 3, 0x1000, 0, 0, 0, 0, 0, 0,
             "input: lit pad A, slot 1, slot 2, slot 3, slot 4"),
    PAD_GONE_STEP("slot 4 goes", 3, "input: lit slot 1, slot 2, slot 3"),
    PAD_GONE_STEP("slot 3 goes", 2, "input: lit slot 1, slot 2"),
    PAD_GONE_STEP("slot 2 goes", 1, "input: lit slot 1"),
    // An absolute position has no counts, so it moves the pointer and not the ball.
    CHECK_STEP("pointer", AT(864, 384), "input: lit slot 1, pointer 864,384"),
    CHECK_BUTTON(PP_MOUSE_LEFT, "mouse left"),
    CHECK_BUTTON(PP_MOUSE_RIGHT, "mouse right"),
    CHECK_BUTTON(PP_MOUSE_MIDDLE, "mouse middle"),
    CHECK_BUTTON(PP_MOUSE_EXTRA_1, "mouse back"),
    CHECK_BUTTON(PP_MOUSE_EXTRA_2, "mouse forward"),
    CHECK_WHEEL(0, 120, "up"),
    CHECK_WHEEL(0, -120, "down"),
    CHECK_WHEEL(-120, 0, "left"),
    CHECK_WHEEL(120, 0, "right"),
    CHECK_MOTION(40, 0, "right", "904,384"),
    CHECK_MOTION(-40, 0, "left", "864,384"),
    CHECK_MOTION(0, 40, "down", "864,424"),
    CHECK_MOTION(0, -40, "up", "864,384"),
};

// gamecheck.exe as it ships: its first picture, and a whole beep played.
const char *const pp_input_check_ready[PP_INPUT_CHECK_READY_LINES] = {
    "gamecheck: picture",
    "gamecheck: sound played",
};

// A key, a button and a move of the mouse, each with its line, and then Alt+F4, which ends the
// program: its keys light and count for nothing, so no line follows.
static const pp_input_step_t k_product[] = {
    CHECK_STEP("key a", KEY_TAP(USAGE_A), "gamecheck: key"),
    {
        .name = "left button",
        .kind = PP_INPUT_STEP_DEVICE,
        .events = {BUTTON_DOWN(PP_MOUSE_LEFT), BUTTON_UP(PP_MOUSE_LEFT)},
        .lines = {"gamecheck: mouse button"},
    },
    CHECK_STEP("motion", MOVE(40, 0), "gamecheck: mouse motion", "gamecheck: mouse pointer"),
    {
        .name = "alt and f4",
        .kind = PP_INPUT_STEP_DEVICE,
        .events =
            {
                KEY_DOWN(USAGE_LEFT_ALT),
                KEY_DOWN(USAGE_F4),
                KEY_UP(USAGE_F4),
                KEY_UP(USAGE_LEFT_ALT),
            },
    },
};

// Alt+F4 alone, as the app's Quit sends it: no line says that a key came.
static const pp_input_step_t k_quit[] = {
    {
        .name = "alt and f4",
        .kind = PP_INPUT_STEP_DEVICE,
        .events =
            {
                KEY_DOWN(USAGE_LEFT_ALT),
                KEY_DOWN(USAGE_F4),
                KEY_UP(USAGE_F4),
                KEY_UP(USAGE_LEFT_ALT),
            },
    },
};

#define CHECK_SCRIPT(name, table)                                                                  \
    size_t pp_input_##name##_count(void) { return sizeof(table) / sizeof(table)[0]; }              \
    const pp_input_step_t *pp_input_##name##_step(size_t index) {                                  \
        return index < sizeof(table) / sizeof(table)[0] ? &(table)[index] : NULL;                  \
    }

CHECK_SCRIPT(gamecheck, k_gamecheck)
CHECK_SCRIPT(product, k_product)
CHECK_SCRIPT(quit, k_quit)

// --- The loss ------------------------------------------------------------------------------

// The events that fill the queue are taps of a usage that HID page 7 reserves: the host takes any
// usage, and the driver has no key for this one, so it sends nothing for it.
#define FILLER_USAGE 0xe8U
#define FILLER_BATCH 128U

// Submits batches of filler until the host dropped an event of one, or until events went out.
// Returns false when a submit failed; full says whether the host dropped any.
static bool fill_queue(pp_input_submit_batch_t submit, void *context, uint32_t events, bool *full) {
    pp_input_event_t filler[FILLER_BATCH];
    for (uint32_t index = 0U; index < FILLER_BATCH; index++) {
        filler[index] = (pp_input_event_t)KEY_DOWN(FILLER_USAGE);
        filler[index].state = 1U - (index % 2U);
    }
    *full = false;
    for (uint32_t sent = 0U; sent < events && !*full; sent += FILLER_BATCH) {
        uint32_t dropped = 0U;
        if (!submit(context, filler, FILLER_BATCH, &dropped)) {
            return false;
        }
        *full = dropped != 0U;
    }
    return true;
}

// Whether the step wants the event lost: a release is, a press and a gamepad state are not.
static bool is_release(const pp_input_event_t *event) {
    if (event->kind == (uint32_t)PP_INPUT_GAMEPAD) {
        return false;
    }
    return event->state == 0U;
}

bool pp_input_play_loss(const pp_input_step_t *step, pp_input_submit_batch_t submit, void *context,
                        char *message, size_t message_size) {
    const char *const failed = "pp_input_submit failed";
    bool full = false;
    if (!fill_queue(submit, context, PP_INPUT_QUEUE_CAPACITY / 2U, &full)) {
        (void)snprintf(message, message_size, "%s", failed);
        return false;
    }
    const size_t count = pp_input_step_event_count(step);
    for (size_t index = 0U; index < count; index++) {
        const pp_input_event_t *event = &step->events[index];
        if (is_release(event) && !full) {
            if (!fill_queue(submit, context, 2U * PP_INPUT_QUEUE_CAPACITY, &full)) {
                (void)snprintf(message, message_size, "%s", failed);
                return false;
            }
            if (!full) {
                (void)snprintf(message, message_size,
                               "the host dropped none of %u events, so something still reads them",
                               2U * PP_INPUT_QUEUE_CAPACITY);
                return false;
            }
        }
        uint32_t dropped = 0U;
        if (!submit(context, event, 1U, &dropped)) {
            (void)snprintf(message, message_size, "%s", failed);
            return false;
        }
        if (dropped != (is_release(event) ? 1U : 0U)) {
            (void)snprintf(message, message_size, "the host %s event %zu of the step",
                           dropped != 0U ? "dropped" : "did not drop", index + 1U);
            return false;
        }
    }
    return true;
}

// --- The program's lines -------------------------------------------------------------------

#define NANOSECONDS_PER_SECOND UINT64_C(1000000000)
#define NANOSECONDS_PER_MILLISECOND UINT64_C(1000000)

// How often a wait asks whether the program is gone, in milliseconds, and how long it hands to its
// idle callback between two looks at the log.
#define CANCEL_STEP_MILLISECONDS 50U
#define IDLE_STEP_MILLISECONDS 10U

uint64_t pp_input_now_nanoseconds(void) {
    struct timespec now;
    (void)clock_gettime(CLOCK_MONOTONIC, &now);
    return ((uint64_t)now.tv_sec * NANOSECONDS_PER_SECOND) + (uint64_t)now.tv_nsec;
}

bool pp_input_log_init(pp_input_log_t *log) {
    memset(log, 0, sizeof *log);
    if (pthread_mutex_init(&log->mutex, NULL) != 0) {
        return false;
    }
    if (pthread_cond_init(&log->changed, NULL) != 0) {
        (void)pthread_mutex_destroy(&log->mutex);
        return false;
    }
    return true;
}

void pp_input_log_destroy(pp_input_log_t *log) {
    (void)pthread_cond_destroy(&log->changed);
    (void)pthread_mutex_destroy(&log->mutex);
}

void pp_input_log_add(pp_input_log_t *log, const char *line) {
    const uint64_t now = pp_input_now_nanoseconds();
    (void)pthread_mutex_lock(&log->mutex);
    if (log->count < PP_INPUT_LOG_LINES) {
        (void)snprintf(log->lines[log->count], PP_INPUT_LOG_LINE_SIZE, "%s", line);
        log->arrived[log->count] = now;
        log->count++;
    } else {
        log->overflow++;
    }
    (void)pthread_cond_broadcast(&log->changed);
    (void)pthread_mutex_unlock(&log->mutex);
}

size_t pp_input_log_count(pp_input_log_t *log) {
    (void)pthread_mutex_lock(&log->mutex);
    const size_t count = log->count;
    (void)pthread_mutex_unlock(&log->mutex);
    return count;
}

void pp_input_log_read(pp_input_log_t *log, size_t index, char *line, size_t size) {
    (void)pthread_mutex_lock(&log->mutex);
    (void)snprintf(line, size, "%s", index < log->count ? log->lines[index] : "");
    (void)pthread_mutex_unlock(&log->mutex);
}

size_t pp_input_log_overflow(pp_input_log_t *log) {
    (void)pthread_mutex_lock(&log->mutex);
    const size_t overflow = log->overflow;
    (void)pthread_mutex_unlock(&log->mutex);
    return overflow;
}

// Compares the lines of the log that have arrived from index next on with the expected ones, and
// returns the index of the first that differs, or the number of expected lines when all that
// have arrived are equal. The caller holds the mutex.
static size_t first_difference(const pp_input_log_t *log, size_t first, const char *const *lines,
                               size_t count, size_t next) {
    size_t index = next;
    while (index < count && first + index < log->count) {
        if (strcmp(log->lines[first + index], lines[index]) != 0) {
            return index;
        }
        index++;
    }
    return index;
}

static void deadline_after(unsigned milliseconds, struct timespec *deadline) {
    (void)clock_gettime(CLOCK_REALTIME, deadline);
    deadline->tv_sec += (time_t)(milliseconds / 1000U);
    deadline->tv_nsec += (long)(milliseconds % 1000U) * (long)NANOSECONDS_PER_MILLISECOND;
    if (deadline->tv_nsec >= (long)NANOSECONDS_PER_SECOND) {
        deadline->tv_sec++;
        deadline->tv_nsec -= (long)NANOSECONDS_PER_SECOND;
    }
}

pp_input_wait_t pp_input_log_wait(pp_input_log_t *log, size_t first, const char *const *lines,
                                  size_t count, unsigned timeout_milliseconds,
                                  bool (*cancelled)(void *), void (*idle)(void *, long),
                                  void *context, uint64_t *first_arrival, char *message,
                                  size_t message_size) {
    const uint64_t end =
        pp_input_now_nanoseconds() + ((uint64_t)timeout_milliseconds * NANOSECONDS_PER_MILLISECOND);
    size_t checked = 0U;
    bool gone = false;
    pp_input_wait_t outcome = PP_INPUT_WAIT_OK;
    (void)pthread_mutex_lock(&log->mutex);
    for (;;) {
        const size_t index = first_difference(log, first, lines, count, checked);
        if (index < count && first + index < log->count) {
            outcome = PP_INPUT_WAIT_MISMATCH;
            (void)snprintf(message, message_size, "line %zu of the program is \"%s\", not \"%s\"",
                           first + index + 1U, log->lines[first + index], lines[index]);
            break;
        }
        checked = index;
        if (checked >= count) {
            break;
        }
        // The look above came after the news of the end, so no line is still on its way.
        if (gone) {
            outcome = PP_INPUT_WAIT_CANCELLED;
            (void)snprintf(message, message_size,
                           "the program ended after %zu of %zu lines; line %zu, \"%s\", is "
                           "missing",
                           checked, count, first + checked + 1U, lines[checked]);
            break;
        }
        if (pp_input_now_nanoseconds() >= end) {
            outcome = PP_INPUT_WAIT_TIMEOUT;
            (void)snprintf(message, message_size,
                           "after %u ms the program had printed %zu of %zu lines; line %zu, "
                           "\"%s\", is missing",
                           timeout_milliseconds, checked, count, first + checked + 1U,
                           lines[checked]);
            break;
        }
        // The context's callbacks may take their own locks, so the log's is released for them.
        if (cancelled != NULL) {
            (void)pthread_mutex_unlock(&log->mutex);
            gone = cancelled(context);
            (void)pthread_mutex_lock(&log->mutex);
            if (gone) {
                continue;
            }
        }
        if (idle != NULL) {
            (void)pthread_mutex_unlock(&log->mutex);
            idle(context, (long)IDLE_STEP_MILLISECONDS * (long)NANOSECONDS_PER_MILLISECOND);
            (void)pthread_mutex_lock(&log->mutex);
        } else {
            struct timespec until;
            deadline_after(CANCEL_STEP_MILLISECONDS, &until);
            (void)pthread_cond_timedwait(&log->changed, &log->mutex, &until);
        }
    }
    if (outcome == PP_INPUT_WAIT_OK && first_arrival != NULL && count > 0U) {
        *first_arrival = log->arrived[first];
    }
    (void)pthread_mutex_unlock(&log->mutex);
    return outcome;
}

// --- The delay from a submit to the program's line -----------------------------------------------

void pp_input_latency_add(pp_input_latency_t *latency, uint64_t nanoseconds) {
    if (latency->count < PP_INPUT_LATENCY_SAMPLES) {
        latency->samples[latency->count] = nanoseconds;
        latency->count++;
    }
}

static int compare_samples(const void *left, const void *right) {
    const uint64_t first = *(const uint64_t *)left;
    const uint64_t second = *(const uint64_t *)right;
    if (first < second) {
        return -1;
    }
    return first > second ? 1 : 0;
}

uint64_t pp_input_latency_percentile(const pp_input_latency_t *latency, unsigned percent) {
    if (latency->count == 0U) {
        return 0U;
    }
    uint64_t sorted[PP_INPUT_LATENCY_SAMPLES];
    memcpy(sorted, latency->samples, latency->count * sizeof sorted[0]);
    qsort(sorted, latency->count, sizeof sorted[0], compare_samples);
    // The nearest rank: the smallest sample with at least percent of the samples at or below it.
    size_t rank = (((size_t)percent * latency->count) + 99U) / 100U;
    if (rank < 1U) {
        rank = 1U;
    }
    if (rank > latency->count) {
        rank = latency->count;
    }
    return sorted[rank - 1U];
}

// Prints a delay in milliseconds with one decimal.
static void write_milliseconds(char *text, size_t size, uint64_t nanoseconds) {
    const uint64_t tenths = (nanoseconds + 50000U) / 100000U;
    (void)snprintf(text, size, "%llu.%llu ms", (unsigned long long)(tenths / 10U),
                   (unsigned long long)(tenths % 10U));
}

void pp_input_latency_summary(const pp_input_latency_t *latency, const char *label, char *text,
                              size_t size) {
    if (latency->count == 0U) {
        (void)snprintf(text, size, "%s: no steps", label);
        return;
    }
    char median[32];
    char high[32];
    char maximum[32];
    write_milliseconds(median, sizeof median, pp_input_latency_percentile(latency, 50U));
    write_milliseconds(high, sizeof high, pp_input_latency_percentile(latency, 95U));
    write_milliseconds(maximum, sizeof maximum, pp_input_latency_percentile(latency, 100U));
    (void)snprintf(text, size, "%s: %zu steps, median %s, 95th percentile %s, maximum %s", label,
                   latency->count, median, high, maximum);
}

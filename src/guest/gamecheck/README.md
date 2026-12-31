<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# guest/gamecheck

The check program: a small Windows program that shows a player what arrives inside Windows. It draws a gamepad, a keyboard and a mouse whose parts light up, the pointer, a frame and a circle for the picture, a running ball, the frames of the last half second as frames per second, and two speakers. There are no words in it, only the letters on keys and buttons and the digits.

It reads the gamepads, the keys, the mouse and the pointer, plays a short soft beep on the left and then on the right every two seconds, and prints a few lines about what arrived. It writes no file and takes no argument. `WM_CLOSE` ends it with the exit code 0.

| File | What it holds |
|---|---|
| `main.c`, `show.h` | The window over the whole monitor, the loop, the lines that are printed, and the clock of the ball and the digits. Built twice: for `gamecheck.exe`, and for the test program with the modes of [tests/win32/gamecheck](../../../tests/win32/gamecheck) |
| `tracker.c`, `tracker.h` | Decides from what arrives what is lit, what counts and which line to print. It makes no call of a window or a device, so that the test program plays every input through it |
| `devices.c`, `devices.h` | XInput, loaded by name, and the raw motion of the mouse |
| `sound.c`, `sound.h` | The beeps through WASAPI on a thread of its own, and how far the stream has played |
| `beep.c`, `beep.h` | When which side sounds, and the samples |
| `layout.c`, `layout.h` | The number of every part, and its place, made from the size of the picture alone. The table of the keys with their scan codes |
| `scene.h` | What the picture shows: one plain struct with what is held, moved, or used before |
| `picture.c`, `picture.h` | Turns a scene into shapes. The colors and the thickness of the lines |
| `strokes.c`, `strokes.h` | Our own letters, digits and signs, as lines with round corners |
| `shapes.c`, `shapes.h` | The one shape that everything is made of, a rectangle with round corners, and lines and bends made of it |
| `draw.c`, `draw.h` | Direct3D 11: a flip swap chain with vsync, or a texture without a window, one vertex buffer and one pixel shader |

## What arrives

| From | What lights |
|---|---|
| XInput, slots 0 to 3, asked before every frame | A lamp for each connected slot. The gamepad shows the slot that was used last. A gamepad that was pressed while the window was not active is that one when it is still in use afterwards |
| `WM_KEYDOWN`, `WM_SYSKEYDOWN` and their releases | The key by its scan code, with the extended bit. A key without a place lights the lamp of the other keys |
| The mouse messages | Five buttons, four ways of the two wheels, and the pointer |
| Raw input of the mouse | The ball in the mouse, by relative motion |
| The position of the sound's stream | The speaker of the side that was played. It stays dark while the position stands, so also while nothing sounds |

A notch of a wheel and a motion stay lit for a quarter of a second. When the window loses its activation, everything is let go. Alt or F10 alone do not stop the program in a menu. For Alt+Enter the program asks DXGI to leave the window as it is; no test shows that this holds.

**What lights but does not count.** The app's Quit sends Alt and F4 as real keys, so Alt and F4 light up and never count for the line of a key or for the sums. Windows sends a move to a new window under the pointer, so a move counts only once the pointer has been elsewhere than where it was at the first picture, or, when Windows does not give that place, than where the first move puts it.

## The lines

Every line begins with `gamecheck: ` and is written at once. Each of these comes once, at the first time: `picture`, `sound played` (a whole beep was played), `sound failed` (a call of the stream failed), `sound does not move on` (the stream's position stood for five seconds while it played; the time of opening does not count), `pad connected`, `pad pressed` (a button, a trigger, or a stick far from its middle), `key`, `mouse pointer`, `mouse motion`, `mouse button` and `mouse wheel`. Every 30 seconds and at the end comes one line with the sums, which are numbers alone:

```text
gamecheck: sums: pads 1, pad buttons 3, keys 5, mouse buttons 1, wheel ways 2, frames per second 60, 1 percent low 48
```

The two rates are the frame time in the middle of all frames and the one below which 99 of 100 frames stayed, each as frames per second. No line names a key, a text or a gamepad (C-0008 section 7).

## How a part looks

| State | Look |
|---|---|
| Never came | A thin gray line and gray letters |
| Came before | A thicker white line and white letters |
| Is there now | Filled with white, with dark letters |

The one accent, a light blue, is only on what moves: the dots of the sticks, the ball in the mouse, the pointer and the running ball. The dots of the sticks and the ball in the mouse are gray until they have moved once.

**No shader reads a constant buffer.** Every value comes with the vertices, because the macOS harness loses a draw whose pixel shader reads one ([smoke.c](../../../tests/win32/programs/smoke.c), `--pixel-constants`).

## Where the parts stand

The design counts in points of an iPhone 17 Pro on its side, 874 by 402, and from the middle of the picture across. Another size only scales it, and a narrower shape brings the outer parts nearer, down to 4:3. The places follow from what the controls of the shipped presets leave free (`ShippedPresets.cs`) with the insets of the supported phones, 62 points at the sides and 21 below:

| Part | Place, in points from the top | Why there |
|---|---|---|
| Speakers | 20 to 46, 215 to 247 to the left and right of the middle | Beside the widest notice, which takes 176 to each side, after Esc and Tab, and before the button of the menu |
| Keyboard | 59 to 189, 206 to each side | Between LB and RB, above L3 and R3, and below the keys 1, 2 and 3 of `shooter`. The app's own keyboard covers everything from 85 points down, so all but the row of the function keys shows through it |
| Mouse | 112 to 199, left of the keyboard | Between LB and the left stick. Every preset leaves this place free |
| Circle with the digits | 113 to 179, right of the keyboard | Between RB and Y. Only `shooter` has keys there |
| Gamepad | 197 to 342, in the middle | Between the d-pad and the right stick, above View and Menu |
| Running ball | 384 to 392, nearly the whole width | Below every control |

No control of a shipped preset lies on a part, at any shape of the picture on the supported phones, with one exception: two keys of `shooter` lie on the circle, and that preset is about keys and the mouse. Over a smaller picture there are no controls. A notice covers nothing but the empty strip above the keyboard while it has one or two lines. The pointer is drawn above everything, where Windows has it.

A key is 23 points wide over the whole screen, 19 beside the controls, and 15 there at the smallest size that a preset can give the picture.

## Building and testing

`eng/mac/build-gamecheck.sh` needs `LLVM_MINGW`, the folder of the pinned llvm-mingw. It builds `gamecheck.exe` and `gamecheck_test.exe` into `build/gamecheck/x86_64/` and checks the program that ships; with `--product` it builds and checks that one alone. It runs on macOS, and on Windows in Git Bash, and starts neither program.

The test program opens a window that can be seen only with `--window`, so on Windows its other modes run beside other work:

```bash
eng/mac/build-gamecheck.sh
build/gamecheck/x86_64/gamecheck_test.exe --self-test
build/gamecheck/x86_64/gamecheck_test.exe --layout
build/gamecheck/x86_64/gamecheck_test.exe --unseen close 2500
build/gamecheck/x86_64/gamecheck_test.exe --picture lit 2622 1206 picture.raw
```

| Mode | What it does |
|---|---|
| `--self-test` | Plays every key place, button, end of an axis, trigger, slot and part of the mouse through `tracker.c`, and the rules above, and after each step compares the whole list of lit parts, of used parts and of lines |
| `--layout` | Checks that every part lies inside the frame, none on another, at each size that a picture has on the supported phones and at some usual sizes of a monitor |
| `--unseen close` | Runs the whole program in a window that is never shown, with silent beeps, sends messages to that window alone, and ends it with `WM_CLOSE`. It fails when the program does not end with 0 within half a second, or when its lines lack the key, the pointer, the mouse button, the wheel or the sums of what was sent |
| `--unseen quit` | The same with Alt and F4 alone, after which no line for a key may come and the sums count none |
| `--shapes` | Draws into a texture at four shapes of a picture, 4:3 among them, at rest, with everything used and everything held, and reads every part back: whether it is filled, and at rest and after use also the color of its outline. In each picture it reads the circle, the digits and the running ball too |

The modes `--lit`, `--idle` and `--tone` open the window as the program that ships does, and read every picture back to say what is lit in it. The macOS harness runs them ([tests/runtime](../../../tests/runtime/README.md), the cases `gamecheck_*`). [docs/design/game-check.md](../../../docs/design/game-check.md) says what the program shows, what it does not say, and how it is tested.

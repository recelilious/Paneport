<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# guest/gamecheck

The check program: a small Windows program that shows a player what arrives inside Windows. It draws a gamepad, a keyboard and a mouse whose parts light up, the pointer, a frame and a circle for the picture, a running ball with the frames of the last second, and two speakers. There are no words in it, only the letters on keys and buttons and the digits.

So far it holds the layout and the drawing. Input, sound and the lines that it prints come next, so in the program that ships only the ball and the digits move.

| File | What it holds |
|---|---|
| `main.c` | The window over the whole monitor, the loop, and the clock of the ball and the digits. It ends with `WM_CLOSE`. Built twice: for `gamecheck.exe`, and for the test program with the modes of [tests/win32/gamecheck](../../../tests/win32/gamecheck) |
| `layout.c`, `layout.h` | The number of every part, and its place, made from the size of the picture alone. The table of the keys with their scan codes |
| `scene.h` | What the picture shows: one plain struct with what is held, moved, or used before |
| `picture.c`, `picture.h` | Turns a scene into shapes. The colors and the thickness of the lines |
| `strokes.c`, `strokes.h` | Our own letters, digits and signs, as lines with round corners |
| `shapes.c`, `shapes.h` | The one shape that everything is made of, a rectangle with round corners, and lines and bends made of it |
| `draw.c`, `draw.h` | Direct3D 11: a flip swap chain with vsync, or a texture without a window, one vertex buffer and one pixel shader |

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
| Keyboard | 59 to 189, 206 to each side | Between LB and RB, above L3 and R3, and below the keys 1, 2 and 3 of `shooter`. The app's own keyboard opens over the lower half |
| Mouse | 112 to 199, left of the keyboard | Between LB and the left stick. Every preset leaves this place free |
| Circle with the digits | 113 to 179, right of the keyboard | Between RB and Y. Only `shooter` has keys there |
| Gamepad | 197 to 342, in the middle | Between the d-pad and the right stick, above View and Menu |
| Running ball | 384 to 392, nearly the whole width | Below every control |

No control of a shipped preset lies on a part, at any shape of the picture on the supported phones, with one exception: two keys of `shooter` lie on the circle, and that preset is about keys and the mouse. Over a smaller picture there are no controls. A notice covers nothing but the empty strip above the keyboard while it has one or two lines. The pointer is drawn above everything, where Windows has it.

A key is 23 points wide over the whole screen, 19 beside the controls, and 15 there at the smallest size that a preset can give the picture.

## Building and testing

`eng/mac/build-gamecheck.sh` needs `LLVM_MINGW`, the folder of the pinned llvm-mingw. It builds `gamecheck.exe` and `gamecheck_test.exe` into `build/gamecheck/x86_64/` and checks the program that ships; with `--product` it builds and checks that one alone. It runs on macOS, and on Windows in Git Bash, and starts neither program.

The test program opens no window unless it gets `--window`, so on Windows it runs beside other work:

```bash
eng/mac/build-gamecheck.sh
build/gamecheck/x86_64/gamecheck_test.exe --layout
build/gamecheck/x86_64/gamecheck_test.exe --picture lit 2622 1206 picture.raw
```

`--layout` checks that every part lies inside the frame, none on another, at each size that a picture has on the supported phones and at some usual sizes of a monitor.

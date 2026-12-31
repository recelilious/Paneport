# The check program

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-30T23:42Z |

A small Windows program of our own that shows a player what arrives inside Windows. Its English name in the app is "Game check". It belongs to S8.5.22 and S8.5.23 of stage M8.5 ([brief](stages/L8-dock-alpha.md)): the first builds the program, the second puts it into the library ([session-flow.md](session-flow.md) section 2.4, [native-pages.md](native-pages.md) section 11). The contract changes that let the app bring a program of its own wait for recelilious, and nothing of it ships before.

The code is in [src/guest/gamecheck](../../src/guest/gamecheck/README.md), and what only the test build has is in [tests/win32/gamecheck](../../tests/win32/README.md).

## 1. What it is

- **One program for one question:** does what the player does reach a Windows program, and does the picture and the sound of a Windows program reach the player? The page "Check controller and touch" of the app answers only the first half, and only up to the app.
- **A game's usual way.** C17 for x86-64, one window without a border over the whole monitor, Direct3D 11 with a flip swap chain and vsync, XInput, window messages, raw input of the mouse and WASAPI.
- **No words.** Wine's fonts have no Chinese letters ([fonts.md](fonts.md)), and a font would be a new dependency. The keys carry letters and signs made of lines of our own. All words are the app's.
- **Nothing to set up.** It takes no argument and writes no file. It ends on `WM_CLOSE`, which the Quit of the app's menu leads to with Alt and F4, and gives the exit code 0. No key of its own ends it, because every key is there to be tried.

## 2. What it shows

| Part | How it reads |
|---|---|
| Gamepad | The buttons, the d-pad among them, light while held. The triggers fill up. The dots of the sticks move. A lamp for each of the four slots of XInput. The gamepad shows the slot that was used last |
| Keyboard | The function row, five rows and the arrows, by scan code, and one lamp for every other key |
| Mouse | Five buttons and four arrows for the two wheels. A ball in its middle moves with relative motion |
| Pointer | A ring where Windows has the pointer, filled while a button is held. A touch that moves the pointer shows here |
| Frame | A thin line on the outermost pixels with a tick in the middle of each side, and a circle. A missing tick means that the picture is cut, an oval that it is stretched |
| Running ball and digits | The ball runs at an even speed, placed by the time, so a late frame shows as a jump. The digits are the frames of the last half second, as frames per second |
| Speakers | A short soft beep on the left and then one on the right, every two seconds. Each speaker lights while the stream has played to its beep |

What never came is a thin gray line, what came before stays a thicker white one, and what is there now is filled. So a press that was too short to see, such as one of a macro, leaves a mark.

**Pointer and motion are apart on purpose.** A touch in the direct mode reaches Windows as a position and makes no raw input ([input.md](input.md) section 6). The ring then moves and the ball of the mouse does not, which is what a game that turns a camera by raw input would get.

**It does not clean up values.** There is no dead zone and no smoothing: the picture shows what Windows gives.

## 3. What it does not say

- **It tests one way only:** x86-64, Direct3D 11, XInput, window messages, raw input of the mouse and WASAPI. A game can use another one, and some of those Paneport does not serve yet. A game that reads gamepads through raw input alone sees none ([input.md](input.md) section 5). DirectInput, `Windows.Gaming.Input`, `WM_CHAR`, 32-bit programs and other graphics interfaces are not tried here. If something works here and not in a game, the fault can still lie with Paneport.
- **It cannot hear or see the phone.** "Sound played" means that the stream's position moved past a whole beep, not that anyone heard it. Whether the picture is whole and round is for the player to judge.
- **A dark part is no proof.** The app sends some things only in some settings: with a preset whose touch mouse is off, a finger on the picture is no mouse.
- **The frame rate is under the app's own limit.** With the preset Balanced a cool phone stops at 80 frames a second and a warmer one lower ([memory.md](memory.md) section 4), so a rate below the screen's is no fault.

The program says nothing about what is wrong, and no page compares its lines with what the app sent. It shows whether a signal arrives.

## 4. The lines

Each line begins with `gamecheck: ` and is written at once, so the session's record holds it for a problem report.

| Line | When |
|---|---|
| `picture` | The first frame was shown |
| `sound played` | A whole beep was played |
| `sound failed` | A call of the stream failed |
| `sound does not move on` | The stream played and its position stood for five seconds while frames came. The time that the stream takes to open does not count |
| `pad connected`, `pad pressed` | A slot of XInput is connected; a button, a trigger or a stick far from its middle was used |
| `key` | A key other than Alt and F4 came down |
| `mouse pointer`, `mouse motion`, `mouse button`, `mouse wheel` | The first of each |
| `sums: pads …, pad buttons …, keys …, mouse buttons …, wheel ways …, frames per second …, 1 percent low …` | Every 30 seconds and at the end |

Each line but the last comes once. The sums are numbers alone: no line names a key, a text or a gamepad (C-0008 section 7).

Three rules keep the lines true:

- **Alt and F4 light up and never count,** for the line `key` or for the sums. The app's Quit sends them as real keys, so every run that ends by the menu would otherwise report a keyboard.
- **The pointer counts only once it has been elsewhere** than where it was at the first picture, because Windows sends a move to a new window under the pointer. When Windows does not give that place, the place of the first move stands for it.
- **Sound is judged by the stream's position,** not by a start without an error. Paneport gives a program its stream also when the phone's output cannot start ([audio.md](audio.md) section 4), and then nothing is played and the speakers stay dark.

When the window loses its activation, every key and button is let go. The window returns from `SC_KEYMENU` at once, so that a lone Alt or F10 cannot stop the program in a menu.

## 5. Where the parts stand

The design counts in points of an iPhone 17 Pro on its side, 874 by 402, from the middle of the picture across. Another size only scales it, and a narrower shape, down to 4:3, brings the outer parts nearer. From the top:

| Height, in points | What stands there |
|---|---|
| 20 to 46 | The two speakers |
| 59 to 189 | The keyboard in the middle, the mouse left of it, the circle with the digits right of it |
| 197 to 342 | The gamepad |
| 384 to 392 | The running ball, over nearly the whole width |
| Outermost pixels | The frame |

The places follow from what the controls of the shipped presets leave free, so that no control lies on a part; two keys of the preset `shooter` on the circle are the one exception. The keyboard stands as high as the notices leave room, because the app's own keyboard, when it is open, covers everything from 85 points down. The row of the function keys stays free then, and the other rows show through the app's keyboard. [The program's README](../../src/guest/gamecheck/README.md) gives the reason for each place.

## 6. How it is tested

**Two builds from the same sources,** made by `eng/mac/build-gamecheck.sh`: `gamecheck.exe`, which ships, and `gamecheck_test.exe`, which adds the test modes. The script checks that the program that ships holds no test mode, loads where a game does, imports only the libraries that it may and holds no path of the machine, and that our own code opens no file. It proves that the checks for the test modes, for the imports and for files fail on a program that has them.

**The logic apart from Windows.** `tracker.c` decides what is lit, what counts and which line is printed, without a call of a window or a device. `--self-test` plays every input through it and compares the whole list of lit parts after each step.

**Without a window,** on any Windows: `--layout` checks the places at every size, `--shapes` draws into a texture at four sizes, 4:3 among them, and reads back every part, its outline, the circle, the digits and the running ball, `--picture` writes a picture to a file, and `--unseen` runs the whole program in a window that is never shown.

**On the macOS harness** ([runtime-macos-harness.md](runtime-macos-harness.md), [tests/runtime](../../tests/runtime/README.md)), under Wine with a display:

| Case | What it checks |
|---|---|
| `gamecheck_input` | After each step of a script the test build reads every part of its picture back and prints the names of **all** lit ones, so a part that lights by mistake fails. Every key, a key without a place, every button, stick end and trigger, four slots, five buttons, four wheel ways, motion and pointer |
| `gamecheck_idle` | No input: nothing lights but the speakers, and no line of arrival comes but those of the picture and the sound |
| `gamecheck_shapes` | `--shapes` in the runtime |
| `gamecheck_sound` | The test build plays two seconds of the harness's tone in place of the beeps, and the harness checks what the stream held |
| `gamecheck_no_sound` | The output never starts, although the program gets its stream: after five seconds the line `sound does not move on` comes, never `sound played`, and no speaker lights |
| `gamecheck_product` | The program that ships: a key, a button, a move of the mouse, then Alt and F4. Its lines, its sums and the exit code 0 |
| `gamecheck_quit_only` | Alt and F4 alone: no line `key`, and no key in the sums |
| `gamecheck_wrong_line`, planted | Must fail |

The cases read pixels and not the program's own state, so a part that is set but not drawn fails too.

**What the harness cannot show.** Wine returns from `SC_KEYMENU` at once for a window with neither a menu nor a system menu, as this one is, so no case shows that the program's own return is needed. The case `gamecheck_input` runs without sound, so that the order of its lines is fixed.

**Not shown: that Alt+Enter leaves the window as it is.** The program asks DXGI for that. The script of `gamecheck_input` presses Enter with Alt held and expects the next pictures as usual, but the window covers the whole monitor already, so a change to full screen could look the same, and the program draws on either way.

## 7. What only the phone can show

Not yet verified on device:

- whether the frame reaches the edges of the screen, and what the round corners and the camera hide;
- whether the beep is heard, and whether the left one comes from the left;
- the frame rate, and the heat;
- a real controller, keyboard and mouse;
- whether the touches and the on-screen controls light what the player expects, under each shipped preset;
- whether Quit in the menu ends the program in time.

## 8. Sources

- The Win32 interfaces of XInput, raw input, window messages, Direct3D 11, DXGI and WASAPI, as Microsoft documents them: <https://learn.microsoft.com/windows/win32/>.
- Our own programs `tests/win32/programs/smoke.c` and `input.c`, for the drawing without a constant buffer, the move that Windows sends to a new window, and the stream of the sound.
- The Wine fork's source: `dlls/win32u/defwnd.c` and `menu.c`, for what it does with `SC_KEYMENU`.

No code of another gamepad tester or test picture was read or used.

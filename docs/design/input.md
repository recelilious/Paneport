# Input

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-29T10:56Z |

Back to the [design index](README.md).

This document describes stage M6.1 (see the [L6 brief](stages/L6-2d-game.md)): how controllers, keyboards, mice and touches reach a Windows program. Stage M6.6 added the layout field of section 10. Where it and a contract differ, the [contracts](../contracts/README.md) win.

**On a device, only this is known:** the on-screen gamepad and a Bluetooth keyboard worked in a first game on 2026-12-24 ([L6 record](../evidence/2026-12-24-l6-2d-game.md)). On 2026-12-26 touch and a Bluetooth keyboard worked in a second game, and the on-screen gamepad in a 32-bit one ([L7 record](../evidence/2026-12-26-l7-steam.md)). Everything else, a physical controller above all, is not yet verified on device (C-0012 section 1 item 9). The stage has two parts. Part 1 is everything on this repository's side: the host's queue, the capture, the on-screen gamepad and touch-to-mouse. Part 2 is the Wine fork's side, sections 4, 5 and 6. Both are built, and the harness plays a script through the whole path from `pp_input_submit` to a Windows program on a Mac (section 11).

## 1. The path of an input

```text
GCController  -> PadMapping ----\
on-screen pad -> PadTouches ----- GameInputRouter -> IInputSink -> pp_input_submit
GCKeyboard, GCMouse ------------/                                       |
game view touches -> TouchToMouse -/            gamepads: a state per slot   the rest: a queue
                                                        |                        |
                                                 XInput of the fork     wineios.drv of the fork
```

| Part | Where |
|---|---|
| Event structs, the queue and the gamepad slots | `src/native/include/paneport/input.h`, `src/native/host/input.c` |
| Binding | `HostInput` in Paneport.Interop ([interop.md](interop.md)) |
| Mapping, slots, menu chord, blocking, layout, hit mapping, touch-to-mouse | `src/Paneport.Core/Input/` |
| On-screen controls | `src/Paneport.UI/Input/` |
| GameController capture, pointer lock, game view touches | `src/Paneport.iOS/` |
| The app's own keyboard (section 7.1) | `KeyboardLayout`, `GameKeyboard`, `KeySender` and `UsKeyboard` in `src/Paneport.Core/Input/`, `KeyboardViewModel`; `BoardView.cs` and `GameKeyboardView.cs` in `src/Paneport.iOS/Pages/` |
| The gamepad path, keyboard, mouse and cursor | `dlls/xinput1_3`, `dlls/windows.gaming.input`, `dlls/dinput`, `dlls/win32u` and `dlls/wineios.drv` of the fork (part 2) |

Between a real controller and its slot stands the title's preset of the gamepad since S8.5.19 (`ControllerPlay`, [control-presets.md](control-presets.md) section 16), so that a button of it can send a key.

`GameInputRouter` is the one place that decides what reaches the game. It implements `IGameInput` of M6.5. All of it runs on the main thread.

## 2. Events

`pp_input_submit` takes a batch of `pp_input_event_t`, a flat struct of 56 bytes for every kind (`input.h` documents the members). It has no union, because the conformance test measures C# members one after another.

| Kind | Values | Where they come from |
|---|---|---|
| Gamepad | The whole state, in XInput's units: 16 button bits, triggers 0 to 255, sticks -32768 to 32767 | Controllers and the on-screen pad |
| Key | The usage on HID page 7, down or up | `GCKeyboard`, whose key codes are these usages |
| Mouse motion | Counts, right and down positive | `GCMouse`, trackpad mode |
| Mouse position | 0 to 65535 across the game's picture, the range of `MOUSEEVENTF_ABSOLUTE` | Direct touch mode |
| Mouse button, wheel | Buttons 1 to 5; 120 for one notch | `GCMouse`, touches |
| Touch | Finger, phase, position | Nobody yet. C-0005 section 2 names touches; games get them as the mouse |

**Conversion.** An axis value *v* from -1 to 1 becomes `round(v * 32767)`, and a trigger from 0 to 1 becomes `round(v * 255)`; values outside are clamped, and a value that is no number counts as 0. Up is positive for sticks in both GameController and XInput. The mapping gives a controller's own sticks no dead zone, because games apply their own; the title's preset has one, which the player can turn off ([control-presets.md](control-presets.md) section 16). Motion that is less than a count is kept and added to the next one.

## 3. The host

**Gamepads are state.** Each of the four slots holds the newest state with a packet number that grows with each change. A reader copies it without a lock. A queue would be wrong for gamepads: a program that does not poll for a second would later replay a second of old stick positions, and a program without a window has no thread that drains a queue.

**The rest is a queue** of 1024 events, the host's bounded queue with many producers and one consumer ([native-host.md](native-host.md) section 4). A push takes no lock.

- **No consumer.** Until the fork's driver registers, which it does when the program first uses a window, the host discards keys, mouse events and touches. Otherwise a program would start with the input of its loading time.
- **Overflow.** A program that does not read its messages for long fills the queue. The newest events are then dropped and counted, and one warning is logged per stretch. A lost key release would leave a key held, so the driver releases every key and button that it holds when it hears of a loss. The host reports it only when a drain has given out everything that was queued before the newest lost event: an earlier report would come before older presses that are still in the queue, and those would then stay down.
- **Motion.** A mouse sends far more motion than keys. From three quarters of the queue on, relative motion takes no more room and is summed into one event, which goes out before the next event of another kind. The last quarter is therefore left for keys and buttons, and motion is never dropped.
- **The wake-up.** The producer that puts an event into the queue after the last drain began calls the consumer's wake function. A drain first allows the next wake and then looks into the queue, so no event stays unseen. At most one wake goes out per drain, however fast a mouse is.

## 4. The wake-up in the fork (part 2)

Bridge version 8 appends `set_input_handler`, `drain_input` and `get_gamepad`, which call the functions of `input_state.h`.

- The handler writes a byte to the pipe of each thread that has a window, as a change of the display does ([display-driver.md](display-driver.md) section 4). The pipe's read end is the file descriptor of the thread's message queue, so `GetMessage`, `MsgWaitForMultipleObjects` and `GetAsyncKeyState` all lead to `pProcessEvents`.
- The handler runs on the thread of the app that submits, which is the main thread for everything that section 7 captures. It takes a lock of its own around the list of pipes, and never the driver's display lock, which a present can hold for up to a second.
- The host calls the handler while it holds a lock that `set_input_handler` takes too. The driver therefore calls `set_input_handler` without its pipe lock, or the two threads could wait for each other.
- The driver drains until a call returns neither an event nor a loss, since a loss can come alone and before further events.
- The first thread to arrive drains the queue and sends each event to the server with `NtUserSendHardwareInput`, which routes it to the foreground window whatever thread sends it. Drain and send happen under one mutex, with thread control's signals blocked, so that two threads never swap events. A thread that finds the mutex taken leaves a note, and the owner looks for the note after it gave the mutex back and before it allows the signals again: a thread that ends there leaves nothing behind.
- What can wait for the display lock comes last, without the mutex: the cursor's layer follows once a batch is at the server. The size of the mode, which scales a position, is read without a lock. A present can therefore delay the picture of the cursor, but no event.
- The locks of the driver are taken in one order: the mutex of the drain, the display lock, the lock of the list of pipes.
- **No thread of our own.** A dedicated input thread would be independent of the program's message loop, but the messages only count once the program reads them, and the thread would show up in the program and in thread control.

## 5. The gamepad path: Option B

**Decision.** The fork's XInput reads the gamepad slots through the bridge. Option A, a `winebus.sys` backend, is a proposed follow-up after M8.1.

The brief takes Option A only if the single-process session can host the driver stack without several pseudo-processes. The fork's source at `b9a7cd79` shows that it cannot:

| What Option A needs | Where | The process behind it |
|---|---|---|
| `winebus.sys`, `hidclass.sys` and `winexinput.sys` run in a driver host | `programs/winedevice/device.c`, which is a service | `winedevice.exe` |
| Loading a driver: `ZwLoadDriver` opens the service manager and reads the service's configuration | `dlls/ntoskrnl.exe/ntoskrnl.c` | `services.exe` |
| XInput, DirectInput and user32 hear of devices through `RegisterDeviceNotification`, which calls the plug-and-play service by RPC | `dlls/sechost/service.c` | The PlugPlay service |

A session ran one Windows process until S8.1.4 ([single-process-wine.md](single-process-wine.md) section 10). Running the driver host on a thread of the game's process would need replacements for the service manager and the plug-and-play service, and would put the kernel emulation's modules into the game's module list. That is more new code than Option B, and M8.1 makes it unnecessary.

**What Option B does.**

- `dlls/xinput1_3/main.c`, which `xinput1_4.dll` also compiles, gets the state with a private `NtUserCallTwoParam` code of `win32u`, which reads `get_gamepad` of the bridge. It looks the call up at run time, because `xinput1_1.dll` and `xinput1_2.dll` compile the same file and do not import `win32u`. `xinput9_1_0.dll` already forwards to `xinput1_4.dll`. No new Unix library and no new framework are needed, and the call works without a window. The HID search stays for a session without the bridge.
- `XInputGetState` returns `ERROR_DEVICE_NOT_CONNECTED` for an empty slot, so a controller can come and go while the game runs. The packet number is the slot's.
- `XInputGetCapabilities` reports a gamepad with every button and no vibration. `XInputSetState` succeeds and does nothing, until haptics come (plan section 10).
- **`Windows.Gaming.Input`** (M8.2), which newer Unity players ask first, reads the same slots. `dlls/windows.gaming.input/bridge.c` is a second source of controllers beside the HID one, which stays unused when the bridge is there. The first factory that a game gets puts the controllers that are there into the lists and starts one thread, which looks at the slots every 250 ms and raises the added and removed events; other games start nothing. The added events of the controllers that were there first come at the thread's first look, so a handler registered after it hears nothing of them: only the lists have them. A reading takes the slot's state at the moment of the call, but a `Gamepad` reads all zero, with the time 0, until its state differs from the one that it had when it came, so a button held since then shows only after the next change. A controller that leaves is a new one when it comes back, and the objects of the old one read as at rest. One that leaves and comes back between two looks without a reading in between is not noticed. Each controller names itself `Xbox 360 Controller for Windows`, 045e:028e, with 10 buttons, 1 switch and 6 axes. The axes stand in Wine's order, left Y, left X, right Y, right X, left trigger, right trigger; a sample of Microsoft's documentation has X before Y, and Windows was not measured. Vibration is accepted and does nothing.
- **DirectInput** (M8.2) reads the same slots. `dlls/dinput/joystick_bridge.c` is a second source of joysticks beside the HID one, which stays unused when the bridge is there, for all versions of the interface. Each pad is what an Xbox 360 controller is in Microsoft's "DirectInput and XUSB Devices": X and Y, RX and RY, both triggers on Z, a hat and ten buttons, with the default range from 0 to 65535 and no force feedback. Two triggers that are pulled alike read as none, as Microsoft's page says; which one raises Z is not documented, and here the left one does, as in Wine's `winexinput.sys`. The instance GUID stands for the slot. The state is read when the game polls; only a device with an event or a buffer has a timer of 8 ms on Wine's existing worker thread. An event that a game sets while the device is acquired, which Microsoft's documentation does not allow, counts from the next read on. A pad that leaves gives `DIERR_INPUTLOST`, and `Acquire` then gives `DIERR_UNPLUGGED` until one is back in the slot. `joyGetPosEx` of `winmm.dll` stands on DirectInput and follows, with the right stick on U and R; it looks for new pads at most every 2 seconds.
- **One pad, not two.** A pad that XInput reports stays in DirectInput too, as on Windows, and a game that asks both leaves it out by itself. Each known way to recognize it answers: "IG_" with the vendor and the product in the device IDs of WMI, which is Microsoft's documented way, in the paths that SetupDi lists for the HID class, and in the names of the raw input devices; `ig_` in `DIPROP_GUIDANDPATH`; and `DIPROP_VIDPID` with `guidProduct`. For that `cfgmgr32` keeps two volatile registry entries for each connected slot, and `win32u` names the pad in the raw input list. The path is `\\?\HID#VID_045E&PID_028E&IG_00#<slot>#{<HID class>}`. The names give the product, its vendor and product IDs and the slot, and never a serial number, an address or anything else that identifies the one device or its owner. A game that opens the path, for example to ask `HidD_GetAttributes`, finds no device. This comes from Microsoft's documentation ("XInput and DirectInput", "DirectInput and XUSB Devices") and from reading Wine's code, not from a run on Windows with a pad.
- **Where that differs from Windows.** Two opposite directions of the d-pad cancel each other, because the interface has them as one switch.
- **What players lose.** The raw input list names a pad and gives no input from it, so a game that reads gamepads only through RawInput sees neither a controller nor the on-screen gamepad. The keyboard and the mouse still reach it. No `WM_DEVICECHANGE` and no event of `CM_Register_Notification` comes when a slot fills or empties, so a game that looks for gamepads again only then does not see one that connects after its start.
- **A game's own XInput.** Wine prefers a copy of a DLL in the game's folder to its own when the file has no version information or names another maker than Microsoft (`dlls/ntdll/unix/loadorder.c` of the fork); for a file of Microsoft's it takes its own. A copy that Wine loads cannot see the host's gamepads. A game's session therefore starts with `WINEDLLOVERRIDES` set to Wine's own for all five names, `xinput1_1` to `xinput1_4` and `xinput9_1_0` ([session-flow.md](session-flow.md) section 4). The fork sets the session's environment at the start of a session, before `ntdll` reads the variable for the first time (`dlls/ntdll/unix/paneport.c` and `loadorder.c`). The harness case `session_config` shows that the variable reaches the program. The case `input_game_xinput` checks that `ntdll` follows it: an `xinput1_3.dll` of our own, which knows a fixed state alone, lies beside the program, and the program must print the host's gamepads. In `input_game_xinput_no_override` the variable has only the value that the harness gives every case, which names no XInput library, and the program must print the fixed state, so the first case does not pass for another reason.

**Evidence.** The harness case `input` (section 11) plays the sequence through Wine. Its expected lines were written from the source of the fork's driver, `win32u` and the server. The `runtime` job printed exactly the lines of the script as it was then, without the loss at its end, in single and in pool mode: in run 49067267881 at `f4839576`, and in run 49088071427 at `67bc3c91`, with the driver as it is now. The case `input_xinput1_3` plays the gamepad states again through `xinput1_3.dll`, in a program without a window and a session without a display, so `wineios.drv` is not even loaded. In run 49088071427 the program printed every state, and the case failed on the harness's own check, which then wanted the driver; the case has had no display since. The case `input_xinput9_1_0` does the same through `xinput9_1_0.dll`. The loss at the end of `input`, `input_xinput9_1_0`, `input_game_xinput` and `input_game_xinput_no_override` have not run under Wine yet.

**The delay** from the submit to the program's line, which is no criterion, in the two modes of the `runtime` job (run 49088071427, the case `input`; the program polls the gamepads every 2 ms):

| Steps | Median | 95th percentile | Maximum |
|---|---|---|---|
| 71 gamepad states | 3.7 and 2.8 ms | 12.6 and 12.6 ms | 12.7 and 12.8 ms |
| 45 steps of keys and mouse | 0.1 and 0.1 ms | 0.2 and 0.2 ms | 0.3 and 0.4 ms |

## 6. Keyboard, mouse and cursor in the driver (part 2)

- **Keys.** A table in the driver maps each HID usage to a scan code and a virtual key for a US keyboard. `win32u`'s built-in US tables serve `MapVirtualKey`, `ToUnicode` and key names, since the driver leaves `pKbdLayerDescriptor`, `pMapVirtualKeyEx`, `pToUnicodeEx` and `pGetKeyNameText` to the defaults. The server makes the repeats that Windows programs expect from a held key: the driver turns that on once for each session, so the app submits a held key once. If a device run shows that `GCKeyboard` repeats a held key itself, the router drops the repeats, because it knows which keys are down. NumLock starts off, so the keypad navigates until the user presses it.
- **Mouse.** Motion goes to the server as relative motion, from which it makes the cursor position, mouse messages and raw input. `win32u` gathers motion until a button or the wheel; the driver sends what is gathered before each key too, and at the end of each batch, so events stay in order. Positions go as absolute ones, mapped from the game's picture to the pixel of the monitor that the player sees there: scaled from the picture to the current mode, or through the picture while a game's window is smaller than the monitor, where a touch beside the picture goes to its edge ([display-driver.md](display-driver.md) section 6). A position makes mouse messages and no raw input. **A game that reads raw input therefore gets nothing from touches in the direct mode** of section 9; the trackpad mode, whose motion is relative, reaches it.
- **The cursor is a layer.** The driver keeps a `CALayer` with the cursor's image as a sublayer of the game view's `CAMetalLayer`, and moves it without an animation. Core Animation draws it over the game's image. Drawing it into the game's frame would tie it to the game's frame rate and touch every present of DXMT. The app learns nothing of it, so the bridge needs no cursor member. The layer first shows once the mouse, or a touch that stands for it, was used, so a game played with a gamepad shows no cursor. While the cursor stays hidden, a movement only notes the new place and changes no layer. While it shows, a movement sets the layer's position alone, and the picture only when the cursor, the mode or the view's size changed. After a change of the mode the layer goes where the server then has the cursor, without showing it if it did not show. Its place and its size go through the same picture as the touches. An animated cursor shows its first frame only. `pp_display_detach` removes it, and an attach adds it again. `pSetCursor`, `pSetCursorPos` and `pDestroyCursorIcon` are the entries that it needs; the server's position serves `pGetCursorPos`.

## 7. Capture on iOS

`GameInputCapture.Prepare` may be called from any thread; `Enable` and everything else of the capture and the router is main thread only.

- **Controllers.** `GCController` with the extended gamepad profile: Xbox and PlayStation pads and MFi controllers. A controller without it is ignored. Controllers that attach to the phone are expected to appear the same way (to be confirmed on device). The system's gestures on the Menu and View buttons, and on others such as Share, are turned off while a game shows, so that they reach the game. The Home button stays the system's: it is the way out of a game that hangs.
- **Slots.** A controller takes the lowest free slot and keeps it until it disconnects. A fifth controller is ignored until a slot is free.
- **Keyboard.** `GCKeyboard` gives all keyboards merged. Its key codes are HID usages and go through unchanged.
- **Mouse.** `GCMouse` gives motion only, with up positive, which the mapping turns around. While a mouse is connected, the touches that iOS makes of the mouse itself are ignored, so that a click does not count twice.
- **Pointer lock.** The root view controller prefers a locked pointer while a game shows and a mouse is connected, but not while the menu is open, whose buttons need the pointer. iOS grants it only to a full-screen scene in front. The controller observes the lock state and asks again when the scene becomes active. Motion reaches the game with or without the lock.
- **Release.** When the menu opens, the scene deactivates, or the game's screen closes, the router submits a release of everything that it holds down: neutral gamepads, which stay connected, key releases and button releases. When a keyboard goes away, every key that a keyboard holds is released, and when a mouse goes away, every button that a mouse holds. That is per kind and not per device: with two keyboards or two mice, what the other one holds is released as well. After that, a key or button that is still held counts only once it was released and pressed again; a gamepad's state counts again at once, except for buttons that were held when the menu closed.
- **Who holds what.** A keyboard or mouse can hold the same key or button as a control on the screen or a finger on the picture. The router keeps whether a device holds it and whether something on the screen does (`InputHolders`); the controls and the fingers are counted before that ([control-presets.md](control-presets.md) section 14). The game sees one press, and one release when the last of them lets go. So a tap on the picture does not let go of a mouse button that a control has locked.
- **The menu.** View and Menu held for half a second open the menu (`MenuChord`, [session-flow.md](session-flow.md) section 5). The two presses also reach the game, because holding them back would delay every press of either.
- **The end from the menu.** The app itself presses keys here: the router releases everything that it holds, then submits Left Alt down, F4 down, F4 up and Left Alt up in one batch, also while the app's keyboard is open, and leaves none held. While no input passes it sends nothing ([session-flow.md](session-flow.md) section 3).

### 7.1 The app's own keyboard

A launcher asks for an account, a game asks for a name, and some programs want F5 or Alt+Enter. The button "Open keyboard" in the menu of a game, and a control that a preset gives this action, open a whole PC keyboard over the game. Until S8.5.18 it was iOS's keyboard, which has no such keys and covers half the picture for good.

- **Two pages.** The main one has the six rows of a PC keyboard, 16 letter keys wide. The other one has the keys for moving, a number pad, and nine combinations that are typed by one tap, such as Alt+Enter, Alt+Tab and Ctrl+C.
- **The game shows through.** A slider says how much, from 20 to 100 percent, and a button moves the keyboard to the top, for a program whose box is at the bottom. Both are kept for all programs (`KeyboardOpacity` and `KeyboardAtTheTop` in the app's settings). While it is at the top, the menu's button and the texts stand below it.
- **A key** is down for as long as the finger is on it, and at least 50 ms. Windows makes the repeats of a held key (section 6). Several fingers press several keys.
- **Shift, Ctrl, Alt and Win.** A tap keeps one down for the next key, two quick taps lock it until it is tapped again, and a finger that stays or presses another key meanwhile holds it as on a real keyboard. A key that is down is lit, and a locked one has a ring.
- **A combination** begins with every key up, as a paste does. Its keys go down and up in one batch each, 50 ms apart.
- **Paste** (粘贴) is iOS's own button, so that iOS asks nothing. The text is typed as keys: `UsKeyboard` has the key of each of the 95 printable ASCII characters, of Return and of Tab. Each is down for 50 ms and then up for 50 ms, because a game that reads the keyboard once a frame at 30 frames per second looks every 33 ms. That makes ten characters a second. A key that the player taps meanwhile waits behind the text.
- **A paste begins with every key up,** also those of a hardware keyboard and those that a controller holds by the preset: a key that is down already would not be pressed again, and a held Shift would change the text. What is pressed on them while the text is typed stays as it is, so a character can then be missing or changed.
- **What cannot be pasted.** A character without a key on that keyboard, such as an accent, Chinese or an emoji, refuses the whole text, since half of a name or a password is worse than none, and so do more than 128 characters. A notice says so and does not repeat the text. The text may be a password, so nothing of it is stored, logged or exported.
- **CapsLock and NumLock.** The router counts the presses that went to the game, so it knows whether they are on. While CapsLock is on, pasted letters get Shift the other way round. Windows starts with NumLock off, so the first digit of the number pad in a session, from whatever keyboard, turns it on first, unless the player pressed it already.
- **Opening** lets go of everything that the game holds: gamepads, keys, mouse buttons, and the touches in flight. The on-screen controls are away meanwhile. A touch beside the keyboard stays the mouse, as the preset says ([control-presets.md](control-presets.md) section 14), also where the touch mouse is turned off, because a sign-in has two boxes and the player taps the second one while typing. Controllers, a hardware keyboard and a mouse go on working.
- **What is dropped.** When the keyboard closes, the menu opens, a controller comes or goes, the scene deactivates or the game's screen closes, everything is let go and the waiting keys are forgotten. The keyboard stays open behind the menu, for a controller, and through a short trip out of the app. The question before the end of the game closes it.
- **The place** is `OverGamePlaces.Keyboard`: inside the safe area, at most 848 points wide, with keys as high on both pages, and with room for the menu's button on the other side. As with everything over a running game, no code of ours runs while UIKit lays it out ([game-view-and-overlay.md](game-view-and-overlay.md) section 3): the keys are one picture, and a light lies over the ones that are down.

## 8. The on-screen gamepad

Since S8.5.14 a control preset says what stands on the screen, how it looks and what it sends ([control-presets.md](control-presets.md)). What this section says of the layout, the touches and the look is the gamepad from before, which only the developer mode still offers, for a comparison on the iPhone. The rest holds for both.

It is one controller. It takes slot 0 when a game shows and no controller is connected, hides when one connects, and comes back when the last one is gone. The menu can hide it, after which the game sees no controller in slot 0. With a preset that sends no gamepad, slot 0 stays empty while its controls show (`GameInputRouter.OnScreenSendsGamepad`).

**Shown or hidden at the start** (S8.5.8). The title's effective `play.controls` decides (C-0008 section 2): with `auto`, `onScreen` or no value it shows, with `controller` or `touchOnly` it does not. It counts once for each launch, so what the player changes during a game stays until its end. The pages and the menu offer two of the four, Shown (`auto`) and Hidden (`touchOnly`), because the other two come down to the same for now.

**The layout model** (`PadLayout`) is data: elements of the kinds button, trigger, stick and d-pad. All numbers are relative to the screen, so one layout fits every screen:

- The **frame** is the safe area's full width, and its lowest part of height *u* = min(height, width / 1.96). On most iPhones in landscape that is the whole safe area; on a screen that is closer to square the controls get a little smaller and stay at the bottom, where the thumbs are.
- Every number counts in *u*. An element's x counts from the left edge, from the right edge or from the middle, and its y from the top of the frame. The controls of one thumb so keep their distances on every screen, and nothing overlaps.
- Each element has a hit area larger than what it draws, at least 44 points. Where two hit areas overlap, the element whose center is nearer, measured in its own size, gets the touch.

**The default layout**, `standard`. Sizes are diameters, or width and height:

| Element | x counts from | Center (x, y) | Size | Hit size |
|---|---|---|---|---|
| Left stick | left | 0.20, 0.66 | 0.30 | 0.42 |
| D-pad | left | 0.59, 0.80 | 0.28 | 0.32 |
| Right stick | right | 0.61, 0.80 | 0.30 | 0.36 |
| A | right | 0.235, 0.77 | 0.14 | 0.16 |
| B | right | 0.09, 0.62 | 0.14 | 0.16 |
| X | right | 0.38, 0.62 | 0.14 | 0.16 |
| Y | right | 0.235, 0.47 | 0.14 | 0.16 |
| LT, RT | left, right | 0.12, 0.22 | 0.22 x 0.12 | 0.24 x 0.16 |
| LB, RB | left, right | 0.375, 0.22 | 0.22 x 0.12 | 0.24 x 0.16 |
| View, Menu | middle | -0.12, 0.93 and 0.12, 0.93 | 0.10 | 0.14 |
| L3 | left | 0.43, 0.48 | 0.11 | 0.14 |
| R3 | right | 0.55, 0.48 | 0.11 | 0.14 |

The menu button and the texts over the game keep clear of the controls (`MenuButtonPlaces`, `OverGamePlaces`, S8.5.8). The button stands at the top right, above the triggers: 48 x 44 points, 8 below the safe area, and at least 8 from its right edge and 48 from the edge of the screen. The player can put it elsewhere, and it gives way to whatever control stands there ([control-presets.md](control-presets.md) section 8). The texts stand at the top in the middle, between the bumpers, whose gap is at least 47 % of the safe area's width on every screen. The open menu may cover controls, which take no touch then, but covers them up to their right edge. A test holds all three against the controls on four sizes of screens.

**Touches.** A finger belongs to the element on which it began until it lifts. A finger may slide between the four face buttons, as a thumb does; every other button stays pressed wherever its finger goes. The d-pad has eight directions and a dead center of 20% of its radius. A stick's deflection is the finger's distance from the center over the radius of what is drawn, limited to a circle, with a dead zone of 10% after which it starts at 0. A trigger is fully down or up. Two fingers on one element count once. A cancelled touch counts as lifted.

**Where a touch starts outside every element**, the controls have nothing to hit there, so the pass-through rule gives it to the game view ([game-view-and-overlay.md](game-view-and-overlay.md) section 6).

**The stick's path.** The overlay handles the stick itself, through Avalonia's pointer events. The research feared 60 drags a second; L2's device run measured 118.7 a second for the overlay and 117.6 for the game view ([record](../evidence/2026-12-05-l2-overlay.md)), so the native path of the brief's fallback gains nothing.

**The look** is drawn with no image files: a translucent dark fill with a light outline, which stays visible on dark and bright pictures, and a brighter fill while pressed. Nothing animates, because an overlay that redraws competes with the game; only the element that changed is drawn again. recelilious decides the look and the layout (pending).

## 9. Touch-to-mouse

`TouchToMouse` takes the game view's touches from `TouchReporter`. What a finger does as the mouse belongs to the control preset in use (`PresetMouse`, since S8.5.17): how it moves the mouse, how it clicks, and how fast. The ways, their gestures and their numbers are in [control-presets.md](control-presets.md) section 14. The player changes them in the panel over the game. The router holds them for the running game (`IGameInput.TouchMouse`), and the next touch follows a change. Beside controls that send a gamepad alone a finger on the picture has no effect until the player allows the touch mouse (section 5 there), and the router tells of such a finger (`TouchIgnored`). While the app's keyboard is open, and while the player has turned the on-screen controls off, a finger is the mouse whatever is set.

**Before the first picture** (S8.6.7) a finger is the mouse too, whatever the switch "Disable the touch mouse" says. A game that fails at its start shows a message box of Windows, and beside a gamepad's controls a finger on its button would do nothing, so that the player could not get on. This rule waits for C-0008 1.12, whose section 7 names only the keyboard and the controls that are turned off. `SessionMonitor.IsAwaitingPicture` says whether the game is known to have presented nothing yet, and the overlay asks for the way of the touches again at each reading. It is false wherever nobody can tell, on the Dock path and while the presents cannot be read, and the switch counts there. A program that draws with GDI alone never presents, so a finger stays its mouse for the whole session, which is what a launcher or an installer needs. The change from the mouse to none drops the touches in flight and releases a button that one of them holds; the converter hears of it at the next report of a touch, so a finger that rests keeps its button until it moves or lifts.

A program that is no title, as those of the console, gets the mouse of a new preset: the pointer goes to the finger, a tap clicks, and staying holds. `play.touch`, which chose one of three modes before, stays in the files and is not read any more (C-0008 section 2).

**The picture.** A position counts over the game's picture, which is the whole game view, or, for a title whose `graphics.aspectRatio` names another shape, the rectangle in the middle of it with black beside it ([display-driver.md](display-driver.md) section 3, S8.4.7). A control preset can make the picture smaller, also while the game runs (S8.5.10), and the player can put it at any place of the screen (S8.5.26); `GameView.PictureMoved` tells the touches, and the border around it counts as that black. Each side counts by itself, by what the picture leaves free of the view there: on a side where the picture reaches the edge of the view there is no black, and a finger at the very edge of the glass still means the picture. In direct mode a touch that begins on that black does nothing, so that a thumb that misses a button does not click at the picture's edge, while a drag that leaves the picture stays at its edge. The trackpad's motion is relative, so in that mode a touch counts wherever it begins, and its halves are those of the screen. Not yet verified on device.

## 10. The layout field of C-0008

M6.6 (S6.6.6) added the field to the schema as an optional one (C-0008 section 5), and since C-0008 1.4 it is in the table of its section 2:

| Field | Type | Values | Default |
|---|---|---|---|
| `touchLayout` | string | The name of a layout that the app ships; `standard` is the only one | `standard` |

A name that the app does not know falls back to `standard`, with a warning in the log, so that an older app can read a newer entry. Layouts of the user's own come with the control presets, whose field `controlPresets` takes the place of this one ([control-presets.md](control-presets.md)). They never enter the reviewed database.

**What the loader checks.** The form of the name, not the list of layouts: lowercase ASCII letters and digits joined by single hyphens, at most 64 characters, which is a slug's form (`$defs/layoutName` in the schema, `TitleEntryRules` in Paneport.Core). A value of another form, such as `Standard`, an empty text, a name with a space, one of more than 64 characters or a number, rejects the entry as any invalid value does ([compat-db.md](compat-db.md) section 6). A name that has the form and that this build does not ship loads, so that the fallback above can work.

**The fallback.** `PadLayout.Find` gives the layout of a name, or `standard` for a name that the app does not know, and `PadLayout.Knows` tells the two cases apart. When a launch starts with a name that the app does not know, `GameSessionController` writes one warning to the log, without the name, which comes from a file, and the launch goes on.

**Where the name goes.** `touchLayout` is a preference (C-0008 section 1): the device layer, then the user's defaults, then the reviewed entry, then `standard` (compat-db.md section 4). The result is `EffectiveTitleSettings.TouchLayout`. `GameSessionConfig.TouchLayout` carries it into the session, for a Steam title and a local title alike. `GameOverlayViewModel.Layout` is `PadLayout.Find` of that name, which the view model reads from the controller's configuration whenever the launch phase changes, and `GameOverlayView` hands it to `OnScreenGamepad.Layout`. Setting `OnScreenGamepad.Layout` lets go of every touch, so the view sets it only when the layout changes. The app's own screens offer no choice, since there is one layout.

**The reviewed entries.** A test of the dotnet job requires every entry in `compat/titles/` that names a layout to name one that the app ships, so that the lenient fallback does not hide a typo in a reviewed entry (`CompatDatabaseTests.EveryFileInCompatTitlesLoads`).

## 11. Checks

| What | Where |
|---|---|
| Queue: many producers, order per producer, overflow, summed motion, wake-ups, discard without a consumer, gamepad slots under concurrent writes, under `asan-ubsan` and `tsan` | `tests/native/test_input.c` |
| Binding and struct layout | `tests/Paneport.Interop.Tests/` |
| Conversions, slots, blocking and release, the menu chord, layout, hit mapping, sticks, touch-to-mouse | `tests/Paneport.Core.Tests/Input/` |
| Taps and drags on the drawn controls, pass-through | `tests/Paneport.UI.Tests/` |
| The layout field: its form, the default, the precedence, the hand-over to the session, the warning for a name that the app does not ship, and the overlay's layout | `tests/Paneport.Core.Tests/Compat/`, `tests/Paneport.Core.Tests/Sessions/` and `GameOverlayGamepadTests` in `tests/Paneport.UI.Tests/`; the schema's side in `tests/compat/` and `tools/CheckCompat.cs` (compat-db.md section 8) |
| A scripted sequence through Wine to `input.exe` | `tests/win32/programs/input.c`, `tests/runtime/cases/input.json` and `tests/runtime/harness/input_script.c`: the case `input` plays more than 50 gamepad states and more than 30 key and mouse events in lockstep, with two bursts, and compares the whole transcript; the planted case `input_wrong_line` must fail |
| The release of everything after a loss | The last steps of the same case. With F5 and the left button held, F9 makes `input.exe --stall` stop reading. The harness fills half of the host's queue with a key that the driver does not know, presses F6, fills the rest until the host drops an event, and submits the three releases, each of which the host must drop. A gamepad state then lets the program read on, and it must see F6 go down and after that F5, F6 and the button come up, and the next key as usual. That each release was dropped, and that a queue that somebody reads fails the step, is tested in `tests/runtime/unit/test_input_script.c` |
| The gamepad states through `xinput1_3.dll` and `xinput9_1_0.dll` | `tests/runtime/cases/input_xinput1_3.json` and `input_xinput9_1_0.json`, the same script with `"input": "pads"` and no display |
| The gamepad states through `Windows.Gaming.Input` | `tests/win32/programs/gaming_input.c` and the script of `"input": "gaming_input"` in `tests/runtime/harness/input_script.c`: `gaming_input` plays every button, both ends and the rest of each axis, four slots at once, and controllers that leave and come back; `gaming_input_xinput` plays the same with a controller there before the game asks, which the list holds at once, and compares the readings with XInput's, except those of a gamepad that was not used yet; `gaming_input_lists` plays it for a game that registers no handler; `gaming_input_no_pad` finds empty lists, which it also does without a bridge, and can also run in multi mode |
| The gamepad states through DirectInput and `joyGetPosEx` | `tests/win32/programs/direct_input.c` and the scripts `"direct_input"` and `"joysticks"` of the same file: `direct_input` plays every button, the hat, both ends and the rest of each axis, four slots, a buffer that overflows, a loss and a return; `direct_input_xinput_first` asks XInput and WMI first, `direct_input_old` uses `dinput.dll` with version 7, `direct_input_joysticks` winmm, and `direct_input_no_pad` finds no pad. The expected output holds the names and properties listed in the program's first comment, and at each count how many gamepads WMI, SetupDi and raw input name |
| One pad for a game that asks XInput and DirectInput | The script `"one_pad"` in `direct_input_by_wmi`, `direct_input_by_setup`, `direct_input_by_raw`, `direct_input_by_path` and `direct_input_by_ids`, one case for each way of section 5. Each ends with one pad, which the game would count as two if its way failed |
| A game's own XInput in its folder | `tests/win32/libraries/xinput1_3.c`, our stand-in, with `tests/runtime/cases/input_game_xinput.json` and `input_game_xinput_no_override.json`. `SessionConfigCaseTests` in `tests/Paneport.Core.Tests/Sessions/` holds the first case's `WINEDLLOVERRIDES` to the one that the app sets |
| The L6 smoke program's controls, in one session with its image, tone and memory checks | `tests/win32/programs/smoke.c`, `tests/runtime/cases/smoke.json` and the smoke script of `tests/runtime/harness/input_script.c`: `"input": "smoke"` plays 13 states of slot 0 in lockstep; the program prints each state and what it does to the triangle, and the harness then reads the color that the A button gave the triangle (S6.0.1) |
| Touches on a window that is smaller than the monitor | `tests/win32/programs/small_window.c`, `tests/runtime/cases/small_window.json`, `small_window_upscaled.json` and `x86_small_window.json`, and the script "window" of `tests/runtime/harness/input_script.c` ([display-driver.md](display-driver.md) section 8). `tests/runtime/unit/test_input_script.c` works out each line of the script from the rule |
| The end of a process while it takes input (S8.1.4) | `tests/win32/programs/proc_input.c`, `tests/runtime/cases/kill_in_input_drain.json` and its script in `tests/runtime/harness/input_script.c`: `"input": "drain"` sends keys to the program and moves to its children, which are terminated while they take them, and after each end the next key must still reach the program. `kill_in_input_drain_posted` is the same without the host's queue and the driver: the program posts the messages itself |
| The app's own keyboard: each row and block of the layout, the key of every character, what a tap, two taps and a hold do to Shift and its like, combinations, CapsLock and NumLock, the times seen by a game that polls at 30 frames per second, the bound, every reason to let go, the refusals, random fingers after which nothing is down | `KeyboardLayoutTests`, `GameKeyboardTests`, `UsKeyboardTests`, `InputsTogetherTests` and `OverGamePlacesTests` in `tests/Paneport.Core.Tests/Input/`, `ControlLetGoTests` beside them in `Controls/`; what it shows in `GameOverlayKeyboardTests` of `tests/Paneport.UI.Tests/` |
| The characters that a Windows program gets from those keys | `tests/runtime/cases/input_text.json`: `"input": "text"` presses the key of every printable ASCII character, Tab, Backspace and Return, and `input.exe` prints each `WM_CHAR`. `UsKeyboardTests` holds the script's keys to the app's table. The case presses a key down and up in one batch; the app's times are the unit tests' |
| A game that is asked to close with Alt+F4 | `tests/win32/programs/closing.c`, `tests/runtime/cases/closing.json` and `x86_closing.json`, and the script `"close"` of `tests/runtime/harness/input_script.c`: it presses the left Alt key and F4 (usages 0xE2 and 0x3D) and releases both. `DefWindowProcW` makes `WM_CLOSE` of that for every window that leaves these keys to it. The program then writes a save and a registry value, and the case expects its lines in this order and exit code 0 |
| The load order that a game's session asks for | `tests/Paneport.Core.Tests/Sessions/GameSessionConfigTests.cs` |

**The developer screen** "Input" of the device test flavor shows what the host received: the state of each slot, and the last keys and mouse events, with a count of dropped ones. Touches on that page are the page's own and are not shown. The host's test builds let it take the events in the driver's place, so it needs no session. The page asks GameController its first questions (`GameInputCapture.Prepare`: the controllers, the keyboard, the mice) on a thread of the pool and starts the capture on the main thread only when they are answered. A run on an overloaded machine blocked the UI thread for 684 seconds in this start (CI run 50369015209), and the likely cause is the system service behind those questions; no stack was taken, so that is not shown. `Enable` still asks the same three on the main thread afterwards, so the change is a likely mitigation and not shown to remove or bound the block. A page that is shown again while the questions are out waits for the same ones; the menu makes a new page at each visit, which asks again. The page says "Starting the capture." and, after 5 seconds, that the service has not answered. The rules of that start (a page left meanwhile, a page opened again, an answer that comes late or twice, the slow text, a failed hand-over to the UI thread) are in `InputStartGate`, which is pure and tested in Paneport.Core.Tests with a question that does not return. So that the next stall shows where it stands, the page marks the calls of its start and stop that leave the process or may wait (`WalkMarks`): `ConsumeInput`, `Capture.Enable`, setting `Router.IsActive`, the end of the capture's lease, and the release of the consumer, and it marks that the question to GameController is out, with its start time. The walk's heartbeat writes the mark as `ui-step=<name>` and the age of the question as `input-prepare=<seconds>s`, only when they are set, and the walk's verdict repeats them (ios-app-head.md section 10). A stall in a marked step names the call. A stall outside every step while `input-prepare` is set would point at GameController doing its work on the main queue, which no call of the page marks. The marks are read without a lock.

**The player's page** "Input check" opens from Settings and needs neither a session nor JIT. The native page over the same view model is in [native-pages.md](native-pages.md) section 17; what follows on the view model and on reading the devices holds for both. It draws each connected controller with its name, its buttons, sticks and triggers, gives the held keys, the mouse and the fingers on a touch area in words, and says what to do without a controller and how the menu opens (section 7). It names only what is held now, forgets it when its reading ends, and logs none of it.

- **What it reads.** The view model takes an `IInputCheckSource`. On the device that is `DeviceInputCheck`: a `GameInputRouter` and a `GameInputCapture` of its own, so the slots and `PadMapping` are a game's, with the page as the sink; nothing goes to the host.
- **One reader at a time.** GameController keeps one handler per device, so two captures would take the input from each other. `DeviceGameInput.Starting` ends the page's reading before a game's capture turns on, and none begins while the app's capture is on. The reading also ends when the page is left and when the app goes to the background; after the background it starts again, and after a game only when the page is opened again.
- **The screen stays on** while the page reads, through a hold on `ScreenAwake` as in a game, because a player who tests a controller, a keyboard or a mouse does not touch the screen, and iOS's idle timer is known to follow touches. The hold ends with the reading.
- **The start** follows the rules of `InputStartGate` too. Settings makes a new page at each visit, so `DeviceInputCheck` keeps the question to GameController that is out, and all visits wait for the same one. The page sets no `WalkMarks`, because it is the player's app and the marks belong to the device test flavor. A walk that stalls on it names the page, `Developer > Input check`, and gives the age of the UI thread's ping, without `ui-step` and `input-prepare`.
- **Screen readers.** The drawing is hidden from them, since its controls have names and no state. The page's line below it says what is pressed, in words.
- **Keys.** While the page reads or is about to, every key that reaches the app's window is dropped before the focus sees it, so no key and no button that arrives as one can leave the page. A tap on Back does.
- **What both pages share.** `InputState` (the events summed up to what is held), `InputNames` and `InputStartGate` are in Paneport.Core. The list of the last events, `InputEventLog`, stays with the developer screen, because the player's page must keep no list of keys.
- **Tests.** `InputStateTests`, `InputNamesTests` and `InputCheckViewModelTests` in `tests/Paneport.Core.Tests/`, and `InputCheckPageTests` in `tests/Paneport.UI.Tests/`, over a fake source with the real router. `DeviceInputCheck` is not yet verified on device: the names that iOS gives, what a controller does to the focus outside Avalonia, that the screen stays on, and that VoiceOver passes over the drawing.
- **Whether the same arrives inside Windows** says the check program, a title of the library ([session-flow.md](session-flow.md) section 2.4), whose page the last row of the native page opens. The page itself says only what iOS gives to Paneport.

**The console's programs.** `smoke.exe` and the other programs that draw get the input from the same class as a game, `DeviceGameInput`, which the console's screen (`tests/device/ConsoleScreen.cs`) starts after it has shown the display and stops before it takes the display away. The screen draws no on-screen gamepad, so it turns the router's wish for one off while it shows: without a controller, slot 0 is empty. It has no menu, so View and Menu do nothing beyond reaching the program. A touch outside "End program" is the mouse in the mode of the settings. While a mouse is connected the pointer is locked, so "End program" is pressed with a finger. Not yet verified on device.

## 12. Open items

- What the harness does not show of sections 4 to 6: most keys of the driver's table that make no character, of which the script presses a choice; the repeats of a held key; and the cursor, whose picture, mask, hot spot and place nothing reads back.
- Written and not run under Wine yet: the release of everything after a loss, `xinput9_1_0.dll`, a game's own XInput in its folder (section 5, Evidence), and `Windows.Gaming.Input` and DirectInput, whose sources ran their whole scripts only as Windows DLLs with a stand-in for the bridge. No run compared them with Windows and a real controller.
- Known limits of the driver: NumLock starts off; an animated cursor shows its first frame only; and a program that sets the cursor in the same moment as the user moves it can leave the layer at the older place until the next movement.
- On the device: the cursor's picture over a game; every controller kind, the phone-attached ones first; pointer lock on an iPhone, for which the research found no source; mouse motion that lags while locked; and the keyboard while the overlay shows.
- The app's own keyboard on the device: whether the keys are large enough for two thumbs, whether a character is lost or doubled in a real launcher, and whether iOS's paste button works over a running game.
- Known limits of the app's own keyboard: the picture does not move, so the player moves the keyboard; the lights of CapsLock and NumLock are not shown, and a program that turns them itself is not noticed; and if the app's main thread stands still for more than 250 ms while a key is down, the letter repeats.
- Text beyond a US keyboard (accents, Chinese, emoji), which would need a way for characters through the host and the fork.
- Haptics, a layout editor, keyboard layouts other than US, and gamepads for RawInput.

## 13. Sources

- The Wine 11.20 sources of this project's fork at `b9a7cd797dd11b2d4d2037ab0a2ca5a1205b378d` (LGPL-2.1-or-later), read for the paths of sections 4 to 6. The `winemac.drv` of the same tree was the model for how the driver makes the pictures of cursors, which is allowed inside the fork (C-0001 section 6): `cursor.c` carries its copyright lines and licence.
- Research notes [precedents_and_ux_layer.md](../research/precedents_and_ux_layer.md) KQ4, which names Apple's pages on `GCController`, `GCKeyboard`, `GCMouse` and `prefersPointerLocked`, [wine_on_ios.md](../research/wine_on_ios.md) KQ3 and [avalonia_ui_layer.md](../research/avalonia_ui_layer.md) sections 3.1 and 4. Apple's pages were not read again in this stage.
- The names and values of XInput's button masks and of the HID usage page 7, as the author knows them.
- No code of another product was read or copied (C-0001 section 6).

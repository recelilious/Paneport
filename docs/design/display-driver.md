# Display driver

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-03T08:27Z |

Back to the [design index](README.md).

This document describes stage M5.1 (see the [L5 brief](stages/L5-one-triangle.md)): `wineios.drv`, the display driver of the Wine fork's single-process mode, the host's display API that hands it the game view's layer, and the harness's layer host. Input (M6.1), HDR, several monitors and DXMT (M5.2) are out of its scope.

Nothing here has run on a device. What only a device can show is **not yet verified on device**. The [L5 brief](stages/L5-one-triangle.md)'s session log says which CI run first built the driver and passed the cases.

## 1. Parts

| Part | Where | What it does |
|---|---|---|
| Display API | `src/native/include/paneport/display.h`, `src/native/host/display.c` | The app attaches, resizes and detaches a `CAMetalLayer` ([native-host.md](native-host.md) section 7.1) |
| Bridge, version 3 | `paneport/wine_bridge.h` | `get_display` and `set_display_handler`, through which the fork reads the display and hears of its changes |
| Driver | `dlls/wineios.drv` of the fork | The monitor, its modes, the windows and the presents |
| Selection | `dlls/win32u/driver.c` and `winstation.c`, `dlls/ntdll/unix/paneport.c` of the fork | Which driver a session gets, and the desktop window |
| Layer host | `tests/runtime/harness/layer_host.m` | The harness's layer and its readback |
| Cases | `window.exe`, `tests/runtime/cases/display_*.json`, `tests/runtime/planted/display_wrong_color.json` | The checks of section 8 |

The driver links CoreGraphics, Foundation, Metal and QuartzCore, and neither UIKit nor AppKit, so the macOS harness runs the same driver with a layer of its own. `eng/mac/build-wine-ios.sh` fails when a Unix library for iOS links UIKit or AppKit.

## 2. Which driver a session gets

In single-process mode, `win32u` does not read the driver's name from the registry. At the first use of a window or a device context it asks the bridge:

- **A display is attached:** it loads `wineios.drv` in the Windows process, as upstream loads the driver that the registry names.
- **None is attached:** it takes the null driver, whose windows work and show nothing. Attaching a display later in the session does not change the driver.

**The rule for what a prefix lacks.** An update of the template never rewrites the registry of an installed prefix ([runtime-ios.md](runtime-ios.md) section 7). What a version of the runtime needs is therefore set by the session when it starts, and never by a registry value that only a new template has. The template keeps `Graphics=null`, which `wineboot` needs while CI makes the template, and single-process mode ignores it. The template's version is 2, because the template's `drive_c/windows` gains the file `wineios.drv`, which an update copies into an installed prefix.

**The desktop window.** Upstream starts `explorer.exe`, which owns the desktop window. One Windows process runs per session, so `win32u` asks the server to create the desktop window without an owner, as it does for services. The driver gives it the monitor's size, at the start and after each change.

## 3. The monitor and its modes

- **Pixels.** The app reports points, a scale and a refresh rate. The host turns them into pixels, and Windows programs see one monitor of that size at 96 DPI. A touch at a point maps to the point times the scale, times the mode's size, divided by the native size (M6.1).
- **Modes.** The native size and 3/4, 2/3, 1/2 and 1/3 of it, rounded down to even numbers, with 32 bits per pixel, at the screen's refresh rate and at 60 Hz when that rate is higher. All have the screen's aspect ratio, and the layer scales each to the full screen. With more than one mode, `win32u` makes no virtual modes of its own.
- **A resize** keeps the ratio that the program chose. A program that asks for a common size that is not in the list, such as 1280x720, gets no exact match; M6.6 decides whether the list needs such sizes.

## 4. A change of the display

1. The app calls `pp_display_attach`, `pp_display_resize` or `pp_display_detach` on the main thread. The host calls the driver's handler inside the call.
2. The handler takes the driver's one mutex, stores the values, changes the layer, and writes a byte to the pipe of every thread that has a window. It calls nothing of `win32u`.
3. The pipe's read end is the file descriptor of the thread's message queue, so the thread runs `pProcessEvents`. The first thread to arrive handles the change: it has `win32u` read the devices again, resizes the desktop window, has the windows that covered the old monitor cover the new one, and broadcasts `WM_DISPLAYCHANGE`.

Every present holds the mutex. `pp_display_detach` therefore returns only when the driver has stopped using the layer, after waiting for the last command buffer. The size stays after a detach, so programs keep running; their images go nowhere until a layer is attached again. `nextDrawable` can block for up to one second, and a display call on the main thread then waits as long.

**The layer's owner.** Section 3 of `game-view-and-overlay.md` (M2.1) says what every owner of the layer does. The driver and the app share it:

| Rule | Who does it |
|---|---|
| The drawable size changes only after the GPU is done with the old one | The driver waits for its last command buffer before a present of another size |
| The last command buffer is scheduled before the scene deactivates, and nothing is submitted until it is active again | The app calls `pp_display_detach` when the scene deactivates, which waits for the last command buffer to complete, and `pp_display_attach` when it is active again. The driver then presents the windows anew without the program painting |
| `GameView.SizeChanged` is followed | The app calls `pp_display_resize` |
| The layer is returned on `RootViewController.Replaced` | The app calls `pp_display_detach` and then `ReturnLayer` |

The app's side is L5's integration, which the device checks. A graphics layer that presents into the layer itself (M5.2) must follow the same rules: today, a detach does not stop it.

## 5. Windows drawn with GDI

Each top-level window keeps a copy of its pixels, which its surface's flush updates. The driver paints the visible windows from the bottom to the top into one image of the mode's size and presents it. Per-pixel alpha blends; the constant alpha and the color key of layered windows, and window regions, are not applied yet. A whole image is made for each flush, which is enough for launchers and message boxes and is not meant for games.

## 6. The layer

The driver sets every property that it relies on at each present: the device, `BGRA8Unorm`, the sRGB color space, `framebufferOnly` off, and the drawable's size, which is the mode's size.

A swapchain presents into the layer itself. `iosdrv_client_surface_acquire_layer` gives the layer to a client surface until it is detached or destroyed, and the driver presents nothing meanwhile. Which entry point DXMT needs is open for M5.2. `vulkan.c` maps `VK_KHR_win32_surface` to `VK_EXT_metal_surface` on the same layer; the project bundles no Vulkan implementation, so nothing runs that code.

## 7. The harness's readback

**What was tried.** The GitHub macOS runner has a Metal device, `Apple Paravirtual device`. In run 47063875326 the layer's presents completed, every drawable's `presentedTime` was 0, and a `CARenderer` over the layer read 0 at all five points. Nothing shows that the runner composites the layer. This stage takes a `presentedTime` of 0 to mean that the system reported no time at which it showed the drawable; Metal's documentation was not consulted (section 9).

**What is used.** The harness's layer is a `CAMetalLayer` subclass that adds a presented handler to each drawable and copies the drawable's image there.

| What the readback shows | What it does not show |
|---|---|
| The presented handler of each drawable runs, and the drawable's own image, at the size that the presenter chose, has the expected colors | That the system composites the image, its scaling to the layer, the color management and the screen: **not yet verified on device**, for the device steps of L5 |

**What the runs printed.** The layer self-test of S5.1.6 presents known images without Wine, checked in both sanitizer presets in run 47065704724 (all three cases passed) and printed in run 47067303488. There the device was `Apple Paravirtual device`, the images were 800 x 400, 320 x 200 and 600 x 960 pixels, every point read exactly the expected value, and `presentedTime` was 0.000000 for every image. So the handler runs on the runner although no time of showing is reported.

## 8. The cases

`display_landscape` and `display_tablet` attach two sizes before the session starts. `window.exe` prints the monitor, the modes and its client size, and fills its window; the harness reads five points within 2 of 255 per channel, resizes the layer and the display, and reads the second fill. It then detaches the display and attaches it again, as the app does around a deactivation, and the second fill must arrive in a new present. At last it detaches the display and makes a file that the program polls, and the program paints once more and exits with 0. The harness also checks that the runtime logged `display driver: wineios.drv` for these cases and for no other. The planted case `display_wrong_color` paints another color than its line says and must fail. (The harness stops following a case whose image is wrong, so the program also fails for want of the resize; the check in CI looks for the color that was read.)

**First run.** In run 47069663475 both cases passed in pool mode, and `display_landscape` in single mode too, on the modules of the branch put into `main`'s cached Wine install. Every point read exactly the painted color, at 2622 x 1206 and 1206 x 2622 pixels and at 2048 x 1536 and 2360 x 1640; `presentedTime` was 0.000 in every image; no fork or exec was trapped, and no executable page lay outside the pool. Run 47073679664 repeated that with the detach and attach of section 4: the second fill arrived again in a new present. Wine logs two errors of its own for such a session, which are harmless here: `Wine was built without Vulkan support`, and `Failed to create internal root context`, because the driver has no OpenGL.

The display cases need a session, so they run in single and pool mode and are skipped in multi mode. They need no driver selection of their own: attaching a layer selects the driver.

## 9. Public material consulted

- The Wine 11.20 sources of this project's fork (LGPL-2.1-or-later). `winemac.drv` is adapted in `event.c`, `window.c` and `vulkan.c`, which keep its copyright lines; `winewayland.drv` was read for the driver interface.
- No page of Apple's documentation was opened for this stage. The use of `CAMetalLayer`, `MTLDrawable` and `CARenderer` was written from general knowledge and is checked by the harness's cases only.
- No code of another product was read or copied (C-0001 section 6).

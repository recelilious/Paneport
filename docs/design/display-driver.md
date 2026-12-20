# Display driver

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-03T13:40Z |

Back to the [design index](README.md).

This document describes stage M5.1 (see the [L5 brief](stages/L5-one-triangle.md)): `wineios.drv`, the display driver of the Wine fork's single-process mode, the host's display API that hands it the game view's layer, and the harness's layer host. Input (M6.1), HDR, several monitors and DXMT (M5.2) are out of its scope.

Nothing here has run on a device. What only a device can show is **not yet verified on device**. The [L5 brief](stages/L5-one-triangle.md)'s session log says which CI run first built the driver and passed the cases.

## 1. Parts

| Part | Where | What it does |
|---|---|---|
| Display API | `src/native/include/paneport/display.h`, `src/native/host/display.c` | The app attaches, resizes and detaches a `CAMetalLayer` ([native-host.md](native-host.md) section 7.1) |
| Bridge, version 3 | `paneport/wine_bridge.h` | `get_display` and `set_display_handler`, through which the fork reads the display and hears of its changes |
| Driver | `dlls/wineios.drv` of the fork | The monitor, its modes, the windows and the presents |
| Selection | `dlls/win32u/driver.c`, `winstation.c` and `window.c`, `dlls/ntdll/unix/paneport.c` of the fork | Which driver a session gets, and the desktop window |
| Layer host | `tests/runtime/harness/layer_host.m`, `main_loop.m` | The harness's layer, its readback and the threads of its changes, and the waits of the child's main thread, which run the main run loop |
| Cases | `window.exe`, `tests/runtime/cases/display_*.json`, `tests/runtime/planted/display_wrong_color.json` | The checks of section 8 |

The driver links CoreGraphics, Foundation, Metal and QuartzCore, and neither UIKit nor AppKit, so the macOS harness runs the same driver with a layer of its own. `eng/mac/build-wine-ios.sh` fails when a Unix library for iOS links UIKit or AppKit.

## 2. Which driver a session gets

In single-process mode, `win32u` does not read the driver's name from the registry. At the first use of a window or a device context it asks the bridge:

- **A display is attached:** it loads `wineios.drv` in the Windows process, as upstream loads the driver that the registry names.
- **None is attached:** it takes the null driver, whose windows work and show nothing. Attaching a display later in the session does not change the driver. The app therefore keeps the layer attached until the driver has loaded (section 4).

**The rule for what a prefix lacks.** An update of the template never rewrites the registry of an installed prefix ([runtime-ios.md](runtime-ios.md) section 7). What a version of the runtime needs is therefore set by the session when it starts, and never by a registry value that only a new template has. The template keeps `Graphics=null`, which `wineboot` needs while CI makes the template, and single-process mode ignores it. The template's version is 2, because the template's `drive_c/windows` gains the file `wineios.drv`, which an update copies into an installed prefix.

**The desktop window.** Upstream starts `explorer.exe`, which owns the desktop window. One Windows process runs per session, so `win32u` asks the server to create the desktop window without an owner, as it does for services. The driver gives it the monitor's size, at the start and after each change. Its handle names the creating process, which has no window structure for it, so `get_win_ptr` in `window.c` answers that it is the desktop window. Without this `GetAncestor` with `GA_ROOT` failed for every top-level window, and a swapchain got no view (run 47144934199).

## 3. The monitor and its modes

- **Pixels.** The app reports points, a scale and a refresh rate. The host turns them into pixels, and Windows programs see one monitor of that size at 96 DPI. A touch at a point maps to the point times the scale, times the mode's size, divided by the native size (M6.1).
- **The render scale** (M6.6, S6.6.3). A title's `renderScale` is the lever that a hot device needs, and it goes through this size: the app gives the host the screen's scale times the entry's `renderScale` as the scale, which the host takes from 0.5 to 8 (`GameGraphics.HostScale` clamps it), so a render scale of 0.5 on a screen of scale 3 makes a monitor of the points times 1.5. The program draws into a smaller back buffer and the layer scales the picture to the full screen, as it does for a lower mode below. Touches are not affected: they are positions across the view (the touch mapping above and [input.md](input.md)). The harness case `d3d11_triangle_half` shows that a program renders correctly on the smaller monitor; the size of the back buffer, how the stretched picture looks on the phone, and what the scale saves in frame time and heat, are device findings. MetalFX upscaling (`metalFx`) is a separate setting that nothing reads yet.
- **Modes.** The native size and 3/4, 2/3, 1/2 and 1/3 of it, rounded down to even numbers, with 32 bits per pixel, at the screen's refresh rate and at 60 Hz when that rate is higher. All have the screen's aspect ratio, and the layer scales each to the full screen. With more than one mode, `win32u` makes no virtual modes of its own.
- **A resize** keeps the ratio that the program chose. A program that asks for a common size that is not in the list, such as 1280x720, gets no exact match; M6.6 decides whether the list needs such sizes.

## 4. A change of the display

1. The app calls `pp_display_attach`, `pp_display_resize` or `pp_display_detach` on the main thread. The host calls the driver's handler inside the call.
2. The handler takes the driver's display mutex, stores the values and the layer, and writes a byte to the pipe of every thread that has a window. It changes no layer, except that a detach takes the cursor's layer out of the old layer, without a commit; the main thread sets the new layer's properties later, in the job of section 6, once a presenter asks for them. The list of the pipes has a lock of its own since M6.1, which the handler takes under the mutex. It calls nothing of `win32u`.
3. The pipe's read end is the file descriptor of the thread's message queue, so the thread runs `pProcessEvents`. The first thread to arrive handles the change: it has `win32u` read the devices again, resizes the desktop window, has the windows that covered the old monitor cover the new one, and broadcasts `WM_DISPLAYCHANGE`.

An image of the windows is presented under the mutex, and a swapchain's present is counted under it from its drawable to its completed command buffer (section 6). `pp_display_detach` therefore returns only when the driver has stopped using the layer, after waiting for the last command buffer. The driver keeps the size after a detach, so programs keep running and their images go nowhere until a layer is attached again. The host itself forgets the size. `nextDrawable` can block for up to one second, and a display call on the main thread then waits as long. The main thread's job of section 6 is the one user of the mutex that never waits for it: it takes it with a trylock and comes back a few milliseconds later, because its commit may lay out the app's views, which may call the display functions and so the handler.

**The layer's owner.** Section 3 of [game-view-and-overlay.md](game-view-and-overlay.md) (M2.1) says what every owner of the layer does. The driver and the app share it:

| Rule | Who does it |
|---|---|
| The drawable size changes only after the GPU is done with the old one | A presenter waits for its last command buffer before it asks for another size, and the main thread sets a size only while no present is pending and the last image of the windows has completed |
| The last command buffer is scheduled before the scene deactivates, and nothing is submitted until it is active again | The first half: the app calls `pp_display_detach` when the scene deactivates, which waits for the last command buffer that presents, and `pp_display_attach` when it is active again. The driver then presents the windows anew without the program painting. The second half is not met: DXMT goes on submitting without a layer, as the text on the background below says |
| `GameView.SizeChanged` is followed | The app calls `pp_display_resize` |
| The layer is returned on `RootViewController.Replaced` | The app calls `pp_display_detach` and then `ReturnLayer` |

The app's side is `GameDisplay` in Paneport.iOS, which the game screen and the console of the device test flavor both use (L5). It is not yet verified on device. A graphics layer that presents into the layer itself (M5.2) must follow the same rules (section 6).

**In the background** (decided in L5). Presentation pauses through the detach, and nothing else stops the program:

- The app detaches when the scene deactivates, so also under the Control Center, and attaches again when the scene is active. The detach waits for the last present, so no drawable is in flight when the app enters the background.
- **Until the driver has loaded, the layer stays attached**, because a session that finds none at its program's first window has no picture until it ends (section 2), and nothing uses the layer before that. From the attach on, the app asks `pp_display_driver_loaded` four times a second whether the driver has registered its handler. The driver registers a moment before it reads the display, so the app counts it as loaded at the check after the one that first saw it, and then takes the layer of a scene that is still inactive. `LayerAttachment` of Paneport.Core holds the rule, with unit tests of the order "inactive, driver loads, active"; `layer_stays_until_the_driver_has_loaded` in `tests/native/test_display.c` checks the host's side.
- The session goes on without a layer. `next_drawable` gives none after a pause of 16 ms (section 6), so a Direct3D program runs at about 60 frames per second whose images go nowhere, until iOS suspends the app. Its clock and its frame count go on in that time, and stop with the suspension.
- DXMT still submits its render passes in that time. **Whether iOS refuses them is not yet verified on device.** DXMT logs a refused command buffer as `Device error at frame` (`src/dxmt/dxmt_command_queue.cpp`, line 201, at the fork's commit 9020b40d) and goes on, so a refusal costs the content of frames that nobody sees. L5's gate looks for that line.
- If the device shows that a refusal does more harm than that, the program has to stop before it submits anything. That needs a `next_drawable` that blocks while no layer is attached, which is a change of the Wine fork.
- The app never freezes the program's threads: a thread that is stopped while it holds a lock would block the others ([session-flow.md](session-flow.md) section 5).

**Thread control and the mutex.** Thread control ends and suspends guest threads with SIGUSR1 and SIGUSR2, and the host's main thread takes the same mutex in the handler. The lock of the pipes and the mutex of the input's drain, with the order of all three, are in section 4 of [input.md](input.md); the same rule holds for them. A thread that ended inside the mutex would block the main thread for good. Every user therefore takes the mutex through `iosdrv_lock` and `iosdrv_unlock`, which block the signals of `server_block_set` before the mutex is taken and restore the mask after it is given back, or through `iosdrv_trylock`, which the main thread's job of section 6 uses. The interruption then comes once the thread holds nothing. The driver's start blocks the same signals around its calls of the bridge ([single-process-wine.md](single-process-wine.md) section 7). The case `display_terminated` checks it (section 8).

## 5. Windows drawn with GDI

Each top-level window keeps a copy of its pixels, which its surface's flush updates. A window that is destroyed, or that `SetParent` makes a child, loses its entry, and the driver composes the rest again. The driver paints the visible windows from the bottom to the top into one image of the mode's size and presents it. Per-pixel alpha blends; the constant alpha and the color key of layered windows, and window regions, are not applied yet. A whole image is made for each flush, which is enough for launchers and message boxes and is not meant for games.

## 6. The layer

The layer has every property that the driver relies on before the driver presents into it: the device, `BGRA8Unorm`, the sRGB color space, `framebufferOnly` off, and the drawable's size, which is the mode's size. The layer may have had another owner before, so the driver does not assume them; it no longer sets them at each present, though.

**Only the process's main thread changes the layer** (L4, 2026-12-19). A transaction of Core Animation that a thread commits lays out, on that thread, every layer of the window that needs layout at that moment, managed views among them, and a managed view called on a guest thread attaches the thread to Mono on a stack that is not Mono's (C-0005 section 4). On the phone the cursor layer's transaction, which a guest thread committed when the driver loaded, made Mono assert in L4's step 8. The driver used to commit on guest threads in four places: the cursor's layer when the driver loads and when the cursor changes, and the layer's properties before each image of the windows and at a swapchain's first drawable. Now it changes the layer, adds the cursor's layer and commits only on the main thread, in one job on the main dispatch queue (`apply_job` in the fork's `layer_ios.m`):

- **Asking.** A thread that needs something of the layer notes it under the mutex and posts the job with `dispatch_async_f`. An atomic flag keeps one job on its way, so a moving mouse cannot fill the queue. No thread ever waits for the main thread, which may sit in `pp_session_stop` or in the display handler.
- **The job.** It takes the mutex only with a trylock and copies what it needs. Then it releases the mutex and sets the layer inside a transaction of its own, with actions disabled. Its commit lays out the app's views, which may call `pp_display_resize` and so the handler. Afterwards it notes the result under the mutex. It comes back 4 ms later when the mutex is busy, when it finds itself inside its own transaction, or when the GPU is not yet done with the layer: it sets properties only while no present of a swapchain is pending and the last image of the windows has completed.
- **The properties.** A presenter waits for the GPU as before, then asks for its properties with a request, and skips its images until the layer has them. One record says which request the layer has, and an attach or a detach clears it, so a new layer gets the properties anew. The job sets the device (the swapchain's, or the system's when the layer has none), the pixel format, the color space, `framebufferOnly` off, `opaque` for a swapchain, and the drawable's size. When several presenters ask, the last one wins, and a request whose presenter no longer has the layer is dropped; that presenter asks again with its next image.
- **Skipped frames.** The windows' composer skips its image while the layer lacks the windows' properties. Once the job has set them, a thread that has a window composes the windows again (`iosdrv_compose_later`), since nothing else would present them. A swapchain's frame gets no drawable meanwhile (below). So the first image after an attach, after a resize and at a swapchain's start comes after at least one turn of the main run loop. A known limit: the skipped image of the windows is composed only when a thread that has a window next handles its events. A program that paints and then does not wait for messages (`ShowWindow`, `UpdateWindow`, `Sleep`) shows nothing after an attach or a change of the size until it handles messages or paints again, where the driver presented at once before. Programs that pump messages, `window.exe` and games among them, are not affected; L5's device checks are the place to look for it. A view sets its properties anew without a skipped frame when none of them changed (`set_properties`, `set_colorspace`).
- **The cursor.** The cursor's functions only store its picture and place. The job makes the cursor's layer when the cursor first shows, so a session without a mouse never has one, and moves it. A detach takes the cursor's layer out of the old layer before the handler returns, on the main thread and without a commit, because the handler runs under the host's lock and the driver's.
- **Drawables.** They are taken and presented on the presenting threads, outside any transaction, and `presentsWithTransaction` stays off.

The host's main thread therefore serves the main dispatch queue while a display is attached (`paneport/wine_bridge.h`). UIKit's run loop does that in the app, and the harness's child runs the main run loop wherever it waits (section 8). Inside the host's calls, `pp_session_stop` and `pp_display_detach` among them, the main thread runs nothing else, and the driver never waits for it there.

The layer that the app hands over still has **no managed delegate** and is **not a view's backing layer**. It is a stock `CAMetalLayer` that is a sublayer of the game view's plain layer ([game-view-and-overlay.md](game-view-and-overlay.md) section 3). This stays as a second guard: a change of a layer whose delegate is a managed view calls that view on the thread that makes the change.

**A swapchain's view (S5.2.2).** The driver exports the table `iosdrv_metal_functions` (`iosdrv_metal.h`, `metal_ios.m`), which DXMT's Unix side finds with `dlsym`. The runner presented through it in run 47149377635 (macOS; iOS is not yet verified on device). A view is a swapchain's claim on the layer:

- **Claim.** The view joins the driver's list as the last step of its creation, so a failed creation leaves nothing behind.
- **Who has the layer.** The newest view whose top-level window is visible. A second swapchain therefore takes the layer and gives it back, and a swapchain of a hidden window takes nothing. The driver presents no window meanwhile.
- **Release.** `release_view` takes the view off the list, and the driver composes the windows again when no other view has the layer.
- **A drawable.** `next_drawable` retains the layer under the mutex, counts a present and asks the layer for the drawable without the mutex. It gives its reference to the layer back right after `nextDrawable`, before the present is counted down, so that the last reference is not dropped on a guest thread after a detach, unless the detach's two-second wait ran out while a guest thread was still inside `nextDrawable`. `present_drawable` adds a completed handler to the command buffer that takes the present off the count, and reports the present to the host through the bridge's `report_present`, for the frame times ([session-flow.md](session-flow.md) section 6). The images that the driver composes of windows are not reported, and neither are frames that got no drawable.
- **Properties.** When the layer does not have the view's properties, which an attach, a detach, a change of the swapchain's size or format, and another view taking the layer cause, `next_drawable` waits until no present is pending and the GPU is done with the layer, asks the main thread for them and returns no drawable. The job above sets them; the main thread never waits for the driver's lock, so `pp_display_detach`, which waits there for the driver, cannot meet it.
- **Detach.** `pp_display_detach` takes the layer away first and then waits until no present is counted, and at most two seconds, since a guest thread can end while it has a drawable. After an attach the view presents into the new layer once the main thread has given it the view's properties.
- **No drawable.** Without the layer, or while the layer lacks the view's properties, `next_drawable` returns none, after a pause of 16 ms that paces the program, whose frames then go nowhere. DXMT presents nothing for such a frame ([graphics-dxmt.md](graphics-dxmt.md) section 5), and the program counts it as drawn.

**No Vulkan entry yet.** The first version of the driver had one, with a client surface whose claim on the layer was never given back after a failed surface, and under which the layer could be freed. No Vulkan implementation ships, so nothing ran that code, and it was taken out (fork history at 10db107). A Vulkan surface needs a release of its own in `win32u`, on `vkDestroySurfaceKHR`.

## 7. The harness's readback

**What was tried.** The GitHub macOS runner has a Metal device, `Apple Paravirtual device`. In run 47063875326 the layer's presents completed, every drawable's `presentedTime` was 0, and a `CARenderer` over the layer read 0 at all five points. Nothing shows that the runner composites the layer. This stage takes a `presentedTime` of 0 to mean that the system reported no time at which it showed the drawable; Metal's documentation was not consulted (section 9).

**What is used.** The harness's layer is a `CAMetalLayer` subclass that adds a presented handler to each drawable and copies the drawable's image there.

| What the readback shows | What it does not show |
|---|---|
| The presented handler of each drawable runs, and the drawable's own image, at the size that the presenter chose, has the expected colors | That the system composites the image, its scaling to the layer, the color management and the screen: **not yet verified on device**, for the device steps of L5 |

**What the runs printed.** The layer self-test of S5.1.6 presents known images without Wine, checked in both sanitizer presets in run 47065704724 (all three cases passed) and printed in run 47067303488. There the device was `Apple Paravirtual device`, the images were 800 x 400, 320 x 200 and 600 x 960 pixels, every point read exactly the expected value, and `presentedTime` was 0.000000 for every image. So the handler runs on the runner although no time of showing is reported.

## 8. The cases

`display_landscape` and `display_tablet` attach two sizes before the session starts. `window.exe` prints the monitor, the modes and its client size, and fills its window; the harness reads five points within 2 of 255 per channel, resizes the layer and the display, and reads the second fill. It then detaches the display and attaches it again, as the app does around a deactivation, and the second fill must arrive in a new present. At last it detaches the display, waits until the number of presents stays the same, and makes a file that the program polls. The program then paints a third image, in a color of its own, and exits with 0; the harness fails the case when the number of presents rose after the detach.

`display_terminated` checks the mutex of section 4. `window.exe repaint` paints without a pause, the harness ends it with `pp_process_terminate` after more than ten presents, and `pp_display_detach` must return within five seconds. A detach that never returns ends with the case's timeout. The case runs five times. On the driver before the lock rule (fork 10db107) it timed out in its first run, in pool and in single mode (run 47084083501). `ExitProcess` on another thread has no case of its own: it ends the painting thread through the same signal.

The harness also checks that the runtime logged `display driver: wineios.drv` for these cases and for no other. The planted case `display_wrong_color` paints another color than its line says and must fail. (The harness stops following a case whose image is wrong, so the program also fails for want of the resize; the check in CI looks for the color that was read.)

**First run.** In run 47069663475 both cases passed in pool mode, and `display_landscape` in single mode too, on the modules of the branch put into `main`'s cached Wine install. Every point read exactly the painted color, at 2622 x 1206 and 1206 x 2622 pixels and at 2048 x 1536 and 2360 x 1640; `presentedTime` was 0.000 in every image; no fork or exec was trapped, and no executable page lay outside the pool. Run 47073679664 repeated that with the detach and attach of section 4: the second fill arrived again in a new present. Wine logs two errors of its own for such a session, which are harmless here: `Wine was built without Vulkan support`, and `Failed to create internal root context`, because the driver has no OpenGL.

The display cases need a session, so they run in single and pool mode and are skipped in multi mode. They need no driver selection of their own: attaching a layer selects the driver.

**The main thread and the threads of the layer** (L4, 2026-12-19). The child's main thread runs the main run loop in its default mode wherever it waits, for 10 ms to a second at a time, so the driver's job of section 6 runs as it does under UIKit's run loop ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.1). Every wait for an image allows for the turn of the run loop that comes before the first image after an attach or a resize. Every display case, the Direct3D ones among them, also counts on which thread the harness's layer was changed: `addSublayer:`, the three `insertSublayer:` calls, and the setters of `device`, `pixelFormat`, `colorspace`, `drawableSize`, `opaque`, `framebufferOnly` and `presentsWithTransaction`. It counts where `nextDrawable` ran, and where Core Animation laid out a sentinel. The sentinel is a plain sublayer of the harness's root beside the layer whose delegate counts the thread. An observer of the main run loop marks it as needing layout at the end of each turn, after Core Animation's commit, and the child marks it again after each of its waits, as the app's views often need layout. A case fails when a change ran on another thread or when `nextDrawable` ran on the main thread. A layout of the sentinel on another thread fails it too, but that count is information only, not proof, until the main thread's count is above 0. The failure names the calls and their counts, the run's result keeps the sums as `threads`, and the error output lists the changes on the main thread, the harness's own among them. Whether Core Animation lays out a tree that is in no window at a commit is not established, and most likely it does not. The sentinel's count on the main thread, `layouts_main`, shows it, since the main thread's own commits find the sentinel marked: while it is 0, the child's error output and the runner say that the layout check judged nothing. The counted calls cover the harness's layer alone, so a commit on a guest thread that changes only the cursor's layer, or nothing of the layer, would then go unnoticed. A root in a window of the harness, which would make the sentinel judge, is not built.

## 9. Public material consulted

- The Wine 11.20 sources of this project's fork (LGPL-2.1-or-later). `winemac.drv` is adapted in `event.c` and `window.c`, which keep its copyright lines; `winewayland.drv` was read for the driver interface.
- No page of Apple's documentation was opened for this stage. The use of `CAMetalLayer`, `MTLDrawable` and `CARenderer` was written from general knowledge and is checked by the harness's cases only.
- No code of another product was read or copied (C-0001 section 6).

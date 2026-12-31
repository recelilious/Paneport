# Game View and Overlay

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-29T07:24Z |

Back to the [design index](README.md).

This document describes the two layers of the app's screen: the game view, which draws with Metal, and the transparent Avalonia view over it. It covers the view tree, who owns the Metal layer, the render loop and its statistics, the transparency, the pass-through of touches, the record of who owns each touch, and the overlay gate page with its blend check. It is the design record of stage M2.1 (S2.1.5). **Nothing in it is verified on a device yet** (C-0012 section 1 item 9); L2 steps 3 to 10 are the check.

## 1. What the contracts ask

- **The overlay gate** (C-0012 section 3): a transparent Avalonia view over the game view blends correctly pixel for pixel, lets touches outside its controls fall through to the game view, and routes multi-touch correctly.
- **The fallback.** If the gate fails, recelilious decides on drawing the on-screen gamepad in the game's own Metal pass, and C-0004 changes first. This document prepares nothing for that case beyond the split of section 4, where a renderer draws what it likes.
- **Components** (C-0004 section 2): statistics and the touch ledger are in Paneport.Core, the style, the screen's content and the pass-through decision in Paneport.UI, the views and the render loop in Paneport.iOS, and the gate page in `tests/device/`. The main app ships no test pattern.

## 2. The view tree and the startup order

```text
FrameController                  the native pages, presented over all of it while no game shows
RootViewController.View          the ground of the pages, and black behind a game
  GameView                       UIView with a plain layer; one CAMetalLayer inside it, opaque
  OverlayView : AvaloniaView     CAMetalLayer, not opaque
    EmbeddableControlRoot        transparent by the style
      ScreenView                 an overlay, or nothing
  OverGameView                   what UIKit draws over a game, in the window only while one shows
    GameControlsView             the on-screen controls, as layers without a delegate
```

There is one `AvaloniaView`, and its content never changes. `ScreenView` switches between two states:

| State | What shows | Game view |
|---|---|---|
| No overlay | Nothing. The native pages lie over both views ([native-pages.md](native-pages.md) section 3). | Hidden |
| Overlay | The overlay's content. `ScreenView` itself has no background, so it draws and catches nothing. | Visible |

A game has a third view on top since S8.5.8, `OverGameView`: the menu button, the menu, the numbers and the notices, as Apple's own controls ([native-pages.md](native-pages.md) section 26), and since S8.5.14 the on-screen controls ([control-presets.md](control-presets.md) section 10). `GameDisplay.Show` hands it to `ShowOverlay` with the overlay. It claims a touch only on its button, on a control and, while the menu is open, everywhere. The overlay of a game then holds only the old on-screen gamepad, and its view is hidden while that does not show (`SetOverlayDrawn`), so that no clear view of the whole screen lies over the game's picture.

`RootViewController.ShowOverlay` takes the pages away and `HideOverlay` brings them back, so whoever shows an overlay, a game or the overlay gate, has nothing to do with them. The two views stay in the window under the pages: the screen's refresh rate and the size of the game view are asked for before a game starts.

The order at startup matters, because `TopLevel` reads `TransparencyBackgroundFallback` when its template is applied, and `AvaloniaView` applies the template in its constructor. Later changes are ignored.

1. `CompositionRoot` sets up Avalonia, which loads `App.axaml` with the style of section 5.
2. `RootViewController.ViewDidLoad` adds the game view.
3. Then it creates the `OverlayView` and adds it on top.

## 3. The game view's CAMetalLayer

The game view holds one stock `CAMetalLayer` as a sublayer of its own backing layer, which is a plain `CALayer`. It does not use `layerClass`, and it never gives the layer a delegate. The reason is the guest's threads. The Wine fork's display driver used to change the layer from them: a `CATransaction` that added the cursor layer, and then the layer's properties. UIKit makes a view the delegate of its backing layer, and a managed view is a registered type, so Core Animation work on a guest thread could reach managed code (the view's layout, or the retain that .NET for iOS overrides) and attach the thread to Mono on a stack that is not Mono's. That broke the first run of L4 step 8 (C-0005 section 4: a thread that the Wine fork or a graphics layer creates never calls managed code). Since 2026-12-19 the driver changes the layer and commits its transactions only on the main thread, in a job on the main dispatch queue, and takes and presents drawables on its own threads outside any transaction (display-driver.md section 6). The stock layer without a delegate stays as a second guard: it has no managed type behind it, and with no delegate Core Animation has nothing managed to message, whichever thread touches it.

The view keeps the layer over its bounds, or over the picture of an owner that asks for another shape, at its scale from the main thread, inside a transaction with actions off (`LayoutSubviews`, `MovedToWindow`, `TakeLayer`, `ShowPicture`, `ReturnLayer`). The simulator walk checks the rule (`tests/device/HostedLayerCheck.cs`): no delegate, a sublayer of a plain layer, frame and scale in step, also for a picture of 16:9 (S8.4.7), and no layout of the game view on a thread that is not the main thread while the sequence of calls that the driver made before 2026-12-19 runs on one. It also prints, as information only, whether that sequence lays out an unrelated view that needs layout: Core Animation decides that, not the layer, and the driver's transactions on the main thread rule it out for the driver itself. `GameDisplay` refuses to attach a layer that has a delegate or is a view's own layer.

**The witness of layouts off the main thread** (L4, 2026-12-20). `GameView` and `OverlayView` each count the layout passes that UIKit runs on a thread that is not the main thread (`OffMainLayoutCount`, an `int` changed with `Interlocked` and read with `Volatile`). Both overrides of `LayoutSubviews` count and return on such a pass. The overlay does so without calling `base`, which is Avalonia's managed layout and must not run on a guest thread (C-0005 section 4), and asks for the skipped pass again with `SetNeedsLayout` on the main queue; the game view calls `base`, which is UIKit's, as before. On the main thread both behave as they did. Nothing but the simulator walk read the game view's count (`HostedLayerCheck`), and the overlay had none, so a Direct3D run on the phone would not have shown a layout pass off the main thread unless Mono crashed on it, which it does only on the process's first Windows thread ([display-driver.md](display-driver.md) section 6). Now `GameDisplay` raises an event with a line each time the host's layer is detached (the call of `Hide`, a screen that UIKit replaced, and a scene that went inactive), and the device test flavor's console shows it among its own lines:

`console: The display was laid out off the main thread N times for the game view and M times for the overlay.`

with the time since the detach in front, as every console line has it. It prints always, 0 and 0 included, so that a clean run is positive evidence, and the export's Console section carries it. The counts are read on the main thread and belong to the screen (the `RootViewController`) that holds the two views, so a screen that UIKit replaced starts them again at 0. `Hide` also reports when the layer was detached already, so the last line is never older than the end of the run, but a layout that the teardown triggers after the report is not counted. In a normal run only this line shows them. The main app has no console, and `DeviceGameScreen` prints nothing yet.

**What UIKit draws over a game runs none of our code as it is laid out** (S8.5.8). `OverGameView` has no such count, because there is nothing to count: it and the views in it are placed by constraints alone. None overrides `LayoutSubviews` or `Draw`, asks for a color through a block (`UIColor.FromDynamicProvider`), gives a button a handler for its look or listens for changes of traits, all of which UIKit calls during a layout pass. So a pass on a thread of the guest would find only UIKit's own code. What depends on the size of the texts is arranged when the menu opens. The on-screen controls are layers whose pictures are made before, without a delegate and without a class of ours. The screen of the game says where they stand, when it shows and when its size or safe area changes, always on the main thread. Overrides of `PointInside`, `HitTest` and the touches are allowed, because UIKit calls them for a touch alone.

The game view's `CAMetalLayer` has **at most one owner at a time**. This is the rule for M5.1.

- An owner takes the layer with `GameView.TakeLayer` and gives it back with `ReturnLayer`. Taking a layer that has another owner throws. Both run on the main thread.
- An owner may name the shape of the picture as it takes the layer, which only a game's display does (S8.4.7). The layer then lies over the largest rectangle of that shape in the middle of the view, cut in whole pixels (`PictureArea` in Core), with the view's black beside it, and `ReturnLayer` puts it back over the whole view. Core Animation does not give a frame in thirds of a point back to the last bit, so frames are compared with a tolerance of a hundredth of a pixel (`GameView.SameFrame`).
- A game's display also says where the picture stands at the start, which a control preset can make smaller (S8.5.10, [control-presets.md](control-presets.md) section 12). `ShowPicture` moves the picture later: the layer keeps the size of the start, and a transform scales it with all that the driver put on it. `PictureMoved` tells who has to follow the place, which are the touches. Where the preset gives the picture another shape than the one it began with (S8.5.26), a black layer below the hosted one fills the room of that shape, and the picture stands inside of it as large as it fits. `PictureFrame` is always that of the picture itself, because the touches count from it; `RoomFrame` is the room.
- **The render loop stops when its renderer detaches.** Detaching invalidates the display link, waits until the GPU has completed the last command buffer, and returns the layer. After that the loop holds no drawable and submits nothing.
- The display driver takes the layer only then, and passes it to `pp_display_attach` (C-0005 section 2). After `pp_display_detach` it returns the layer, and a renderer may attach again.
- An owner sets every layer property that it relies on (device, pixel format, color space, `FramebufferOnly`, drawable size) and expects nothing of the previous owner's values.
- The game view owns the view's side: its frame, its scale and the events for a changed size. It never touches the layer's drawables.
- What the render loop does for itself (section 4), every other owner does too: it follows `GameView.SizeChanged` and sets the drawable size after the GPU is done with the old one, it has its last command buffer scheduled before the scene deactivates and submits nothing until the scene is active again, and it detaches and returns the layer on `RootViewController.Replaced`.

## 4. The render loop

`RenderLoop` in Paneport.iOS drives an `IGameRenderer`. The renderer learns the size in pixels, and then encodes one frame at a time into a command buffer, for a target texture and a target time. The loop owns the device, the queue, the drawable and the presentation.

- **Pacing.** One `CADisplayLink` on the main run loop, in the common modes, asks for 80 to 120 Hz and prefers 120. `CADisableMinimumFrameDurationOnPhone` allows that (C-0009 section 4). The range is a wish: Low Power Mode, heat and accessibility settings lower the rate.
- **Pausing.** The link is paused while the game view is hidden or has no window, and from the moment the scene is deactivated until it is active again, so also under the Control Center. At that moment the loop waits until the last command buffer is scheduled, because iOS ends an app that submits work in the background.
- **The refresh rate that the app reads.** The frame rate cap of a game's entry has to divide the screen's rate (M6.6, [session-flow.md](session-flow.md) section 4), and `GameDisplay.RefreshRateOf` reads it as the `MaximumFramesPerSecond` of the screen of the game view's window scene: 120 on a ProMotion iPhone, 60 on the others. A view that has no window has no screen, as it has nothing to pace for above, so the answer is 0, which means that the rate is not known; the app does not make a rate up, and the gate page's summary says "unknown" for such a view too. The session then leaves the cap out and its warning says that the rate is not known. The number is the screen's best, and the link above asks for a range and gets what Low Power Mode, heat and accessibility settings leave it, so the rate that frames come at can be lower than the one that the cap was checked against; that is a device check. The monitor that the game sees reports a rate from 1 to 1000 to the host, which for a view in no window is 60 Hz, with a warning in the log, until a resize or an attach finds a window.
- **Skipping.** `NextDrawable` can wait for up to a second and return nothing. A frame without a drawable is skipped and not counted. Five in a row end the loop as a failed frame does, with a `TimeoutException`, because each one can block the main thread for a second. A frame that gets a drawable, a pause and a new `Attach` start the count again.
- **A missing part.** `Attach` returns a message instead of throwing when the device, the queue or the layer is not available, and leaves the layer untaken. An iOS simulator may have no Metal device or no presented handlers; the loop then says so, or runs without statistics. A frame that fails detaches the renderer, logs the exception's type and raises an event. The device and the queue are made on the first `Attach`, so a launch creates neither.
- **Objects.** Each frame disposes its drawable, command buffer and encoder wrappers, so that the pool of three drawables does not wait for the garbage collector.
- **Color.** The layer is BGRA8Unorm with an explicit sRGB color space. Without one, Core Animation does not match the content's colors to the display. `OverlayView` sets the same space on Avalonia's layer, which Avalonia leaves unset, so both layers are converted alike. The shell's colors are then matched too, which can make them look slightly less saturated than before.

**Frame statistics.** `FrameStatistics` in Paneport.Core collects the **presented time** of each drawable (`MTLDrawable.presentedTime`), not the display link's timestamps: a link's callback says when a frame was asked for, not whether it was shown. The handler runs on a thread of Metal's, so the collector locks.

- A frame time is the difference between two consecutive presented times. A time of 0 means that the drawable was never shown; it counts as skipped. A pause ends the sequence, so the time spent in the background is no frame time.
- The **median** frame rate is the reciprocal of the median frame time. With an even count, the median is the mean of the two middle values.
- The **1% low** is the reciprocal of the mean of the slowest 1% of the frame times, with the count rounded up and at least one (C-0011 section 1 names the metric and leaves its formula open).

## 5. Transparency

Avalonia's Fluent theme paints the root of an embedded view with the theme's region brush, and `TopLevel` paints its fallback, white by default, behind it because the iOS platform reports no transparency level. A style in `App.axaml` for `EmbeddableControlRoot` sets `Background` and `TransparencyBackgroundFallback` to `Transparent`. Only the iOS head has such a root; the desktop head's window is not affected. The shell keeps its look through the region brush of its own `Border` (section 2).

## 6. The pass-through rule

`OverlayView` overrides `PointInside` and `HitTest`. Both ask one function in Paneport.UI, `TouchPassThrough.Keeps(root, point)`, which asks Avalonia's `InputHitTest` at that point:

| The hit | The touch goes to |
|---|---|
| Nothing | The game view |
| The root itself, or a part of the root's own template | The game view |
| Anything else: a control, an opaque page, a popup or its light-dismiss layer | The overlay |

- The hit test includes disabled controls. A tap on a disabled button must not reach the game under it.
- Panels that only show something set `IsHitTestVisible` to false, and a container without a background catches nothing, as everywhere in Avalonia.
- The function has no state and needs no UIKit, so headless tests cover it.

## 7. Touches and who owns them

UIKit chooses the view of a touch when the touch begins, and sends every later phase of that touch to the same view. That is what the research infers (`avalonia_ui_layer.md` section 3.1), and the gate confirms it. So a finger that begins on a control stays with the overlay when it leaves the control, and a finger that begins on the pattern stays with the game view. Both views set `MultipleTouchEnabled`, since a view otherwise gets only the first touch.

**The ledger.** Both views report each touch, with its owner, phase and position, through one `TouchReporter`, which gives each touch a number of its own. `TouchLedger` in Paneport.Core records it from beginning to end:

- **Swallowed**: the overlay received the beginning of a touch at a point that the pass-through rule gives to the game view.
- **Lost**: a touch that changed its owner, or an open touch that a later event of UIKit no longer lists in any phase.
- A cancelled touch has ended. A touch whose beginning was not seen, because it began before the ledger did, is ignored.

Reporting costs nothing when nobody listens, and only the gate page listens for now. M6.1 takes the game view's touches for touch-to-mouse from the same place.

## 8. The gate page

The page is in `tests/device/OverlayGate/` and only in the device test flavor, in the developer menu. Opening it attaches the pattern to the render loop and shows the overlay; Done detaches it and returns to the page. A controller of a scene that iOS connected again ends a run on the old one. Nothing throws out of opening the page: when a part is missing, as on a simulator without Metal, the page shows that part as text (C-0011 section 4, the simulator walk).

**The pattern uses no shaders.** C-0010 section 1 does not list the Metal Shading Language, and adding a language needs a contract change. The pattern's pixels are computed on the CPU once for each size, kept in Metal buffers and copied into the drawable by blits, so `FramebufferOnly` is false while the pattern is attached. That also makes every pixel exact. It holds:

- gradients that move, by a changing source offset into a periodic image;
- a checkerboard and fine lines, which show an unwanted filter or a half-pixel shift;
- the probe board of section 9;
- a marker and a trail for every touch of the game view: a ring of 16 markers, which stay until the ring wraps or Reset, and a ring of 600 dots that fade. A blit cannot blend, so a round marker is copied as the spans of its rows.

**The overlay** holds buttons with counters, a stick, the probe panels, a frame-rate readout, the touch log with number, owner and phase, the counters of the ledger, and the frame statistics. Readouts and probe panels take no touches. The page also records the rate of touch drags for the two owners and Avalonia's own animation rate, which are no criteria of the gate.
**The summary** (S2.0.2). A run follows the app's memory timeline from its start, or from the last Reset. After Done the page shows the gate, the build and the device, the run's results, and the memory limit, whether it reached the Game Mode level, the peak footprint, the highest thermal state and each change of it (C-0011 section 1). The whole text goes through `PersonalDataRedactor` ([session-flow.md](session-flow.md) section 8), and Copy summary copies it.

The layout is a pure function of the size and the safe area. Its tests check, at iPhone sizes in both orientations, that nothing overlaps and that every probe edge falls on a whole pixel.

## 9. The blend check

`tools/CheckOverlayBlend.cs` checks a screenshot of the gate page (L2 step 5). `tools/Shared/OverlayBoard.cs` holds the board's geometry, colors and alphas once, for the tool, the gate page and the tests.

- **The board** is a grid of square modules of a whole number of points. Four finder markers stand in its corners. Between them are bare patches, which show a veil or a tint over the game view, and patches under semi-transparent and rounded panels of the overlay, which show the blend and the fringes.
- **The tool** finds the markers, derives the board's position and scale, and compares the pixels of each region with the expected color, `panel * alpha + patch * (1 - alpha)` on the encoded values. It prints PASS or FAIL for each region, never the file's path. Exit codes: 0 when every region passes, 1 when one fails, 2 when the file cannot be judged.
- **PNG** is read with the .NET libraries alone, so the stage adds no dependency. Only PNG is accepted, since every other format loses pixels.
- **The color space** is read from the file: sRGB and Display P3 are accepted, and the expected colors are converted. A file without a color space counts as sRGB, with a notice. An HDR screenshot or another space ends with exit code 2. The gate needs the SDR screenshot format in the iPhone's settings. Which profile iOS 27 embeds is not documented, so the device run confirms this.
- **The tolerance** is 6 levels of 255 in each channel. Core Animation may blend in sRGB or in the display's space, and the public sources do not say which. The board's colors are chosen so that the two results differ by at most 3 levels, and the self-test asserts it. A blend in linear light differs by far more and fails.
- Pixels within one pixel of a panel's edge may hold any value between the patch and the blend.

The tool's self-test makes its PNG files at run time: correct blends pass; a grey veil, a tint, a white fringe and a shifted region each fail and name the region.

## 10. What the device run verified

L2's overlay run on 2026-12-05 ([record](../evidence/2026-12-05-l2-overlay.md)) confirmed on the device what this design had taken from sources:

- The style gives a transparent root on iOS, and Core Animation blends the two layers as section 9 expects: the blend check passed in all 20 regions, with a worst value of at most 1.
- UIKit honors the overrides of section 6 and keeps a touch's owner, as far as the run shows: recelilious reported no problems with taps outside the controls, taps on the controls, and two and then four touches at once (steps 6 to 9 of the record), over two runs of the page. The counters survive only for the last run: 27 touches began and 27 ended, none cancelled, swallowed or lost, none left open.
- The loop reaches 120 Hz: a median of 120.0 fps and a 1% low of 90.0 fps from presented times, over the 54.4 s of the 97.3 s run for which frames were measured; the app was left during the run, and the page does not measure a pause.
- The tool of the blend check read the screenshot, a PNG in the SDR format, as sRGB ("space: sRGB (sRGB chunk)").

**Known limits.** Avalonia 12.1.4 delivers touch drags at about 60 Hz on ProMotion, and its display link never idles (`avalonia_ui_layer.md` section 3.1). The gate page only measures this; M6.1 chooses the stick's path. Touches near the edges of the screen can be delayed or cancelled by the system's gestures; deferring those is for M6.5.

## 11. Sources

Public material consulted (C-0001 section 6). Avalonia's and .NET for iOS's sources were read to learn their public API and behavior, not copied.

- Avalonia 12.1.4, `AvaloniaView` and `EmbeddableControlRoot` with its Fluent theme: <https://github.com/AvaloniaUI/Avalonia/blob/12.1.4/src/iOS/Avalonia.iOS/AvaloniaView.cs> and <https://github.com/AvaloniaUI/Avalonia/blob/12.1.4/src/Avalonia.Themes.Fluent/Controls/EmbeddableControlRoot.xaml>
- .NET for iOS, the bindings of Metal, Core Animation and UIKit: <https://github.com/dotnet/macios/tree/release/10.0.1xx/src>
- Apple, the layer's color space and framebuffer-only textures: <https://developer.apple.com/documentation/quartzcore/cametallayer/colorspace> and <https://developer.apple.com/documentation/quartzcore/cametallayer/framebufferonly>
- Apple, the presented time of a drawable: <https://developer.apple.com/documentation/metal/mtldrawable/presentedtime>
- Apple, frame rates on ProMotion displays: <https://developer.apple.com/documentation/quartzcore/optimizing-iphone-and-ipad-apps-to-support-promotion-displays> and <https://developer.apple.com/documentation/quartzcore/cadisplaylink/preferredframeraterange>
- Apple, Metal in the background: <https://developer.apple.com/documentation/metal/preparing-your-metal-app-to-run-in-the-background>
- Apple, hit testing and touches: <https://developer.apple.com/documentation/uikit/uiview/hittest(_:with:)> and <https://developer.apple.com/documentation/uikit/handling-touches-in-your-view>
- PNG specification, third edition: <https://www.w3.org/TR/png-3/>
- Research note [avalonia_ui_layer.md](../research/avalonia_ui_layer.md), sections 2.1, 3.1 and 4

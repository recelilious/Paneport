# Direct3D 11 on Metal through DXMT

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-03T19:31Z |

Back to the [design index](README.md).

This document records how Paneport builds DXMT and ships it: what is built for which platform, what the fork changes, how DXMT's modules take the place of Wine's, and which Metal versions its shaders name. It belongs to stage M5.2 of the [L5 brief](stages/L5-one-triangle.md). DXMT is LGPL-2.1-or-later (C-0003 section 6), and its fork is `external/Paneport-dxmt` on `paneport/M5.2` ([forks.md](forks.md)).

**State on 2026-12-03.** The fork builds for macOS, as ARM64X and for iOS, from `048200b` on. On the macOS runner DXMT drew through the harness: `d3d11_clear` and `d3d11_triangle` passed in single and pool mode with the layer read back, the second run of the triangle wrote nothing to the shader cache, and the planted `d3d11_wrong_color` failed with the color it read (CI run 47159853968). Nothing has run on an iPhone yet.

## 1. What is built

| Part | Files | Built with | Goes to |
|---|---|---|---|
| PE side | `d3d11.dll`, `dxgi.dll`, `d3d10core.dll` and `winemetal.dll`, each an ARM64X file | The pinned llvm-mingw, through the fork's `build-arm64ec.txt` | `wine/aarch64-windows/` |
| Unix side for macOS | `winemetal.so` | Xcode | The harness's Wine |
| Unix side for iOS | `winemetal.so` for iOS 26.0 | Xcode's iPhoneOS SDK, through the fork's `build-ios.txt` | `Frameworks/wine_winemetal.framework` |

`eng/mac/build-dxmt.sh` builds the first two, and the third with `--platform ios`. Both links take static libraries of LLVM 15 (section 2).

No built file may name the job's checkout, which the full scan of the apps refuses (C-0009 section 6). The script gives every compiler `-ffile-prefix-map` for the checkout, and for llvm-mingw in the PE build. `xcrun metal` records the absolute path of each Metal source in the AIR that the shader converter embeds, whatever path Meson gives it, so Meson builds from a copy of the fork in `/tmp/paneport-dxmt-source`, the same on every machine, and the build fails if a file still names the checkout. The script prints the paths below a home folder that the files still name. In the ARM64X modules these are only llvm-mingw's own build paths, `/Users/runner/work/llvm-mingw`, from its prebuilt libc++abi, libunwind and mingw-w64 runtime. The scan also reads DXMT's game profiles in `src/util/config/config.cpp`, such as `\\OMORI\.exe$`, as network shares. `eng/release/scan-allowlist.json` excuses both by their SHA-256.

The brief named `wine/arm64ec-windows/`. C-0009 1.5 has no such folder: the 64-bit modules of Wine are ARM64X files in `wine/aarch64-windows/`, and DXMT's join them there.

**In place of Wine's modules.** Wine builds its own `d3d11.dll`, `dxgi.dll` and `d3d10core.dll`. DXMT's files overwrite them in the harness's copy of Wine's install, in the copy from which `wineboot` makes the template prefix, and in the app. They are marked as builtins of Wine (`winebuild --builtin`), so no DLL override is needed, and the template prefix and the bundle's PE folder hold the same files.

## 2. LLVM 15

DXMT's shader converter writes AIR, Metal's bitcode, through LLVM's C++ interfaces. Its build asks for exactly LLVM 15 (graphics_directx_to_metal.md KQ3). `eng/toolchain.json` pins LLVM 15.0.7's source release as `llvm-15`, and `eng/mac/build-llvm.sh` builds only the 34 static libraries that DXMT links, once for macOS 14 and once for iOS 26. No LLVM target, tool or test is built but `llvm-tblgen`, which the iOS build runs.

Measured in CI run 47106713392 of 2026-12-03 on a runner with three cores: 14 min 50 s for macOS and 11 min 31 s for iOS. Both compress to 38 MB together. The `runtime` job builds both and saves each to the cache as soon as it is done. The `ios` job restores the iOS build. These libraries end up inside `winemetal.so`, which the proposed C-0003 1.12 registers. Their complete source is the pinned release itself: the `ios` job puts `llvm-project-15.0.7.src.tar.xz`, unchanged and checked against the pin, beside the apps in `Paneport-lgpl-sources-<commit>`, and LLVM's section of the notices says where it is ([release-engineering.md](release-engineering.md) section 6).

## 3. Metal versions

| Shaders | On macOS | On iOS |
|---|---|---|
| DXMT's own functions, compiled at build time | Metal 3.1 for macOS 14 | Metal 3.1 for iOS 17 |
| Shaders converted at run time, Metal 3.1 | AIR 2.6, macOS 14 | AIR 2.6, iOS 17 |
| Shaders converted at run time, Metal 3.2 | AIR 2.7, macOS 15 | AIR 2.7, iOS 18 |

- iOS 26 and iOS 27 are newer than every target in the table, so one build should serve both (C-0001 section 2). Not yet verified on device.
- The values for iOS are in the fork's `src/airconv/air_platform.hpp`. They come from what Apple's compiler of Xcode 27.1 wrote in CI run 47114003130 for the same Metal function:

| Target | Platform | Library version | OS | OS version | AIR |
|---|---|---|---|---|---|
| macOS 14, Metal 3.1 | `0x8001` | 2.7 | `0x81` | 14.0 | 2.6 |
| macOS 15, Metal 3.2 | `0x8001` | 2.8 | `0x81` | 15.0 | 2.7 |
| iOS 17, Metal 3.1 | `0x0001` | 2.7 | `0x82` | 17.0 | 2.6 |
| iOS 18, Metal 3.2 | `0x0001` | 2.8 | `0x82` | 18.0 | 2.7 |
| iOS 26, Metal 3.2 | `0x0001` | 2.9 | `0x82` | 26.0 | 2.8 |

- DXMT writes the library version 2.7 for both Metal versions, on macOS with the OS version 14.4. The fork keeps that and writes 17.0 on iOS.
- The library of DXMT's own functions was embedded in the PE modules. A library names one platform and the PE modules are the same files on both, so the fork moved it into `winemetal.so`.

## 4. Other changes in the fork

- **x18.** iOS zeroes x18, through which native ARM64 code reaches the TEB ([runtime-ios.md](runtime-ios.md) section 6). Three things of the PE side used it. A `thread_local` variable became an atomic. libc++abi's exception state is replaced by one in a fiber-local slot (`cxa_globals_win32.cpp`). The toolchain's startup object for DLLs is replaced by `dllcrt_win32.c`, which runs the same initializers. `eng/mac/check-pe-modules.sh` finds no TLS directory and one use of x18 in the four modules: libunwind's `unw_getcontext`, which saves the whole register context and is allowed by name in `build-dxmt.sh`.
- **The C++ runtime.** Meson's test of link arguments refuses `-static` for arm64ec (run 47136108449), and leaves a refused argument out without a word. The modules then imported `libc++.dll` and `libunwind.dll`, and the first program on DXMT ended with STATUS_DLL_NOT_FOUND (run 47132998869). The fork passes `-static` itself, and `build-dxmt.sh` fails on an import that neither Wine nor DXMT has.
- **Pages.** Sections are aligned to 16 KiB, and `DXMT_PAGE_SIZE` is 16 KiB on arm64, because Metal takes memory without a copy only in whole host pages.
- **Storage.** iOS has no managed storage mode, so the Unix side uses shared storage there.
- **Absent on iOS for now.** The HUD, shared textures and calls over Mach ports are stubs. Binary archives stay off, because the code that uses them is compiled only where `__MAC_OS_X_VERSION_MAX_ALLOWED` is defined.
- **Licenses.** A SHA-256 without a license was replaced by LLVM's own. `include/adt.hpp`, which came from an answer under CC BY-SA 4.0, was written anew from its users.

## 5. Presentation and caches

- **The layer.** DXMT's Unix side presents through the table that `wineios.drv` exports, on macOS as on iOS ([display-driver.md](display-driver.md) section 6, the fork's `src/winemetal/unix/iosdrv_metal.h`). It never asks the host for the layer (C-0004 section 2) and never waits for the main thread. Another driver keeps the upstream path.
- **No drawable.** The presenter then draws an empty pass, so that its fences stay in order, and presents nothing.
- **No view.** In a session without a display, making a swapchain fails with `DXGI_ERROR_NOT_CURRENTLY_AVAILABLE`. Upstream calls `abort`, which would end the app.
- **The shader cache.** DXMT keeps its compiled libraries in an SQLite database, `shaders_<Metal version>.db`, in the folder of `DXMT_SHADER_CACHE_PATH`. The host alone sets that variable and `DXMT_SHADER_CACHE`, from `shader_cache_folder` of `pp_session_config_t` ([native-host.md](native-host.md), version 1.9); without a folder the cache is off. The device test flavor's console, the app's one caller so far, passes `Library/Caches/Paneport/shaders` (C-0004 section 4; not yet verified on device). Metal's own pipeline cache is the system's, which DXMT does not place.
- **The frame rate cap** (M6.6, S6.6.3). DXMT reads `d3d11.preferredMaxFrameRate` as an integer option, 0 for none, from its configuration, which the variable `DXMT_CONFIG` carries as `key=value` pairs separated by `;` (`src/util/config/config.cpp` and `d3d11_swapchain.cpp` of the fork). The session passes `DXMT_CONFIG=d3d11.preferredMaxFrameRate=<N>` when the title's `frameRateCap` divides the screen's refresh rate ([session-flow.md](session-flow.md) section 4), and the host drops no `DXMT_CONFIG` from the block. The swapchain turns the cap into the least time between two presents, the larger of `SyncInterval / cap` and `1 / cap` seconds, where without a cap it is `SyncInterval` over the display's rate, and the command buffer gives that to Metal with `presentDrawableAfterMinimumDuration`. It covers Direct3D 10 and 11 titles, which run on DXMT; a title that draws with another API needs its own pacing, or the limit is stated for it. The harness case `d3d11_triangle_cap` runs the triangle with the cap set and reports the times of the presents, but the runner's layer did not honor the least duration in the first run, so the cap's effect is not a harness check ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.7); that the cap paces a game on the phone as it should is a device check.
- **The runner's GPU.** On the GitHub runner, `Apple Paravirtual device` supports Apple family 5, argument buffers tier 2 and shared events, and drew and read back a pixel (run on branch `ci/m5-2-llvm15` at `d4c6e1b`). DXMT runs on it (run 47149377635): feature level 11_0, 1,000 frames of the triangle with a passed self-check of the back buffer, and a median of 113 to 121 frames per second with Metal's API validation on. DXMT calls that device experimental, since it is not an Apple GPU.

## 6. Checks

- `eng/mac/build-dxmt.sh` checks the header of DXMT's shader library, which names the platform and its version, and that each of its functions names Metal 3.1 and AIR 2.6; that `winemetal.so` holds that library; the platform, oldest system and install name of `winemetal.so`; the machine type, the section alignment and the builtin mark of each PE module; the objects of mingw-w64's runtime in their linker maps ([forks.md](forks.md) section 9); and the rules for native PE modules.
- `eng/bundle-layout.json` requires the framework and the four modules in both apps.
- `tests/win32/programs/d3d11_triangle.c` draws a triangle and checks pixels of its back buffer.
- The harness cases `d3d11_clear` (60 frames of the clear color) and `d3d11_triangle` (1,000 frames, run twice on one cache folder) read the layer's center and corners while the program keeps its last frame, with Metal's API validation on ([tests/runtime/README.md](../../tests/runtime/README.md)). The first run must leave a compiled library in the cache and the second must write nothing. The planted case `d3d11_wrong_color` must fail with the color it read.
- The harness case `smoke` (S6.0.1) reads the layer's center and corners in the same way for `smoke.exe`, whose turning triangle has the color that the case's gamepad script chose, while the program keeps its last frame.

## 7. Open points

- The runtime's behavior on iOS: no device has run DXMT yet (not yet verified on device).
- Wine logs `map_fixed_area out of memory for 0x7b490000-0x7bff0000` in the Direct3D cases, and the program goes on. Which module asks for that range is not examined.
- `winemetal.so` is about 27 MB, most of it LLVM.
- `execute_on_main` of the Unix side uses `dispatch_sync` to the main thread, which must not meet a main thread that waits for the driver (S5.2.2).
- Fixed in S6.0.1 by a change in the DXMT fork, described below. Until then, on the harness's Metal device, under Wine and DXMT, the vertex stage read its per-draw argument tables 64 bytes before where DXMT wrote them, while the fragment stage read them where they were written. It needed Metal's API validation layer (`MTL_DEBUG_LAYER=1`, which the harness sets for every DXMT image case): without it, the two-draw case of experiment 11a drew correctly. A native Metal program shows the same shift under the layer in a buffer wrapped without a copy at a pointer past a page boundary, and DXMT's argument ring was such a buffer, by inference. The first `smoke.exe` of S6.0.1 found the symptom ([#100](https://github.com/recelilious/Paneport/pull/100)): a draw is missing from the whole frame, with no pixel different from the clear color, even when the program reads the frame back before the Present, and neither DXMT, Wine nor Metal's API validation logs an error. A frame presented without a CPU-GPU sync shows its draws.
  - DXMT gives each pass a slice of its argument ring at a 64-byte boundary, so the bytes 64 earlier are the previous frame's slice or its unwritten tail. A draw comes out right only when those bytes happen to hold identical tables, as in a pass whose tables fit in 64 bytes, or in two identical draws. This replaces the earlier readings, "both stages reading resources" and "the first 64 bytes are lost", which were confounds. Two predictions of the model came out exact (experiment 10), and a native program reproduced the shift (experiment 11a). No trace inside the fork confirms it.
  - Eleven temporary experiments ran each case once in single and pool mode on 2026-12-15 and 2026-12-16, all closed unmerged. The first five ([#101](https://github.com/recelilious/Paneport/pull/101), [#104](https://github.com/recelilious/Paneport/pull/104), [#105](https://github.com/recelilious/Paneport/pull/105), [#108](https://github.com/recelilious/Paneport/pull/108) and [#110](https://github.com/recelilious/Paneport/pull/110)) found that a draw whose vertex shader reads cb0 does not show when the pixel shader also reads a constant buffer or a texture, whatever the buffer's usage, and that draws built from the vertex id with no vertex buffer were correct. In the third, with a pixel shader that reads no resource the triangle was right, and with one that reads cb0 no pixel was drawn. In the fifth, the red and green fetched from a vertex buffer read as zero when both stages read their constant buffers, and as 204 and 102 when the pixel stage read none.
  - Six more followed. [#112](https://github.com/recelilious/Paneport/pull/112): values fetched by the three-table draw read about zero, finite and not NaN (value*0.5+0.5 gave 127). Two vertex-buffer slots plus a vertex cbuffer (40 bytes) were correct. Three slots plus a vertex cbuffer, with no pixel resource, gave 10 0 0. A corner draw before the failing one in the same pass read zeros, and the second draw was correct. [#113](https://github.com/recelilious/Paneport/pull/113): two draws in one pass with no pixel table (tables at 0-40, then 64-104) were both correct. [#114](https://github.com/recelilious/Paneport/pull/114): one draw whose only table is 80 bytes was correct. [#116](https://github.com/recelilious/Paneport/pull/116): a frame without a clear, and a clear followed by a Flush before the draw, both still gave 0 0 153 at the center, with red and green read as zero, so pass merging is not the cause. [#118](https://github.com/recelilious/Paneport/pull/118): slot 0 holding (0.8, 0.4) and slot 4 holding (0.2, 0.6) gave 51 102 153 where correct reads give 204 153 153, and two draws with vertex cbuffer alphas 1.0 and 0.5 had their alphas swapped. Both match the model exactly. [#122](https://github.com/recelilious/Paneport/pull/122) (experiment 11a): with the harness's validation layer turned off, the two-draw case drew correctly (corner 204 102 51, center 102 51 153), while with it on its alphas swapped, in single and pool mode. `malloc(0x400000)` in `smoke.exe` under the same Wine returned a pointer 64 bytes past a 16 KiB boundary.
  - A native Metal program on the same runner, with no Wine or DXMT and without the validation layer, drew correctly with DXMT's exact table layout, in shared storage, in managed storage with `didModifyRange`, and in buffers wrapped without a copy at a page boundary and 64 bytes past it, at slice offsets 0 and 4096. It also drew correctly with a byte-identical copy of DXMT's ring buffer (4 MiB, write-combined, untracked, wrapped without a copy at a 16 KiB-aligned base plus 0, 64 or 128 bytes), with DXMT's bind order (the argument buffer bound before the pipeline state), and with two draws per pass, with shaders for the default Metal version and for Metal 3.1. With the validation layer on ([#122](https://github.com/recelilious/Paneport/pull/122)), the page-aligned buffers still drew correctly, but every buffer wrapped past a page boundary went wrong. At 64 bytes past it, the ring copy showed the sentinel triangle and constants placed 64 bytes before the real tables (center red and green 77 229), while the blue from the fragment stage's own table stayed right. At 128 bytes it drew nothing, as a read 128 bytes early into the zeroed start of the slice would, or showed the sentinels with two draws. The older no-copy variants at 64 bytes lost the main draw. The buffers' GPU addresses kept their 64 or 128 bytes with and without the layer, and the layer logged no error. On this device a read through a bad GPU address returns zero and the draw still shows, with no error. The device reports argument buffers tier 2 and the Mac2 family, and neither Apple7 nor Metal3.
  - Cleared, by reads of DXMT at the pin: the encoder, winemetal's replay and the shader converter treat the vertex and fragment stages the same way in source (dxmt_context.hpp:740-758; dxmt_context.cpp:113-121, 243-255 and 972-978; winemetal_unix.c:932-951; dxbc_converter.cpp:375-379 and 651-655). The pass's argument space is sized once at pass start and never grows (d3d11_context_impl.cpp:3285-3290, dxmt_context.cpp:649-652, dxmt_ring_bump_allocator.hpp:167-185). Without the validation layer, the native program cleared the device's handling of the ring, including unaligned no-copy bases up to 128 bytes, and the bind order. [#116](https://github.com/recelilious/Paneport/pull/116) cleared pass merging. Under Metal's shader validation, DXMT's own compute pipelines fail to compile and the GPU hangs, so that tool does not help here.
  - What remains is inference. DXMT's ring was a `malloc` block wrapped by `newBufferWithBytesNoCopy` (dxmt_ring_bump_allocator.hpp:119 at the fork's commit 9020b40d), and Apple documents a page-aligned pointer for that call. That the ring sat 64 bytes past a page boundary is taken from `smoke.exe`'s `malloc`, not read inside DXMT. Why the layer moves only the vertex stage's reads is not known.
  - The fix. By the results, either of two changes would avoid the trigger: DXMT allocating its ring page-aligned, as it does its other placed buffers (dxmt_buffer.cpp:45), or the harness leaving the layer off for DXMT's cases, which would also drop the layer's checks. recelilious approved the first on 2026-12-17. The fork's commit 76a7819c on `paneport/integration` takes the ring's blocks from `wsi::aligned_malloc` at `DXMT_PAGE_SIZE`, which is 16 KiB in the arm64ec build, and frees them with `wsi::aligned_free`; the layer stays on. The case `smoke_pixel_constants` runs `smoke.exe --pixel-constants`, whose pixel shader reads its color from the constant buffer, so both stages of its draw read their tables, and it draws correctly under the layer. Experiment 11b, a transplant of DXMT's converted shaders into the native program, was not needed.
  - On this runner DXMT takes its path for non-Apple GPUs, because the device lacks the Apple7 family, and converts shaders for Metal 3.1 whatever its configuration says. An iPhone with an A14 chip or later has the Apple7 family, so DXMT takes its main path there. `smoke.exe --pixel-constants` runs such a draw, and the device test app lists it as `smoke.exe --pixel-constants --seconds 20`. Without a controller, a correct draw shows an orange triangle that turns (not yet verified on device). Only the harness sets the layer, and nothing in the repository turns it on for the device app. With the fix, the ring meets Metal's alignment rule on the phone as well, with or without the layer. The image cases may use pixel resources again: `smoke_pixel_constants` does, while the pixel shaders of `d3d11_triangle.exe` and of `smoke.exe` without that argument still bind none.

## 8. Sources

Public material consulted (C-0001 section 6):

- DXMT's own sources and build files, at the fork's base: <https://github.com/3Shain/dxmt>
- LLVM 15.0.7: <https://github.com/llvm/llvm-project/tree/llvmorg-15.0.7>
- mingw-w64's runtime at `ee9bd876`: <https://github.com/mingw-w64/mingw-w64>
- The exception handling part of the Itanium C++ ABI: <https://itanium-cxx-abi.github.io/cxx-abi/abi-eh.html>
- The output of Apple's Metal compiler, as printed by the CI runs named above

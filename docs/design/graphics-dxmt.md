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
- On the harness's Metal device, a draw that reads a vertex buffer, and in which both the vertex and the pixel shader read a resource, does not show. In such a draw the vertex fetch returns zeros, or values that a color target also shows as zero; with zeros, every vertex lands at one point. The triangle is missing from the whole frame: no pixel differs from the clear color, even when the program reads the frame back before the Present, and neither DXMT, Wine nor Metal's API validation logs an error. The same draw is correct when only one of the two stages reads a resource, or when it has no vertex buffer, and a frame presented without a CPU-GPU sync shows its draws.
  - The first `smoke.exe` of S6.0.1 found it ([#100](https://github.com/recelilious/Paneport/pull/100)). Five temporary experiments ran each case once in single and pool mode on 2026-12-15 and 2026-12-16 ([#101](https://github.com/recelilious/Paneport/pull/101), [#104](https://github.com/recelilious/Paneport/pull/104), [#105](https://github.com/recelilious/Paneport/pull/105), [#108](https://github.com/recelilious/Paneport/pull/108) and [#110](https://github.com/recelilious/Paneport/pull/110), all closed unmerged). With a vertex shader that reads cb0, the draw does not show when the pixel shader reads cb0 or cb1, whether from the vertex stage's buffer, from a DEFAULT, IMMUTABLE or DYNAMIC buffer of its own, or with no buffer bound, nor when it reads a texture and no buffer. With a vertex shader that reads no buffer, a pixel shader that reads cb0 draws in the right color. The third experiment scanned the whole frame. Its vertex shader took the position from the vertex buffer alone, so a wrong constant buffer could not move the triangle. With a pixel shader that reads no resource, the triangle was drawn in the expected place and color. With a pixel shader that reads cb0, no pixel was drawn. The fourth built the triangle from the vertex id, with no input layout and no vertex buffer. With both stages reading their own constant buffers, that draw was correct in place and color. The fifth also built the triangle from the vertex id, but took its red and green from a vertex buffer whose vertices all hold 0.8 and 0.4. With both stages reading their own constant buffers, the triangle was drawn in place with red and green 0 and the pixel stage's blue. With no pixel resource, red and green were 204 and 102. The red and green were the fetched values times the alpha of the vertex stage's constant buffer. A zero alpha alone would not explain the third experiment: its vertex shader took the position from the vertex buffer alone and the color from the constant buffer, and with a pixel shader that reads cb0 it drew no pixel. So the fetch is the part that fails.
  - A native Metal program on the same runner, with no Wine or DXMT, draws correctly when both stages read through GPU addresses in an argument buffer, the way DXMT binds resources. It also draws correctly with DXMT's exact binding sequence: one argument buffer bound once at five indices of the two stages, then for each table a `useResource` for its data and a `setVertexBufferOffset` or `setFragmentBufferOffset`. It draws correctly too when any one of those offset calls is replaced by a full bind, when its shaders are compiled for Metal 3.1, and with and without the API validation layer. On this device a read through a bad GPU address returns zero, and the draw still shows, with no error. The device reports argument buffers tier 2 and the Mac2 family, and neither Apple7 nor Metal3.
  - The cause is not located. Reading DXMT at the pin found no fault in how it encodes such a draw, and the native program shows that the device handles its binding sequence. A second reading found the per-draw tables at offsets 0, 32 and 64 of a 72-byte slice, without overlap, and the vertex-buffer entries written with the address, stride and length that the converted vertex shader reads. So far the failing draws are also the only ones whose per-draw tables reach past 64 bytes, with a third table at offset 64, so three tables and tables past 64 bytes have not yet been told apart. The native program reproduces neither DXMT's converted shaders nor winemetal's replay of the encoded commands, and neither can be inspected without a change to the fork. Under Metal's shader validation, DXMT's own compute pipelines fail to compile and the GPU hangs, so that tool does not help here.
  - On this runner DXMT takes its path for non-Apple GPUs, because the device lacks the Apple7 family, and converts shaders for Metal 3.1 whatever its configuration says. An iPhone with an A14 chip or later has the Apple7 family, so DXMT takes its main path there, and the runner's result may not carry over. Whether the phone does the same is not known (not yet verified on device). `smoke.exe --pixel-constants` runs such a draw, and the device test app lists it as `smoke.exe --pixel-constants --seconds 20`. Without a controller, a correct draw shows an orange triangle that turns. Nearly every draw of a game reads a vertex buffer and resources in both stages, so L6's game depends on this. Until it is settled, the image cases keep the pixel stage free of resources: in them the pixel shaders of `d3d11_triangle.exe` and `smoke.exe` bind none. A fix in DXMT would be a fork change.

## 8. Sources

Public material consulted (C-0001 section 6):

- DXMT's own sources and build files, at the fork's base: <https://github.com/3Shain/dxmt>
- LLVM 15.0.7: <https://github.com/llvm/llvm-project/tree/llvmorg-15.0.7>
- mingw-w64's runtime at `ee9bd876`: <https://github.com/mingw-w64/mingw-w64>
- The exception handling part of the Itanium C++ ABI: <https://itanium-cxx-abi.github.io/cxx-abi/abi-eh.html>
- The output of Apple's Metal compiler, as printed by the CI runs named above

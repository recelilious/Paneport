<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# tests/runtime

The runtime harness: our own C17 code under MIT that runs the Win32 test programs of [tests/win32](../win32/README.md) under Wine on macOS and checks what they print (plan section 7.1). The Medium stages from M4.2 to M8.1 are verified with it. [runtime-macos-harness.md](../../docs/design/runtime-macos-harness.md) is its design.

| Folder | What it holds |
|---|---|
| [harness/](harness/) | The harness: the case reader, the expected outputs and their comparison, the child process, the prefixes and the result file of single mode, the shader cache folder of a case, its child role, the small address map of pool mode, the layer host of the display cases, and `main.c` |
| [trap/](trap/) | The fork and exec trap of single mode, `libpaneport_trap.dylib` |
| [cases/](cases/) | One JSON file per case |
| [expected/](expected/) | The expected outputs that the cases name |
| [planted/](planted/) | Five cases that must fail: one with a wrong expected line, one with a wrong exit code, one whose window has another color than its output says, one whose Direct3D 11 image has another center color than the case expects, and one whose expected output of `input.exe` has a wrong button mask in its third line |
| [unit/](unit/) | The CTest cases of the harness's own parts, and `fake_single_child.c`, a fake of single mode's child role, with which one of them runs the harness's parent role |
| [fixtures/](fixtures/) | The title entry whose session configuration the case `session_config` starts |

## Cases

A case names the program, its arguments, the environment variables of its runs, how many times it runs, its timeout, its exit code and its expected output:

```json
{"program": "console.exe", "arguments": ["3"], "timeout_seconds": 300, "exit_code": 3, "expected": "console.txt"}
{"program": "seh.exe", "environment": {"FEX_MULTIBLOCK": "0"}, "runs": 3, "timeout_seconds": 300, "exit_code": 0, "expected": "seh.txt"}
```

`arguments`, `environment` and `runs` are optional. `environment` adds its variables to every run: multi mode puts them in the loader's environment, on top of the harness's own, and single mode hands them to the session as its environment block. A name is capital letters, digits and underscores, does not start with a digit, and is not `WINEPREFIX`, which the harness sets. `runs`, from 1 to 100 and 1 when it is left out, runs the program that many times, each run within the timeout and judged on its own, and the case fails at the first run that fails. Several cases use them: they run `seh.exe` and `threads.exe` several times under `FEX_MULTIBLOCK=0`, with which FEX translates one block at a time, so that a regression of the divisor race or of the syscall frame fails CI in at least 19 of 20 runs ([runtime-macos-harness.md](../../docs/design/runtime-macos-harness.md) section 4), `console_repeated` runs `console.exe` 20 times, and `threads_repeated` runs `threads.exe` 20 times with FEX's defaults, for the TEB reads of M4.4 ([runtime-ios.md](../../docs/design/runtime-ios.md) section 6). Any other member, a missing one or a value of the wrong type fails the case, so that a typo does not go unnoticed. Names are file names without a folder.

A session case checks the session API of single mode instead of running a program ([runtime-macos-harness.md](../../docs/design/runtime-macos-harness.md) section 5.3). Its `session` member names what it checks, `start_stop`, `second_start`, `jit_not_ready` or `dispatcher_check`, and it has no `program`, `arguments`, `exit_code` or `expected`:

```json
{"session": "start_stop", "runs": 20, "timeout_seconds": 120}
```

`program_folder`, `true` or `false`, starts the program the way the app starts a game: the harness passes its folder, `C:\paneport-tests` of the run's prefix, as `program_folder` of `pp_process_config_t`, and the program's file name as `program`, so that the session maps the folder as `D:` and the program runs there. Multi mode has no session API and prints `SKIP`. The case `session_config` uses it. Its arguments and environment are what the app's session configuration gives for the title entry in [fixtures/](fixtures/) with the locale `de-DE` ([session-flow.md](../../docs/design/session-flow.md) section 4). The harness cannot run .NET, so `SessionConfigCaseTests` in `tests/Paneport.Core.Tests/` holds the case, its expected output and the entry together. A `WINEDLLOVERRIDES` in a case's `environment` replaces the whole value that [run-harness.sh](../../eng/mac/run-harness.sh) sets for every case, `mscoree,mshtml=d;winemac.drv=d`, and does not add to it:

```json
{"program": "console.exe", "arguments": ["--session", "two words", "--flag=value"], "environment": {"LANG": "de_DE.UTF-8", "LC_ALL": "de_DE.UTF-8", "WINEDLLOVERRIDES": "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b"}, "program_folder": true, "timeout_seconds": 300, "exit_code": 0, "expected": "session_config.txt"}
```

In pool mode the harness's child gets the JIT state ready with a real pool, as an app does, instead of the answer of the test builds: it plants the memory limit, opens the enabler, requests the pool from the native host's simulated broker and waits for `ready`. The Wine fork serves FEX's code from the pool, and no other memory is executable but the native PE images ([runtime-ios.md](../../docs/design/runtime-ios.md) section 4). A case can set two more members, and then runs in pool mode only, while the other modes print `SKIP` for it: `pool_mib`, the pool's size from 256 to 896, and `pool_check`, `refusal` or `evict`, a check of the pool's counters besides the program's output:

```json
{"program": "pool.exe", "arguments": ["generated"], "environment": {"FEX_MAXCODEBUFFERSIZE": "1024"}, "pool_mib": 256, "pool_check": "evict", "timeout_seconds": 600, "exit_code": 0, "expected": "pool_evict.txt"}
```

A program case can also set `pool_image_regions` to 2, for a case whose images do not fit the one region that the product's pool keeps for images. `pool_two_image_regions` does: it draws the frames of `d3d11_clear` with the PE modules as the build made them, whose debug sections take the images past one region, so that the fork's path through two regions stays tested. `d3d11_clear` and `d3d11_triangle` run with the app's modules instead, without debug sections, and with the product's one region. The member does not make the case one of pool mode only: the other modes have no pool and ignore it, and in pool mode the child chooses the plan with two image regions before it requests the pool, which needs three regions, so `pool_mib` must be above 256 or left out. The child then checks that the fork kept that many regions for images (`pool_pe_regions`) and that no image was refused for room (`pool_pe_refusals`, [runtime-ios.md](../../docs/design/runtime-ios.md) sections 4.4 and 5.7).

In pool mode the child also walks the address map when the session has ended, and fails the case when an executable page lies outside the pool and the system's own images. With `--address-map small` it first maps inaccessible memory over every free range from 512 GiB up and tells the session that its addresses end there, which leaves about as many free addresses as the map of an iOS app; `--address-map small-unbounded` is the planted map, in which the session may reserve every address below the limit and its start must fail ([runtime-macos-harness.md](../../docs/design/runtime-macos-harness.md) section 5.6).

Two members check memory ([memory.md](../../docs/design/memory.md) sections 3 and 9). `memory`, `{"available_mib": A, "footprint_mib": F}` with A from 1 to 65536 and F from 0 to 65536, plants the native host's memory stub before the session starts, after the pool's in pool mode, so that the session derives the physical memory that Windows sees from it. Such a case needs a session, so multi mode prints `SKIP` for it. `memory_report` plants 5000 and 1144 MiB, a limit of 6144 MiB, and `memory.exe` must print 5632 MiB of physical memory, 4488 MiB of it available, from every call that it reads. `memory_tier`, `on` or `refuse`, opens the native host's memory tier before the session starts, with its file in the case's log folder, and runs in pool mode only, where the Wine fork puts large commits in the tier; with `refuse` the tier keeps a reserve of free space that no volume has, so it refuses every commit, which then stays ordinary memory. The child reads the tier's counters when the program prints a line that starts with `tier: committed 256 MiB`, `tier: decommitted 128 MiB` or `tier: freed 256 MiB`, and then makes the file `paneport-tests/tier-checked` on the program's drive C:, for which `tier.exe --handshake` waits, and which it deletes, before it goes on. With `on` the tier must have backed at least the program's 256 MiB at the first line, given back exactly the 128 MiB of the program's reservation by the second, when the program has decommitted them, and all 256 MiB by the third, with no refusal and no failed hole punch; with `refuse` it must have backed nothing and refused at least one commit. The three tier cases, `tier_on`, `tier_refused` and `tier_off`, which leaves the tier closed and runs in every mode, share one expected output:

```json
{"program": "memory.exe", "memory": {"available_mib": 5000, "footprint_mib": 1144}, "timeout_seconds": 120, "exit_code": 0, "expected": "memory_report.txt"}
{"program": "tier.exe", "arguments": ["--handshake"], "memory_tier": "on", "timeout_seconds": 180, "exit_code": 0, "expected": "tier.txt"}
```

A display case attaches a layer of the harness before the session starts and reads back what the display driver presents ([display-driver.md](../../docs/design/display-driver.md) sections 7 and 8). It names two sizes, `display` and `resize`, in points with the scale and the refresh rate; the harness attaches the first, reads the layer, resizes to the second, reads it again and detaches the display. Without `resize` the harness ends the program after its first image, with `exit_code`, and then detaches the display, which must return in time (`display_terminated`). Multi mode prints `SKIP` for it:

```json
{"program": "window.exe", "arguments": ["follow"], "display": {"width": 1024, "height": 768, "scale": 2, "refresh_rate": 60}, "resize": {"width": 1180, "height": 820, "scale": 2, "refresh_rate": 60}, "timeout_seconds": 300, "exit_code": 0, "expected": "display_tablet.txt"}
```

Two optional members make the case a check of the graphics layer's image instead of a walk through the window's steps, and both need `display`. `image` names the colors that the last image of the layer must show while the program keeps its last frame: `{"center": [r, g, b], "corners": [r, g, b]}`, each channel from 0 to 255. The program, run with `--hold`, says that its last frame stays; the harness waits until the images stop coming, reads the layer at its five points (the center and one near each corner) and makes the file `paneport-tests/read` on the program's drive C:, after which the program releases its swapchain and ends. After that the driver presents the windows again, which would be black. The harness fails the case when a point differs from its color by more than 2 in a channel, naming the point (`center`, or `corner 1` to `corner 4`), the expected color and the one that it read. A case has `image` or `resize`, not both. One with `image` runs its program to its own end, without the colors and the steps of `window.exe`, and its output comparison leaves out the lines that start with `info: `, which the Direct3D 11 program prints with values that vary from run to run. The harness gives the child of such a case `MTL_DEBUG_LAYER=1`, Metal's API validation, and fails the case when its error output holds an error of DXMT's log (`err:   `), of its shader cache, or an assertion of the validation. `shader_cache`, `true` or `false`, gives every run of the case one temporary folder as the session's `shader_cache_folder` and deletes it afterwards: after the first run it must hold a compiled Metal library, and no later run may change a file's size or modification time, or add or remove a file. That shows that the later runs wrote nothing to the cache, as a run that finds the first run's entries would; it does not show by itself that a run read them. The files that SQLite makes for a connection (`-shm`, and an empty `-wal`) do not count. `present_count`, `true` or `false`, makes the harness compare the presents that the host counted while the program ran (`pp_frames_read`) with the number of frames that the program says it drew, in its line `d3d11_triangle: frames = <number>`: the case fails when they differ by more than 1, and the run's error output names both numbers. `frame_rate_cap`, a whole number from 1 to 240 that also needs `display`, makes the harness read the host's times of the presents in the same way and fail the case when they came faster than that many a second: the mean interval of the presents after the first 10 must reach 75% of the cap's interval, and the case must have at least 40 presents. The case sets DXMT's cap itself in `environment`, as the app does, so the member only names the cap that the harness holds the times to (S6.6.3). Single and pool mode run such a case; multi mode prints `SKIP`:

```json
{"program": "d3d11_triangle.exe", "arguments": ["--frames", "1000", "--self-check", "--hold"], "runs": 2, "display": {"width": 874, "height": 402, "scale": 3, "refresh_rate": 120}, "image": {"center": [230, 120, 20], "corners": [20, 40, 90]}, "shader_cache": true, "present_count": true, "timeout_seconds": 300, "exit_code": 0, "expected": "d3d11_triangle.txt"}
```

In the modes that run a session, the cases `d3d11_clear`, `d3d11_triangle`, `d3d11_triangle_half`, `d3d11_triangle_cap`, `smoke` and `smoke_pixel_constants` start from the app's shape of the runtime, as `session_bundle_layout` does ([runtime-macos-harness.md](../../docs/design/runtime-macos-harness.md) section 5.5), so they load the modules that the phone loads.

The cases of M6.6 hold the settings of a title's entry to the harness ([runtime-macos-harness.md](../../docs/design/runtime-macos-harness.md) section 5.7). `checksum_tso_off`, `checksum_vector_tso`, `checksum_memcpy_tso` and `checksum_tso_all` run `checksum.exe` with the `FEX_` variables that the app makes of the translator options `TSOEnabled`, `VectorTSOEnabled` and `MemcpySetTSOEnabled`, and expect the same checksum as without them. `d3d11_triangle_half` runs the triangle on the monitor that a render scale of 0.5 makes, 1,311 by 603 pixels for a screen of 874 by 402 points at scale 3, and `d3d11_triangle_cap` runs it with `DXMT_CONFIG=d3d11.preferredMaxFrameRate=30` and `frame_rate_cap` 30. The xUnit class `PerformanceCaseTests` holds the environment and the monitor of each of these cases to what `GameSessionConfig.Create` gives for the entry that the case stands for.

`audio`, `"pattern"`, `"tone"`, `"interrupted"`, `"late"` or `"left"`, checks the sound that the program played ([audio.md](../../docs/design/audio.md) section 8). The harness names a file in the case's log folder in `PANEPORT_AUDIO_CAPTURE` in the environment of the child that runs the case, so that the macOS build's audio driver uses its capture back end, which writes there what each stream's samples were; no device plays anything. Once the session has ended, the child reads the one stream that holds sound. With `pattern` it must hold, from its first sound to its last, the 12,000 frames of `tone.exe --pattern`, value by value. With `tone` its sound must be within 50 ms of 2 seconds long, its strongest frequency within 1 % of 440 Hz and no silence within it longer than 50 ms. `interrupted` adds the app's part of an interruption: once the file holds half a second of sound, the child calls `pp_audio_set_active(0)`, and `pp_audio_set_active(1)` a second later; the tone's checks must hold, and the pulls must have paused for at least 900 ms. `late` names a capture file in a folder that does not exist, so that the driver's output cannot start; once the driver logged that, the child makes the folder, and the tone's checks must hold. `left` is for `tone.exe --leave`, which ends without releasing its stream: after the session has ended the pulls must still go on, and after `pp_audio_set_active(0)` none must come. With the tone's checks the child also writes where the sound has gaps: each silence of 5 ms or more with its length, its place and the intervals of the pulls up to it, how many pulls came late, and where the sound does not go on as the tone's sine would. A capture that passes is deleted, one that fails stays with the case's logs. Such a case needs a session, so multi mode prints `SKIP`:

```json
{"program": "tone.exe", "arguments": ["--xaudio2"], "audio": "tone", "timeout_seconds": 300, "exit_code": 0, "expected": "audio_xaudio2.txt"}
```

`input`, `"sequence"`, plays a scripted sequence of gamepad states, keys and mouse events into `input.exe` through `pp_input_submit` ([input.md](../../docs/design/input.md) sections 5 and 11). It needs `display`, because the program's window fills the monitor that the display makes, and it does not go with `resize`, `image` or `audio`. The script is data in [harness/input_script.c](harness/input_script.c): more than 50 gamepad states of three slots and more than 30 key and mouse events, with the lines that each step must make the program print. The child attaches the display as a display case does, waits for the line `input: ready`, and then runs in lockstep: it submits one step, waits for the lines of that step, and only then submits the next, because a gamepad is state and a writer faster than the program's polling would hide states. Two steps are bursts, each one batch of 12 or 14 events whose order shows in the lines. A step whose lines do not show within 5 seconds fails the case, and so does a sequence that takes more than 60 seconds; `timeout_seconds` covers the whole run, the wait for the program's start included. The child ends the program by creating the file that `input.exe` waits for, also after a script that failed; `--seconds 120` only has to be longer than the sequence may take. The whole transcript is then compared with the expected file by the usual rules, so a line that no step expects fails the case too. The child writes one line of the error output for the gamepad steps and one for the key and mouse steps, with the median, the 95th percentile and the maximum of the time from a submit to the program's first line for that step. They are not a criterion. A case with `input` needs a session, so multi mode prints `SKIP`:

```json
{"program": "input.exe", "arguments": ["--seconds", "120"], "input": "sequence", "display": {"width": 512, "height": 256, "scale": 2, "refresh_rate": 60}, "timeout_seconds": 300, "exit_code": 0, "expected": "input.txt"}
```

`"pads"` plays the gamepad states of the same script alone. The case `input_xinput1_3` uses it with `--xinput xinput1_3.dll --pads-only`, so the program loads that library by name and opens no window. Such a case has no `display`, and the harness fails it if the display driver loads:

```json
{"program": "input.exe", "arguments": ["--xinput", "xinput1_3.dll", "--pads-only", "--seconds", "120"], "input": "pads", "timeout_seconds": 300, "exit_code": 0, "expected": "input_pads.txt"}
```

The monitor of the display of `input` is 1024 by 512 pixels; the script's positions are the ones that the driver maps exactly to a pixel.

`"smoke"` plays the smoke script of [harness/input_script.c](harness/input_script.c) into `smoke.exe`, the L6 smoke program: 13 states of the gamepad in slot 0, in which the left stick turns the triangle and button A changes its color. It needs `display` and `image`, does not go with `resize`, and goes with `audio` and `memory`, because the program makes a window, a Direct3D 11 image, a tone and a memory report in one run. The program prints other lines before `input: ready` and after the last step, so the child keeps in the input log only the lines that start with `input: `; the expected file still holds every other line, but not the lines that start with `info: `, which the comparison of a case with `image` ignores. The child plays the script, which makes the done file that ends the program's loop, and then waits for the program to keep its last frame and checks the image, as for any case with `image`. The program plays the tone for exactly 2 seconds, which `audio` checks after the session. The display is attached at the end of the run, as for `"sequence"`:

```json
{"program": "smoke.exe", "arguments": ["--tone-seconds", "2", "--hold", "--seconds", "120"], "input": "smoke", "display": {"width": 512, "height": 256, "scale": 2, "refresh_rate": 60}, "image": {"center": [40, 200, 90], "corners": [20, 40, 90]}, "audio": "tone", "memory": {"available_mib": 5000, "footprint_mib": 1144}, "timeout_seconds": 300, "exit_code": 0, "expected": "smoke.txt"}
```

The case `smoke_pixel_constants` is the same with `--pixel-constants`, whose pixel shader reads the color from the constant buffer, so both stages of the draw read their argument tables under Metal's API validation ([graphics-dxmt.md](../../docs/design/graphics-dxmt.md) section 7).

## Expected outputs

Each line of an expected file stands for one line of the program's standard output. A line that starts with `= ` must match exactly; a line that starts with `~ ` is a POSIX extended regular expression that must match the whole line, as for the CPU feature line and the throughput. No other line may appear. An output line that ends in a carriage return matches without it. The files hold no host path and no user name.

## Running the cases

[eng/mac/run-harness.sh](../../eng/mac/run-harness.sh) builds what is missing, prepares a template prefix with `wineboot`, and runs each case in a fresh harness process:

```bash
eng/mac/run-harness.sh                # single mode, the default
eng/mac/run-harness.sh --mode pool    # single mode with the JIT code pool
eng/mac/run-harness.sh --mode pool --address-map small console threads
                                      # pool mode in an address map that ends at 512 GiB
eng/mac/run-harness.sh --mode multi   # Wine as upstream runs it, for comparisons
```

It needs a Mac with Apple silicon and the fork tools of `eng/mac/bootstrap.sh --forks`. In single mode the runner first removes the template's `z:` drive, which maps the host's root, and writes `disable` into its `.update-timestamp`, so that no later `wineboot` updates it, and fails unless both took; the harness then makes a fresh copy of the template prefix for each run and runs the program in a process of its own through the native host's session API; in multi mode the runner makes a copy for each case and starts a wineserver for it, and the session cases are skipped. Names of cases, such as `console threads`, run those alone. `--planted` runs the planted cases, in either mode, which must fail and be named; the `runtime` job of CI runs every case and then the planted ones (C-0011 section 4). The logs of each case, its output, the error output and the result, go to `build/runtime/logs/<case>/`; in single mode a run that left a crash record adds `crash-record-run<N>.bin`, the host's record with its bytes unchanged, and `crash-record-run<N>.txt`, which reads it, for run N. The child also writes `images.txt`, the start and end of each loaded image's `__TEXT` segment with its name (a system image by its path, any other by its file name), after `pp_init`, after the session's start and at the program's first line. For a failed case the runner prints each crash record's summary in the job's log, with the image, offset and `atos` symbol of its program counter, link register and first fault's program counter. The summary is in `build/runtime/logs/summary.md`.

The harness itself is `paneport_harness`, which the CMake preset `macos-harness` of `src/native` builds with the native host's test build:

```bash
paneport_harness --case <file> --programs <folder> --expected <folder> --prefix <folder> --loader <file> --logs <folder> [--mode single|multi] [--template <folder>]
```

It copies the program into the prefix at `C:\paneport-tests` and runs it there with the case's arguments and variables, once for each run, and prints `PASS <case>`, or `FAIL <case>: <why>`, which names the failed run of a case of more than one, or in multi mode `SKIP <case>` for a session case. A run fails when a line differs, a line is missing or one more is printed, the exit code differs, the program runs past its timeout, or Wine reports an unhandled exception. Single mode compares the program's whole Windows exit code, from the session's process-exited event; multi mode has only the low 8 bits that the loader's exit status holds. It also fails when the output goes past 4 MiB, which is cut there, and when the error output goes past 4 MiB: the harness keeps only its last 4 MiB, where Wine reports how the program ended, so a report in the part that was cut would be missed. Verbose `WINEDEBUG` channels can fill that much. It exits with 0 when the case passed, 1 when it failed, 2 when it could not run and 3 when it was skipped.

- **Multi mode** starts Wine's loader on the program with `WINEPREFIX` naming the prefix, which the runs share.
- **Single mode** needs `--template`, which names the template's folder itself rather than a symbolic link to it, and absolute paths. Before each run it makes `--prefix` a fresh copy of the template, then starts itself in its child role, `paneport_harness --run-single <case file> --prefix <folder> --runtime <folder> --logs <folder>`. The child calls `pp_init`, arms the fork and exec trap, starts the session with `pp_session_start` and launches the program with `pp_process_launch`, writes the program's output lines to its standard output and everything else to its standard error, and after the session's end checks itself and writes `run-result.txt` into the case's log folder, with the program's exit code, the calls that the trap refused and what it found wrong, and in pool mode the counters of the JIT code pool that the runtime logged when the program ended. A run of a case with `memory_tier` also fails when the tier's counters at the program's two lines do not hold what the case asks. A program's run of pool mode also fails when those counters are missing, when the pool handed out fewer than two ranges, when they name an executable host page outside the pool, or when the case's `pool_check` does not hold. A run of single mode also fails when the child does not exit with 0, writes no result or a malformed one, or reports a failure or a refused call.

## Tests of the harness

The CTest presets `asan-ubsan` and `tsan` of `src/native` build the harness and run the cases of `unit/` with the native host's tests:

- the case reader, the comparison, and the child process with its timeout;
- the temporary shader cache folder of a case, the listing of its files, and the comparison that names a file that a run changed, added or removed;
- the copy and removal of single mode's prefixes. The copy runs both as a run makes it, cloning each file on macOS, and without clones, as a file system that cannot clone takes it and the runner's APFS never does, and it must refuse a folder that it cannot read and an entry that is not a folder, a file or a symbolic link;
- single mode's result file;
- the parent's judgement of a run of single mode, which compares the program's whole exit code, against `fake_single_child.c`, a fake of the child role that reports the exit code that its case's argument names, above 255 too, as no Win32 test program can;
- the scripted input of the cases `input`, `input_xinput1_3` and `smoke`: the script has more than 50 gamepad states, more than 30 key and mouse events and two bursts, its events obey the host's rules, its gamepad lines follow from its events, and the expected output of each case equals its lines; the log in which the child collects the program's lines, with its wait for lines that arrive, differ, are late or are cut off by the program's end; and the summary of the delays. The smoke script has 13 steps of slot 0, its events obey the same rules, its lines follow from its events through a small model of the smoke program's rules, and the lines of `smoke.txt` that start with `= input: ` are `input: ready` and the script's lines;
- a check that every case and expected output here parses and names a program and an expected output that exist, with every kind of session case there;
- on macOS, the layer host without Wine: a known image is presented into the layer and read back at the five points (S5.1.6);
- the trap (S4.3.9). The trap and its test are built without the sanitizers, whose runtimes interpose some of the same calls.

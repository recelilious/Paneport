# L4 First Windows program on the iPhone

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-29T00:46Z |

Back to the [development plan](../development-plan.md).

## Stage status

| Stage | Title | Level | Status | Branch or PR | Last session |
|---|---|---|---|---|---|
| L4 | First Windows program on the iPhone | Large | In progress | [#65](https://github.com/recelilious/Paneport/pull/65) | 2026-12-03 |
| M4.1 | Forks, submodules and toolchains | Medium | Done | [#17](https://github.com/recelilious/Paneport/pull/17) | 2026-11-11 |
| M4.2 | ARM64EC Wine with FEX on macOS | Medium | Done | [#22](https://github.com/recelilious/Paneport/pull/22) | 2026-11-22 |
| M4.3 | Single-process Wine on macOS | Medium | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| M4.4 | Runtime on iOS | Medium | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-03 |
| M4.5 | Shared user data for x86-64 guests | Medium | Done | [#38](https://github.com/recelilious/Paneport/pull/38) | 2026-11-24 |
| S4.0.1 | Safe session API of Paneport.Interop | Small | Done | [#65](https://github.com/recelilious/Paneport/pull/65) | 2026-12-03 |
| S4.0.2 | Console in Paneport.Core and Paneport.UI | Small | Done | [#65](https://github.com/recelilious/Paneport/pull/65) | 2026-12-03 |
| S4.0.3 | Device wiring and the check of the test programs | Small | Done | [#65](https://github.com/recelilious/Paneport/pull/65) | 2026-12-03 |
| S4.0.4 | Evidence record template and device steps | Small | Done | [#65](https://github.com/recelilious/Paneport/pull/65) | 2026-12-03 |
| S4.1.1 | Fork repositories and integration branches | Small | Done | [#17](https://github.com/recelilious/Paneport/pull/17) | 2026-11-11 |
| S4.1.2 | Submodules | Small | Done | [#17](https://github.com/recelilious/Paneport/pull/17) | 2026-11-11 |
| S4.1.3 | Toolchain pins and Mac bootstrap update | Small | Done | [#17](https://github.com/recelilious/Paneport/pull/17) | 2026-11-11 |
| S4.1.4 | C-0003 register proposal and mingw-w64 runtime review | Small | Done | [#17](https://github.com/recelilious/Paneport/pull/17) | 2026-11-11 |
| S4.1.5 | Forks design document | Small | Done | [#17](https://github.com/recelilious/Paneport/pull/17) | 2026-11-11 |
| S4.2.1 | Wine build script for macOS | Small | Done | [#22](https://github.com/recelilious/Paneport/pull/22) | 2026-11-22 |
| S4.2.2 | PE-side build | Small | Done | [#22](https://github.com/recelilious/Paneport/pull/22) | 2026-11-22 |
| S4.2.3 | FEX ARM64EC build for Darwin | Small | Done | [#22](https://github.com/recelilious/Paneport/pull/22) | 2026-11-22 |
| S4.2.4 | Win32 test programs | Small | Done | [#22](https://github.com/recelilious/Paneport/pull/22) | 2026-11-22 |
| S4.2.5 | Harness, runner and expected outputs | Small | Done | [#22](https://github.com/recelilious/Paneport/pull/22) | 2026-11-22 |
| S4.2.6 | Runtime CI job, layout proposal and build caching | Small | Done | [#22](https://github.com/recelilious/Paneport/pull/22) | 2026-11-22 |
| S4.3.1 | Single-process design document | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.2 | wineserver thread and in-process connections | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.3 | In-process start of the first process | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.4 | Signal integration through the bridge | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.5 | Mach thread control in the fork | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.6 | Teardown and exit semantics | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.7 | Prefix bootstrap and drive letters | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.8 | Bridge header and the host session API | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.3.9 | Fork and exec trap | Small | Done | [#39](https://github.com/recelilious/Paneport/pull/39) | 2026-11-26 |
| S4.4.1 | iOS cross-build | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.4.2 | Framework packaging and loader paths | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.4.3 | FEX pool allocator hook | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.4.4 | PE code pages from the pool | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.4.5 | Address-space, register and TLS constraints | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.4.6 | Template prefix generation and install | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.4.7 | Guest console capture on iOS | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.4.8 | Bundle layout check and size report | Small | Done | [#53](https://github.com/recelilious/Paneport/pull/53) | 2026-12-01 |
| S4.5.1 | FEX's redirection of guest reads of the shared user data | Small | Done | [#38](https://github.com/recelilious/Paneport/pull/38) | 2026-11-24 |
| S4.5.2 | x86-64 check of the shared user data and ntdll's syscall exports | Small | Done | [#38](https://github.com/recelilious/Paneport/pull/38) | 2026-11-24 |
| S4.5.3 | Record in the design document, and notes for M4.4 and M7.3 | Small | Done | [#38](https://github.com/recelilious/Paneport/pull/38) | 2026-11-24 |

## L4 First Windows program on the iPhone

| Field | Value |
|---|---|
| Level | Large |
| Depends on | L2, L3 |
| C-0012 gate | None. The phase 1 gate at L5 (C-0012 section 3) adds graphics, the scan for writable and executable mappings and the 10-minute run. |
| Size | M |
| Branch | `feat/l4-first-windows-program` |
| Decisions needed | None new. D4 and D5 are made before M4.1. D2 is the free account, so `extended-virtual-addressing` is absent, and the runtime gets the small address map. |

**Goal.** Run a Windows x86-64 program inside Paneport on an iPhone 17 or 18 Pro for the first time. The Wine fork runs in single-process mode, FEX translates the program into the JIT pool that L3 proved (C-0006), and the program's console output appears in the app. Graphics come with L5. It starts after the phase 0 gates of L2, so the signal dispatcher has passed its four-hour run on the device before Wine relies on it.

**What recelilious will see.** The device test flavor (M1.3) has an in-app console. It lists the bundled test programs and has a Run sample program button. Once JIT is `ready`, the button runs the console test program `console.exe` from `tests/win32/`. Its lines appear in order: a greeting, the CPU features the guest sees, a checksum over a fixed buffer that equals the expected value, the structured exception handling test passed, the threads test passed, and exit code 0. A second run in the same launch is refused with a relaunch message (C-0004 section 1).

**Acceptance steps.** Manual steps on the device. L4 is not a C-0012 gate, so the steps show that the feature works and produce the evidence.

1. **Preconditions.** The device test flavor of this stage's build is installed from a development-signed or re-signed build, so `get-task-allow` is present (C-0009 section 4). StikDebug is paired and LocalDevVPN runs, as in L3. Expected: StikDebug lists Paneport in its JIT list.
2. **First launch.** Launch the app and open the in-app console. Expected: the console reports once that the template prefix was installed into `Library/Application Support/Paneport/prefixes/` (plan section 7.4), showing the path relative to the app container only. The app stays responsive during the copy.
3. **Run before JIT.** Tap Run sample program without enabling JIT. Expected: no session starts. The console says JIT is needed (`pp_session_start` refuses with `PP_E_JIT_NOT_READY`, C-0005 section 2) and offers the JIT setup screen of L3.
4. **Enable JIT.** Tap Enable JIT there. Expected: the state reaches `ready` with the default pool of 512 MiB (C-0006 sections 4 and 5).
5. **Run the sample program.** Return to the console and tap Run sample program. Expected, in order: the console's own session-started line, since the host has no such event; the greeting naming x86-64; a CPU feature line with a vendor string and a list that includes SSE and SSE2; the checksum line, with the computed value equal to the expected value printed beside it and a throughput figure; the structured exception handling line, passed for an access violation, an integer divide by zero and a `RaiseException` call; the threads line, passed; the result line; a process-exited line with exit code 0; a session-ended line (C-0005 section 2).
6. **The app survives the exit.** Open another screen and come back. Expected: the app responds and the console still shows the output. A Windows process exit is not an app exit (M4.3).
7. **Second run.** Tap Run sample program again. Expected: refused with the relaunch message (`PP_E_SESSION_EXISTS`, C-0005 section 2). Nothing crashes.
8. **Relaunch and run again.** Close Paneport in the app switcher, launch it, enable JIT and run the sample program. Expected: the JIT state starts at `not_debugged` (C-0006 section 1). The output matches step 5 line for line except the throughput, and the prefix is not installed again.
9. **Another program (optional).** After one more relaunch and JIT, run `file_io.exe` from the list. Expected: every file operation passes, drive `C:` is seen, and the exit code is 0.
10. **What M4.4 left to the device.** Before the first session of a launch, log the address map on the JIT pool layout page, with `max_address` and what lies at `0x140000000`. Run `threads.exe` in a launch of its own, which with the session's start is the check of the TSD. After the first session, log the address map again. In another launch, which starts no session, the probes P1 to P3 may run too, but layout D2 does not need them: the diagnostic sitting of 2026-12-09 answered their questions. Note how many files the installer materialized, in what time, and the app's storage size. Expected: the [evidence record](../../evidence/2026-12-03-l4-first-program.md) has the fields.
11. **Record.** Note the session summary the console shows after each run (peak memory footprint, thermal states, memory limit), read the remaining values from the diagnostics page, and fill in the evidence record.

**Evidence record.** File `docs/evidence/YYYY-MM-DD-l4-first-program.md`, date in UTC (C-0012 section 4). The integration session writes the template; recelilious fills in the results or hands over notes. It records:

- the feature (L4 First Windows program on the iPhone), the build (commit hash and app version) and the submodule commits of the Wine and FEX forks;
- the device model identifier, and the iOS version and build;
- the signing route (the free account, D2), the sideloading tool and its version, and the values of `get-task-allow`, `com.apple.developer.kernel.increased-memory-limit` and `com.apple.developer.kernel.extended-virtual-addressing` in the installed app (C-0009 section 4), of which the last reads absent with the free account;
- the JIT enabler (StikDebug) and its version, whether Game Mode was active, and the memory limit read during the run;
- the steps with expected and observed results, and these metrics: the pool size, the authorization time, the time from tapping Run to the first output line, the checksum value and throughput, and the peak memory footprint and thermal state over time (C-0011 section 1);
- the complete console output of step 5 (step 6 of the record), scrubbed, so that a later rerun can be compared with it (L10 does this);
- scrubbed logs, the verdict, the tester as a project handle (`recelilious` or `Claude`) and the date.

The record and its attachments never contain personal data or secrets: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path (C-0012 section 4). The device model identifier is allowed. Screenshots are cropped to the console text. No Steam and no Valve binary is involved.

**Integration session.** The L4 session starts once M4.1 to M4.4 are Done; L4 does not wait for M4.5. It builds the in-app console (S4.0.2) and wires it to the runtime: the console reads guest output and the process and session events through Paneport.Interop (C-0005 sections 1 and 2). The Run action reads the JIT state through `AppServices.Jit`, offers the JIT setup screen when the state is not `ready`, then starts the session with the shared prefix and launches `console.exe` with output capture on, through `HostSession` of Paneport.Interop. The session checks by SHA-256 that the test programs the device test flavor bundles are the files the `runtime` job ran. It runs the `dotnet`, `native`, `ios`, `runtime` and `checks` jobs, and `tools/CheckBundle.cs` confirms that the main app holds no test program. It prepares the acceptance steps and the evidence record template (C-0012 section 2), and after recelilious's run it completes the record, which recelilious merges.

**Small stages directly under this stage.**

The readiness check after M4.4 found S4.0.1 too big for one Small stage, because Paneport.Interop had no public session API, so the first session split it in four. They land in one pull request.

| ID | Module | Location | Independent check |
|---|---|---|---|
| S4.0.1 | Safe session API: start, launch, read the state of, terminate and stop, with the event kinds, over the internal `SessionCalls` | `src/Paneport.Interop` | `tests/Paneport.Interop.Tests` against the host test library in the `native` job |
| S4.0.2 | In-app console and the Run sample program action: the program list, the button for `console.exe`, the JIT check, guest output, process and session events, the relaunch message, and a session summary (peak footprint from `pp_memory_get_budget`, thermal states) | view model in `src/Paneport.Core` behind a Core session interface, view in `src/Paneport.UI` | Headless UI tests in `tests/Paneport.UI.Tests` with a fake session: lines keep their order, the exit code shows, `PP_E_JIT_NOT_READY` leads to the JIT setup offer, `PP_E_SESSION_EXISTS` to the relaunch message, and the summary shows the fake's highest footprint |
| S4.0.3 | Device wiring: the Core session interface over Paneport.Interop, the page in the developer menu, and the SHA-256 check that the bundled test programs are the files that the `runtime` job ran | `tests/device`, `src/Paneport.iOS`, `eng/mac`, the `runtime` and `ios` jobs | The `ios` job: the simulator walk opens the page, the hashes match, and `tools/CheckBundle.cs` finds no test program in the main app |
| S4.0.4 | Evidence record template and the device steps, with what M4.4 hands over: probes P1 to P3, the address map, `0x140000000` and the TSD self-check | `docs/evidence` | Review against this brief and C-0012 section 4; the links check |

**Notes from earlier stages.**

- For S4.0.2: the JIT setup page exists. `AppServices.Jit` is the one `JitFlow` of the app, whose state says whether JIT is `ready`, and the navigator opens `JitSetupViewModel` as Settings does ([app-shell.md](../app-shell.md) section 5; L3 session log of 2026-12-03).

**Session log.**

- **2026-12-03 (session 1).** The integration code, from main `8478171`, in [#65](https://github.com/recelilious/Paneport/pull/65).
  - **Done.**
    - The split of the console stage into S4.0.1 to S4.0.4.
    - **S4.0.1.** `HostSession` of Paneport.Interop, with its options, states and event kinds ([interop.md](../interop.md) sections 3 and 4). No host function was needed.
    - **S4.0.2.** `IGuestSession`, `HostFeed`, `ConsoleViewModel` and `ConsolePage` ([app-shell.md](../app-shell.md) sections 3 and 5). `App.axaml` has no template for the page.
    - **S4.0.3.** The session in `tests/device`, the Console entry of the developer menu, and the check of the test programs at launch and between the `runtime` and the `ios` job. The programs are linked with `--no-insert-timestamp`, so that both jobs build the same bytes. The JIT pool layout page shows what lies at `0x140000000` and the map's last line ([ios-app-head.md](../ios-app-head.md) section 10).
    - **S4.0.4.** The steps for the phone and the record's template: [2026-12-03-l4-first-program.md](../../evidence/2026-12-03-l4-first-program.md).
  - **Verification.** On the workstation: the build without a warning, 887 tests of `tests/Paneport.Core.Tests`, 143 of `tests/Paneport.UI.Tests` and `dotnet format`. The iOS projects and the tests of Paneport.Interop build and run only in CI, whose runs on the final head are in [#65](https://github.com/recelilious/Paneport/pull/65). Nothing has run on a device: everything that only a device shows is **not yet verified on device**.
  - **Left.** recelilious decides which L2 gates the device run waits for. Then the run, the filled record and the verdict.

- **2026-12-06 (UTC), the diagnostic build for the JIT pool layout.** Branch `claude/l4-pool-diagnostics-d226a7` from main `e1effde`, pull request [#88](https://github.com/recelilious/Paneport/pull/88). recelilious approved the build at 10:02 UTC: "可以，开始做" ("Yes, start building"). The session started at 10:03 UTC. The main loop ran on Claude Opus 5.5, and Claude Sonnet 5.5 wrote the host and C# code and these docs.
  - **Done.** Pieces 1 to 3 of the pool design.
    - **Piece 1, the fatal text** (`4277003`, ships). The crash record of an abort carries the last error line that the fork logged on the aborting thread, without its directories ([native-host.md](../native-host.md) section 8, [signals.md](../signals.md) section 3).
    - **Piece 2, the Previous run page** (`cae6121`), and the address map's other runs, which the JIT pool layout page lists ([ios-app-head.md](../ios-app-head.md) section 10).
    - **Piece 3, the layout suite** (`c299076`, test builds, with its device pages in `cae6121`). Two plans, the probes E0 to Z, and the interface's minor version 14 with two test exports ([runtime-ios.md](../runtime-ios.md) section 5.4, [jit.md](../jit.md) section 6).
  - **Decisions in the session**, both made on the coordinator's word at about 10:20 UTC.
    - `pp_test_jit_layout_probe` keeps its detail encoding, because C-0005 section 1 says that an export never changes meaning.
    - There is no native log ring, because C-0010 section 3 says that native code logs only through the host's log callback, so the Previous run page reads the managed log instead.
  - **Left out.** C1, the carriers, which needs more than a day of work; S4's steered placement; and piece 5, the fork's errno line through the bridge, which waited until after the sitting and is in the entry of 2026-12-09.
  - **Verification.**
    - On the workstation: 1203 tests of `tests/Paneport.Core.Tests` passed, and `dotnet format` for whitespace is clean on Paneport.Interop, Paneport.Core and Paneport.Core.Tests. The WSL clang built `redact.c` and `signal_registry.c` with `-Werror`, and the 8 cases of `test_redact` passed. `clang-format` is clean on the changed C files.
    - The native code builds only on CI's macOS runner. CI's first run, on `cae6121`, failed in two places, both now fixed:
      - the personal-data scan flagged two paths in `test_redact.c`, fixed in `72bcd70`;
      - the native build lacked a header and failed on clang-tidy 23's findings, fixed in `ec7cfb8`.
    - CI's runs on the final head are listed in the pull request.
    - Nothing has run on a device: **not yet verified on device**.
  - **Downloads.** None. CI's logs were read in memory and not saved.
  - **Left.** The review, the sitting (launches 1 to 3, as the pull request describes), the decision that its results lead to, and recelilious's merge.

- **2026-12-09 to 2026-12-10 (UTC), pool layout D2.** Branch `claude/l4-pool-d2-7207ab` from main `89ad2587`, pull request [#89](https://github.com/recelilious/Paneport/pull/89), with the Wine fork's branch `paneport/L4-pool-d2` ([Paneport-wine#4](https://github.com/recelilious/Paneport-wine/pull/4)). Claude Sonnet 5.5 wrote the code and these docs, and the coordinating session ruled on the points that the plan left open.
  - **The sitting of 2026-12-09** ([the record](../../evidence/2026-12-09-l4-pool-diagnostics.md)). The sample program's run ended with `failed to load ntdll.dll error c0000017`, and the layout suite showed that the device refuses what the fork's code does there. The device refused each way of putting other memory in the place of a page of a region that the debugger prepared that the probes tried: `mmap` with the debugger attached (E1), after it left (B1) and on a region whose view kept the debugger's maximum (U1), and, after it left and on a region whose view had lost its maximum, `vm_map` with `OVERWRITE` (B2) and `munmap` and then `vm_map` (B5). It allows a change of protection in place within the maximum that the view has (U2). That the refused `mmap` over the data pages of the image is the failing call of the sample program is an inference from the fork's code: no log line names the call.
  - **Decisions** (recelilious, 2026-12-09, about 15:03 UTC).
    - Adopt layout D2 and start at once. The data pages of a native PE image stay pool memory and are reprotected in place: first to read and write, then with the maximum lowered, so that they never run code again.
    - Nothing in the pool is replaced or unmapped. The image region's view keeps the debugger's maximum at enable, and the fork lowers the maximum of each run that it maps, code to read and execute and data to read and write.
    - The scan of C-0012 section 3 counts the current protection only.
    - The contract changes follow the decision, and are pushed only after recelilious has reviewed them (C-0006 1.3, C-0005 1.4 and C-0012 1.1). Nothing of layout D2 merges before that review. recelilious accepted them on 2026-12-10, at about 03:26 UTC, in [#90](https://github.com/recelilious/Paneport/pull/90), which merges before this pull request.
  - **Decisions in the session** (the coordinating session's rulings).
    - The fork keeps one pull request. `PP_WINE_BRIDGE_VERSION` goes to 7, and the interface's version stays 1.14, since no member changed.
    - The call that sets the current protection of a run of data is checked: a refusal ends the load with `STATUS_INVALID_PAGE_PROTECTION`, which no caller of the memory manager falls back from (`loader.c` and the Unix loader were read for it), and which tells it from the `STATUS_NO_MEMORY` of a full image region. The calls that lower a maximum are best effort: a refusal is counted and logged as a warning, the load goes on, and the call is made again whenever the slot is used again.
    - Every image region is a whole region of 128 MiB. A pool whose size is no multiple of that has the smaller region first, among the regions of generated code. The first ruling kept one region for images, so the spans of a session's images were limited to 128 MiB at the default pool, which the test programs use about a quarter of; the Direct3D cases needed more (the ruling of 2026-12-10 below).
    - Read-only data keeps a maximum of read and write, because the loader makes such a page writable for a moment to patch it.
    - The fatal text carries the last refused pool call before its line feed, such as `; pool max-rw kern 2`.
    - **The Direct3D cases** (ruling of 2026-12-10). The harness's `d3d11_clear` and `d3d11_triangle` load about 144 MiB of images in pool mode, more than one image region of 128 MiB holds, and C-0011 rules out taking them out of pool mode. The pool's image part is therefore the last K regions, and the host decides K. The product keeps K = 1 for L4. The harness asks for K = 2 for those two cases only, with the case member `pool_image_regions`, which the child turns into the plan `PP_TEST_JIT_PLAN_IMAGES2` of the existing `pp_test_jit_set_layout_plan` (a new plan constant, as probe U3 was a new probe, so no function, no interface version and no bridge member are added), and every other case of pool mode keeps the product's layout, so that CI runs both. The fork reads the maximum of each region's view once at take-over and takes K as the number of trailing regions whose maximum allows writing, up to the first that does not; a pool of two or more regions with no image region or no region of generated code is refused with an error in the log, and the session does not start, which also catches a host and a fork of different builds. It logs `jit pool: N regions, K for images` at take-over. Images are placed from the top of the last region downwards through the image regions, each span in one region and none in a region of generated code; an image that no image region has room for is refused, counted (`pool_pe_refusals`) and logged. **L5 decides the product's K for Direct3D titles** ([L5 brief](L5-one-triangle.md)). The contract wording that this needs is in C-0006 1.3, C-0005 1.4 and C-0012 1.1, accepted on 2026-12-10 (the decisions above); it names no number of image regions.
  - **Done.**
    - **The fork.** `set_pool_image_pages` works in place: it clears each run through the alias, makes a run of data readable and writable, and lowers the maxima; nothing is mapped over the pool, and the alias stays as it is. The three kinds of a page (none, data, code) persist for each region, and a release makes the data pages inaccessible in place. A pool of one region refuses images. `pool_vm_calls` and `pool_vm_failures` count the calls, each refusal goes to the host's log, and the fatal text names the last one (piece 5 of the diagnostic build). The fork finds the image regions from the views' maxima and places images through them from the last region down (`pool_pe_regions` and `pool_pe_refusals` in the pool's line; `pool_pe_spill_bytes`, always 0, is gone).
    - **The host.** The registry notes whether a view keeps the debugger's maximum, the provider keeps it for the last K regions of a pool of two or more (K = 1, or 2 under the plan that the harness chooses for the two Direct3D cases, and never the first region), and the scan counts the current protection only. The image regions are whole regions of 128 MiB, with the remainder in the first. The walk of the address map counts the pages of the kept view apart (`pool_kept_max_writable_pages`) and those of its pages that are not executable but could be (`pool_kept_data_max_exec_pages`), and the harness fails on a difference of the counts, on a page of the second kind and on a refused call. Test builds gain probe U3, which runs layout D2's sequence on the top pages of region U ([runtime-ios.md](../runtime-ios.md) section 5.4).
    - **The harness.** The case member `pool_image_regions` (1 or 2, 1 when it is left out), which the child turns into the plan with two image regions before it requests the pool, and which `d3d11_clear` and `d3d11_triangle` set to 2. The child checks `pool_pe_regions` against the case's number, `pool_pe_refusals` for 0 and `pool_pe_bytes` against the room of those regions.
    - **The docs.** [runtime-ios.md](../runtime-ios.md) sections 4 and 5, [jit.md](../jit.md), [native-host.md](../native-host.md), the evidence record of the sitting and the L4 record's steps for the build with layout D2.
  - **Verification.** The workstation has no macOS SDK and cannot build Wine, so the host's changed files and tests were syntax-checked with clang against stubs of the Mach headers, the fork's changed functions were compiled against stubs, and `clang-format` is clean. The fork builds cold on the `runtime` job, which is its first real build. CI's runs on the final head are listed in the pull request. Nothing has run on a device: layout D2 is **not yet verified on device**.
  - **Review and acceptance (2026-12-10).** The one review of both pull requests (this one at `f89137ac`, the fork's at `58ed17c`) found four medium issues, all in docs and comments, and no high issue. They are fixed in `55f5095d` and `6661439c` here and in `b9a7cd7` in the fork, and the lows that stay open are listed in the pull requests. recelilious accepted the contract changes at about 03:26 UTC: C-0006 1.3, C-0005 1.4 and C-0012 1.1, each dated 2026-12-10, in [#90](https://github.com/recelilious/Paneport/pull/90). The documents of this branch word the rules as accepted.
  - **Left.** The merges, [#90](https://github.com/recelilious/Paneport/pull/90) first and then both pull requests; and the device run of L4's steps with the build that has layout D2, from step 4. If its step 6 fails, the probes U2 and U3 of the suite show which call on the top pages of a region that keeps its view's maximum the device refuses.

- **2026-12-18 (UTC), the instruction cache flush.** Branch `fix/l4-icache-flush`, with the Wine fork's branch `paneport/L4-icache` (fork commit `6c7ab56d9c9e4552831cf420b3450619cf81aba0`, no pull request yet). Claude Sonnet 5.5 wrote the code and these docs.
  - **What the device showed.** L4's step 4 (`console.exe`) ended 68 ms after its start with a stack overflow built from nested exceptions. A test build (`28cab7fc`, `929cba7a`) captured Wine's own stderr, whose lines include `fixme:virtual:NtFlushInstructionCache` and `err:virtual:virtual_setup_exception stack overflow`.
  - **The cause that the fixme names.** `NtFlushInstructionCache` has three branches: x86 does nothing, `HAVE___CLEAR_CACHE` calls `__clear_cache`, and the rest prints that fixme once and flushes nothing. The iOS build has no `HAVE___CLEAR_CACHE`, so no generated code was ever invalidated on the device, while FEX calls the function for its dispatcher and for every block. That stale code caused the stack overflow is the most likely reading, not a measurement: the fixme is certain, the link between it and the fault is not.
  - **Decision** (recelilious, 2026-12-18, about 10:20 UTC). Fix F1 in the fork: an Apple silicon branch that calls `sys_icache_invalidate` on the execute address, a write address translated first, only memory that the fork knows to be mapped and readable, an `#error` for an aarch64 build with no way to flush, and counters of the flushes and their bytes that a CI case checks are above 0; then Paneport moves its Wine pin and updates the documents. [runtime-ios.md](../runtime-ios.md) section 4.3 has the rule and section 4.4 the counters.
  - **Done.**
    - **The fork.** `NtFlushInstructionCache` in `dlls/ntdll/unix/virtual.c`, `unix_private.h` and `paneport.c`, as section 4.3 says. The counters are in a second `jit pool:` line, since the first has no room left under the host's limit of 511 bytes. This is a change to the approved wording, which put them on the first line.
    - **Paneport.** `external/Paneport-wine` moves to the fork commit; the harness child keeps the second line as the `icache` item of its result and fails a pool-mode run in which the pool handed out ranges and `icache_flushes` is 0; the runner prints the counters; the documents say so.
  - **Verification.** The workstation has no macOS SDK, so the fork's new functions were compiled against stubs (`clang -Wall -Wextra`, no warning) and nothing of the fork was built. `tests/runtime/unit/test_run_result.c` passes on the WSL clang. The harness child, the runner and the fork's build are checked only by CI's `runtime` job. Nothing has run on a device: the fix is **not yet verified on device**.
  - **Left.** The review, the fork's pull request, CI, and L4's step 4 on the phone with the build that has the fix.

## M4.1 Forks, submodules and toolchains

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L4 |
| Depends on | M1.1 |
| Decisions needed | D4 (who creates the three fork repositories) and D5 (the upstream versions, which this stage proposes with reasons and recelilious approves). |
| Size | M |
| Branch | `build/m4-1-forks-toolchains` |
| Design documents | `docs/design/forks.md` |

**Goal.** Set up the fork repositories that hold all code derived from Wine, FEX-Emu and DXMT (C-0003 section 4), attach them under `external/` at pinned commits, and pin every tool their builds need, so that later stages build the runtime from a fresh clone.

**Scope.**

In:

- `Paneport-wine`, `Paneport-FEX` and `Paneport-dxmt` on GitHub, created as D4 says, public as a release requires (C-0012 section 5), keeping the upstream license files and notices (C-0003 section 4).
- In each fork, an integration branch `paneport/integration` that starts at the D5 release. Stage work goes on `paneport/<stage ID>` branches, and this repository's stage branch moves the pointer (plan section 3.3).
- The D5 proposal with reasons. Inputs from the research: Wine 11.0 is the latest stable release with ARM64EC, the new WoW64 and 4K-page simulation on 16 KB hosts; native arm64 Darwin support is in upstream merge request 11638, whose merge status is unknown; the FEX wiki recommends a Wine branch with extra ARM64EC fixes (wine_on_ios.md KQ2). FEX publishes monthly tags, and FEX-darwin (MIT, registered in C-0003 section 6) is based on FEX-2609.1 (x86_to_arm_translation.md KQ5). DXMT 0.80 is the last MIT release; later commits are LGPL-2.1-or-later, as the register records (graphics_directx_to_metal.md KQ3).
- Submodules under `external/`, each pinned to a commit on its integration branch (C-0004 section 3).
- Each fork's own `.clang-format` and `.editorconfig`, matching upstream; the root files apply only to `src/`, `tests/` and `tools/`, and the checks exclude `external/` (C-0010 section 4).
- Pins in `eng/toolchain.json` for llvm-mingw, CMake, Meson, Ninja and the other tools the fork builds need (C-0009 section 2), checked by `tools/CheckToolchain.cs` (M0.2). The Mac bootstrap script of M1.1 installs the same pins.
- A C-0003 change on a `contract/<summary>` branch (plan section 8): Tool rows for the build tools the forks need, such as Python, bison, flex and autoconf, and llvm-mingw's license. It carries the mingw-w64 runtime review that C-0003 section 6 asks for before the first Windows-side build: the linker map of a scratch link per PE target, never committed or shipped, is matched to the notices in `COPYING.MinGW-w64-runtime.txt`, and the entry leaves Under review.
- `docs/design/forks.md`: versions and reasons, the branch and rebase policy, how pointers move, the upstream rule of C-0003 section 10 (FEX changes are never proposed upstream), and the CI caching plan, keyed by submodule commit, toolchain pins and build script hash, for the `ios` job now and the `runtime` job later.

Out: building the forks for real (M4.2, M4.4, M5.2); changes inside a fork beyond its configuration files; the `runtime` job (M4.2).

**Read first.** C-0003 sections 4, 5, 6 and 10; C-0004 sections 2 and 3; C-0009 sections 2 and 3; C-0010 sections 1, 4 and 6; C-0011 sections 2 and 4; C-0002 section 6; C-0012 sections 1 and 2; C-0001 section 6. Research notes wine_on_ios.md (KQ2), x86_to_arm_translation.md (KQ1 and KQ5) and graphics_directx_to_metal.md (KQ3). Plan sections 3.3, 4.2 and 8, and `docs/design/repository-checks.md` (M0.2).

**Deliverables.**

- The three fork repositories with their integration branches (outside this repository).
- `.gitmodules`, `external/Paneport-wine`, `external/Paneport-FEX` and `external/Paneport-dxmt`.
- The `eng/toolchain.json` additions and the updated Mac bootstrap script; `tools/CheckToolchain.cs` only if a new kind of pin needs it.
- `docs/design/forks.md`, which also records the outcome of D5.
- The C-0003 change, committed locally and pushed only after recelilious's review (C-0012 section 2).

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S4.1.1 | Fork repositories and integration branches | the three fork repositories | Review checklist: each integration branch starts at the D5 tag or commit, keeps upstream's license files and notices, and carries its own `.clang-format` and `.editorconfig` |
| S4.1.2 | Submodules | `.gitmodules`, `external/` | A fresh `git clone --recurse-submodules` checks out each submodule at its recorded commit, as `git submodule status` shows |
| S4.1.3 | Toolchain pins and Mac bootstrap update | `eng/toolchain.json`, the Mac bootstrap script of M1.1 | `tools/CheckToolchain.cs` passes on a macOS runner, and fails naming the tool when one is missing or at another version |
| S4.1.4 | C-0003 register proposal and mingw-w64 runtime review | a `contract/<summary>` branch | `tools/CheckLicenses.cs` names exactly the unregistered entries before the change and passes once it is accepted; review checklist: every linked runtime object matches a notice |
| S4.1.5 | Forks design document | `docs/design/forks.md` | Review against C-0003 sections 4 and 10, C-0004 section 3 and C-0010 section 4; lychee passes |

**Verification.** All without recelilious's iPhone. This stage creates no new script; the clone check runs as workflow steps.

- Fresh clone, in CI and on the Windows workstation. Pass: `git submodule status` lists the three forks at their recorded commits, none missing or modified.
- `tools/CheckToolchain.cs` on the macOS runner. Pass: every new pin matches.
- `checks` job: `tools/CheckLicenses.cs` passes once the C-0003 change is accepted, and REUSE, gitleaks, the personal-data check and lychee pass.
- First fork targets, after the mingw-w64 review, on the local Mac (D1) or in the `ios` job, which builds the forks (C-0011 section 4): Wine's configure for the macOS host with the PE architectures the FEX wiki shows (`--enable-archs=arm64ec,aarch64,i386`, wine_on_ios.md KQ2) and Wine's host build tools; FEX's CMake configuration for `arm64ec-w64-mingw32`; DXMT's Meson setup. Pass: each exits with 0 and logs the pinned versions.

**Done when.** The forks, the submodules and the pins are in place, the C-0003 change is accepted and the license check passes, the design document is written, the definition of done in C-0012 section 1 holds, and recelilious has merged the branch.

**Risks and fallbacks.**

- Merge request 11638 may never be merged, or may change. The fork carries it, and moving to a later upstream release follows the rebase policy.
- FEX-Emu forbids AI-generated contributions (C-0003 section 10). Our FEX changes stay in the fork, and AI attribution is never removed.
- If D5 picks DXMT 0.80 or earlier, which is MIT, the C-0003 change records that license for the pinned release.
- The forks are large. The caching plan keeps jobs that do not build them from fetching them; how CI fetches only the needed history is to be confirmed in this stage.
- Without a local Mac (D1), the first fork targets run only in CI, and each iteration is slow.

**Hands over to.**

- M4.2: the forks, the integration branches, the pins and the caching plan.
- M4.4 and M5.2: the same forks and pins for the iOS builds and DXMT.
- M7.3: the FEX fork, where it builds the WoW64 module.

**Notes from earlier stages.**

- M0.2 ([L0 brief](L0-foundation.md), session log of 2026-10-29): every submodule needs an entry in `eng/license-map.json`, which `tools/CheckLicenses.cs` reads together with `.gitmodules`.
- M1.1 ([L1 brief](L1-app-on-iphone.md), session log of 2026-10-31): each tool pinned in `eng/toolchain.json` needs a check in `tools/CheckToolchain.cs` under an option that runs where the tool exists, because a pin without one fails every run, and a register row mapped in `eng/license-map.json` (`docs/design/repository-checks.md` section 5). `eng/mac/bootstrap.sh` installs the Mac's tools and leaves every comparison to that tool.

**Session log.**

- **2026-11-10 (UTC), first session.** Pull request: [#17](https://github.com/recelilious/Paneport/pull/17), a draft until the contract proposal below is accepted.
  - **Decisions.** recelilious confirmed D4 and approved D5 on 2026-11-10: the forks `recelilious/Paneport-wine`, `recelilious/Paneport-FEX` and `recelilious/Paneport-dxmt`, and Wine 11.20, FEX-2610 with two fixes of FEX-2611 to `CheckCall`, DXMT `main` at `6e69d0f94290` and llvm-mingw 20261104. This session had proposed Wine 11.21 with FEX-2611; an independent check of the proposal's facts led to the older pair, the newest one reported working on Apple silicon (`docs/design/forks.md` section 2). recelilious also decided that the provenance of AI-written fork code goes into C-0003 and into the review before a public release. Plan section 4.2 records D4 and D5.
  - **Done.** S4.1.1: the three forks, public, each with `paneport/integration` as its default branch at the approved base plus its configuration commits: Wine `0bec332`, FEX `0192e62` (with the two cherry-picks), DXMT `03d8683`. S4.1.2: `.gitmodules` with the three forks over https, shallow, mapped in `eng/license-map.json`. S4.1.3: `eng/toolchain.json` pins llvm-mingw 20261104, CMake 4.4.5, Ninja 1.13.2, Meson 1.12.1, Python 3.14.10, GNU Bison 3.8.2 and flex 2.6.4, each SHA-256 from two sources; `tools/CheckToolchain.cs` gains `--mac-tools`, and its self-test grows from 79 to 89 cases; `eng/mac/bootstrap.sh` installs the tools in `$PANEPORT_TOOLS` and checks them. S4.1.4: the mingw-w64 runtime review (`forks.md` section 9) and the C-0003 1.4 proposal. S4.1.5: `docs/design/forks.md`. The `ios` job runs the forks' first targets and a planted mismatch of `--mac-tools`. Updates of `repository-checks.md`, `dev-environment.md`, the plan, the READMEs of `eng/`, `tools/` and the workflows, the design index and `eng/lychee.toml`, which now leaves `external/` alone.
  - **Verification.** CI on `1853085` ([run](https://github.com/recelilious/Paneport/actions/runs/42792375947)): `ios` passed in 7 min 34 s. The bootstrap installed the seven tools, about 100 s, and every pin matched; the planted mismatch named the missing llvm-mingw and Xcode's Python 3.9.6; the fetch of the forks showed `git submodule status` with all three at their recorded commits; Wine's `configure` with `--enable-archs=arm64ec,aarch64,i386` and `make __tooldeps__`, Wine's i386 libraries, FEX's CMake configuration for `arm64ec-w64-mingw32` and DXMT's 32-bit Meson setup all exited with 0 and logged clang 23.1.5, Bison 3.8.2, flex 2.6.4, CMake 4.4.5, Ninja 1.13.2, Python 3.14.10 and Meson 1.12.1. `dotnet` passed on both runners. `checks` fails only on the license step, for Python, GNU Bison and flex, until C-0003 1.4 is accepted. On the workstation: a fresh `git clone --recurse-submodules` of this branch into a folder of 15 characters passed in 113 s, with the three forks at their recorded commits and the four `update = none` submodules not fetched; one into a folder of 115 characters failed on Windows' path limit, which `forks.md` section 5.2 now explains; the toolchain self-test passes 89 checks, the personal-data scan finds nothing, the license check names only those three tools, and the tools' formatting passes. The scratch links of the runtime review and a dry run of the first targets against the upstream commits ran on a throwaway branch, since deleted.
  - **Contract proposal.** `contract/m4-1-fork-build-tools`, committed locally (`cb49b7d`) and not pushed until review (C-0012 section 2): C-0003 1.4. The preamble makes the provenance of AI-written fork code a required item of the review before a public release; section 4 requires a row for third-party code that a fork carries, such as FEX's submodules, before a build ships it, and records that no rule marks changed LGPL files yet (LGPL-2.1 section 2(b)); section 5 allows ZPL-2.1, gdtoa's and Sun's notices and public-domain code, and says how vendor code that an upstream embeds and a vendor SDK submodule of a fork are treated; section 6 moves the mingw-w64 runtime to Allowed after the review, records llvm-mingw's license, corrects FEX-darwin's row for its MPL-2.0 patch and adds rows for Python, GNU Bison, flex, GNU Autoconf and the mingw-w64 DirectX headers; section 10 lists Wine's and DXMT's policies, keeps all fork changes in the forks and adds the provenance rule.
  - **Left.** recelilious reviews the contract proposal. Once it is accepted, the acceptance commit goes on the contract branch, which is pushed and merged first; then `checks` passes on #17, M4.1 and S4.1.1 to S4.1.5 are set to Done in the branch's last commit, and recelilious merges #17. The forks need nothing more: their `paneport/integration` branches already hold the recorded commits.
  - **For later sessions.** Notes left in the briefs of M4.2, M5.2 and M9.1. M1.2 ([#18](https://github.com/recelilious/Paneport/pull/18)) edits `eng/toolchain.json`, `tools/CheckToolchain.cs`, `eng/mac/bootstrap.sh` and the `ios` job too. Its `cmake` pin is the same as this branch's, but it checks it with `--cmake` and `--llvm` instead of the shared `--mac-tools` this session proposed by message, and its bootstrap installs parts (`--ios`, `--native`) with `install_download` into `$PANEPORT_TOOLS_DIR`. #18 merges first, so this branch then rebases onto `main`, adds the fork tools to M1.2's design as a part of their own, renames `--mac-tools` for the tools that are left, and runs CI again. `forks.md` section 11 lists the open items: DXMT's ARM64EC setup with LLVM 15 in M5.2, the Autoconf pin, the register rows of the forks' third-party code, the rule for marking changed LGPL files, FEX-darwin's MPL-2.0 patch, and FEX's version string.
- **2026-11-10 (UTC), contract acceptance.** recelilious accepted the C-0003 1.4 proposal. The acceptance commit `c4f0c32` on `contract/m4-1-fork-build-tools` applies it as proposed, drops the proposal section and updates the contracts index; the branch is pushed with its pull request, [#19](https://github.com/recelilious/Paneport/pull/19), which merges before #17. With that register, the license check of this branch passes, as a local run against it showed. `forks.md` and the M9.1 note now speak of the accepted version.
  - **Left.** recelilious merges #19 and #18 (M1.2). Then this branch rebases onto `main` and adds the build tools of the forks to M1.2's bootstrap and checks, as the first session's log says, CI runs again, M4.1 and S4.1.1 to S4.1.5 are set to Done in the branch's last commit, and recelilious merges #17.
- **2026-11-11 (UTC), rebuild on M1.2.** recelilious merged #19 on 2026-11-10 as `e5c97ea`, and #18 (M1.2) on 2026-11-11 as `d1f659b`; the contract branch and its worktree are deleted. #18 had rewritten the files that this branch changes, so the branch was rebuilt on `main` at `d1f659b` instead of being rebased commit by commit; the commits of this repository that the entries above name, such as `1853085`, are from before the rebuild. Pull request: [#17](https://github.com/recelilious/Paneport/pull/17).
  - **Done.** The build tools of the forks follow M1.2's design.
    - `eng/mac/bootstrap.sh` gains `--forks`, a part of its own next to `--ios` and `--native`, and with no option prepares all three. M1.2's `install_download` installs the tools into `$PANEPORT_TOOLS_DIR`; it now also takes an archive that holds the program alone, as Ninja's does, and `.` for the install folder itself. Meson runs from its source folder through a script beside it that starts it with the pinned Python, and Bison is built once, in its install folder. llvm-mingw stays off the PATH: the bootstrap hands its folder on as `LLVM_MINGW`, through `GITHUB_ENV` in CI or a printed `export` line on a Mac, and puts it last on the PATH of its own check. The first session's `$PANEPORT_TOOLS` and `env.sh` are gone, and the messages that CI reads are unchanged.
    - `tools/CheckToolchain.cs` checks the six tools with `--fork-tools`, which replaces `--mac-tools`. CMake keeps M1.2's pin and `--cmake`, so this branch's identical `cmake` pin is dropped. The llvm-mingw check also reads `llvm-mingw-<release>`, the folder name that `install_download` gives. The self-test grows from M1.2's 89 cases to 99.
    - The `ios` job runs `eng/mac/bootstrap.sh --ios --forks`, and its second run must also install no tool again. The planted mismatch runs `--fork-tools`, and the forks' first targets follow M1.2's framework checks.
    - `forks.md` section 6, `dev-environment.md`, `repository-checks.md`, the READMEs of `eng/`, `tools/` and the workflows, and the notes for M4.2 use the new names.
  - **Verification.** CI on `d98dc1e`, the code of this branch ([run](https://github.com/recelilious/Paneport/actions/runs/42988046811)): every job passed, `ios` in 5 min 19 s. There, the bootstrap with `--ios --forks` installed the workload, CMake and the six tools of the forks, Bison's build included, and checked them in 109 s, and its second run installed nothing; the planted mismatch of `--fork-tools` named the missing llvm-mingw and Xcode's Python 3.9.6, and the Bison 2.3 of macOS too; `git submodule status` showed the three forks at their recorded commits; and fetching the forks (26 s), Wine's `configure` and build tools (65 s), Wine's i386 libraries, FEX's CMake configuration and DXMT's 32-bit Meson setup all exited with 0 and logged clang 23.1.5, Bison 3.8.2, flex 2.6.4, CMake 4.4.5, Ninja 1.13.2, Python 3.14.10 and Meson 1.12.1. M1.2's framework steps and the app of M1.1 passed as before. `native`, `checks` and both `dotnet` jobs passed, and the license check accepted the three submodules and the six tools. On the workstation, the self-tests of the toolchain (99 cases), personal-data (244) and license (53) checks pass, and so do the license, toolchain and personal-data checks, the tools' formatting and `bash -n` on the scripts in `eng/mac/`. The fresh clone on the workstation was not repeated: `.gitmodules` and the three submodule commits are unchanged since the first session, and the `ios` job's fresh checkout fetched the forks at those commits.
  - **Left.** recelilious reviews and merges #17. The verification passed and only the merge is left, so M4.1 and S4.1.1 to S4.1.5 are set to Done in the branch's last commit, as plan section 3.3 asks. The forks need nothing more: their `paneport/integration` branches hold the recorded commits.
- **2026-11-11 (UTC), review follow-up.** An independent review of #17 at `c1f9749`, by two reviewers and two verifiers who tried to refute each finding, found one high and nine low points. This session fixed all of them on the same branch, [#17](https://github.com/recelilious/Paneport/pull/17).
  - **High.** FK-1: FEX's `External/drm-headers` holds nine headers under GPL-2.0 WITH Linux-syscall-note alone, which C-0003 section 5 keeps out of the forks. The FEX fork marks it `update = none` in `0d4b14e`, a commit made through GitHub's contents API on `paneport/M4.1`, and `external/Paneport-FEX` points at it. Only `Source/Tools/LinuxEmulation` includes the headers, and FEX builds it only when it does not build for MinGW, so the Windows-side build needs none of them and nothing is left for recelilious to decide.
  - **Low.**
    - TC-1: before it names the install folder after the pin, `install_download` checks that llvm-mingw's archive holds the folder of the pinned release, because the version check reads the release from that name.
    - TC-2: `repository-checks.md` no longer takes a second SHA-256 from a download on the workstation.
    - TC-3: the READMEs of `eng/` and the workflows name the build tools of the forks among the pins.
    - TC-4: `PANEPORT_TOOLS_DIR` must be an absolute path.
    - FK-2: `forks.md` says why M4.1 put its configuration commits on `paneport/integration`, and that later fork changes follow its section 4.2.
    - FK-3: the deepest path of a recursive clone is 186 characters, in range-v3's `doc/gh-pages`, so a folder on Windows may have about 70.
    - FK-4: `forks.md` section 10 adds tiny-json, musl's and Arm Limited's code and Wine's headers in FEX, and DXMT's MD5 code from dxbc-spirv, and the note for M4.2 names them.
    - FK-5: the message of `5c00616` says that each fork carries one configuration commit of its own. FEX carries two, after the two cherry-picks, and now `0d4b14e` too, and DXMT two; `forks.md` section 3 is the exact list.
    - FK-6: the briefs of M4.4 and M7.3 note where the fork rules and FEX's `CLAUDE.md` are explained.
  - **Verification.** CI on `9e101d2`, the fixes ([run](https://github.com/recelilious/Paneport/actions/runs/42998423260)): every job passed, `ios` in 5 min 7 s. Its bootstrap installed llvm-mingw past the new check of the archive's folder, and `git submodule status` showed `external/Paneport-FEX` at `0d4b14e`, which GitHub served by its hash although it is not on the fork's default branch. Wine's `configure` and tools, its i386 libraries, FEX's CMake configuration, DXMT's 32-bit Meson setup and both planted mismatches passed again, and so did `native`, `checks` and both `dotnet` jobs. On the workstation, the self-tests of the toolchain (99 cases), personal-data (244) and license (53) checks pass, and so do the license, toolchain and personal-data checks, the tools' formatting and `bash -n`; the two new checks of the bootstrap were run on sample values, where the folder of another release, a folder without its variant and relative tools folders all fail. Nothing was downloaded: the facts of the review were read, and the fork commit was made, through the GitHub API. The recursive clone on the workstation was not repeated at `0d4b14e`, because it needs a download that recelilious must approve; CI's fresh checkout recorded the new commit, and `update = none` only leaves submodules out of a clone.
  - **Left.** recelilious reviews and merges #17. Then the FEX fork's `paneport/integration` is fast-forwarded to `0d4b14e` and `paneport/M4.1` is deleted, by recelilious or by Claude when recelilious asks (forks.md section 4.2). The verification passed again and only the merge is left, so M4.1 and S4.1.1 to S4.1.5 are set to Done in the branch's last commit, as plan section 3.3 asks.
  - **For later sessions.** C-0003 section 4 still gives "the thirteen submodules of FEX-Emu that its build may fetch" as its example; with `drm-headers` no longer fetched, the build fetches twelve, which a later revision of the contract can correct.
- **2026-11-11 (UTC), second review follow-up.** A check of the fixes at `3cbdd44` confirmed TC-1 to TC-4, FK-2, FK-3, FK-5 and the drm-headers fix of FK-1. It also found upstream files under licenses that C-0003 section 5 forbids where no build of Paneport compiles them, more code of other projects that the Windows-side builds compile, two more stages that change the forks, and a check of the bootstrap that ran too late. Pull request: [#17](https://github.com/recelilious/Paneport/pull/17).
  - **Decision.** recelilious decided on 2026-11-11 to change C-0003 so that such upstream files may stay where no build ships them.
  - **Contract proposal.** `contract/m4-1-unshipped-upstream-files`, committed locally (`1a2ac1e`) and not pushed until review (C-0012 section 2): C-0003 1.5. Section 4 lets a fork, and a submodule of a fork that a build needs, keep upstream files under a license that section 5 forbids, as long as nothing that ships compiles, links or copies them, their notices stay and no shipped binary contains them, and lets the source archives of a release hold them as part of a fork's source. A submodule of a fork that no build needs and that holds such content stays `update = none`, and section 4 no longer counts FEX-Emu's submodules. Section 5's Forbidden row points to that rule and still keeps code with no license out of the forks.
  - **Done.**
    - The FEX fork's `paneport/M4.1` is rebuilt as one commit on `0192e62`, `dd288e6`, which marks `External/drm-headers`, `External/Catch2` and `External/jemalloc_glibc` `update = none` and replaces `0d4b14e`. It was made through GitHub's git data API, with the local git identity as its author and committer (C-0002 section 4); `0d4b14e` had come out under the account's display name. `external/Paneport-FEX` points at it. FEX uses Catch2 only with `BUILD_TESTING`, which the MinGW build turns off, and builds jemalloc_glibc only with its glibc allocator, which FEX turns off for MinGW, so the MinGW build needs neither. FEX now fetches 10 submodules.
    - `forks.md` section 5.3 says that xxHash's GPL-2.0 command-line tool, tests and Makefiles are fetched and never built, names Wine's own `config.guess` and `config.sub`, both of which C-0003 1.5 would allow, records the further notices in range-v3's `LICENSE.txt`, and says that no build ships Tracy or its CC BY-SA 3.0 icon. Section 10 and the note for M4.2 add mingw-w64's `LoadConfig.S`, VIXL's `VixlUtils.inl` and Sebastiano Vigna's SplitMix64 in FEX, and dxbc-spirv's small vector and Alexander Bessonov's GUID parser in DXMT.
    - The briefs of M6.6 and M10.1 get the note on the fork rules and the upstreams' `CLAUDE.md` and `AGENTS.md`.
    - `eng/mac/bootstrap.sh` sets and checks `PANEPORT_TOOLS_DIR` right after the check of the SDK and Xcode, so that a relative value stops it before `dotnet workload install` changes the SDK.
    - The entry above now says that the recursive clone on the workstation was not repeated.
  - **Verification.** On the workstation, the self-tests of the toolchain (99 cases), personal-data (244) and license (53) checks pass, and so do the license, toolchain and personal-data checks, the tools' formatting and `bash -n`. Everything about the forks was read, and the fork commit was made, through the GitHub API, with nothing downloaded. The recursive clone on the workstation was not repeated at `dd288e6` either, for the same reason; CI's fresh checkout records the new commit, and `update = none` only leaves submodules out of a clone. CI runs on this round's head, and the pull request records its result.
  - **Left.** recelilious reviews the C-0003 1.5 proposal. Once it is accepted, the acceptance commit goes on the contract branch, which is pushed and merged first; then this branch says so in `forks.md`, M4.1 and S4.1.1 to S4.1.5 are set to Done in its last commit with CI green on it, and recelilious merges #17. After that merge, the FEX fork's `paneport/integration` is fast-forwarded to `dd288e6` and its `paneport/M4.1` is deleted (forks.md section 4.2).
- **2026-11-11 (UTC), C-0003 1.5 acceptance.** recelilious accepted the C-0003 1.5 proposal, narrowed to the GPL: only upstream files under GPL-2.0 or GPL-3.0, with or without an exception such as the Autoconf exception, may stay in the forks where no build ships them, and AGPL-3.0, SSPL, non-commercial-only code and code with no license never enter a fork or its submodules. The acceptance commit `9e088ed` on `contract/m4-1-unshipped-upstream-files` applies it with that narrowing, drops the proposal section and updates the contracts index; the branch is pushed with its pull request, [#20](https://github.com/recelilious/Paneport/pull/20), which merges before #17. `forks.md` section 5.3 now speaks of the accepted version. Section 4 of C-0003 no longer counts FEX-Emu's submodules, which settles the note of the first follow-up.
  - **Verification.** CI on `f02186b`, the second follow-up ([run](https://github.com/recelilious/Paneport/actions/runs/43024112472)): every job passed, `ios` in 7 min 38 s. `git submodule status` showed `external/Paneport-FEX` at `dd288e6`, and the bootstrap, both planted mismatches and every first target passed again. The license check does not read the text of C-0003, so it passes with and without #20.
  - **Left.** recelilious merges #20, then #17. Then the FEX fork's `paneport/integration` is fast-forwarded to `dd288e6` and its `paneport/M4.1` is deleted, by recelilious or by Claude when recelilious asks (forks.md section 4.2). The verification passed and only the merges are left, so M4.1 and S4.1.1 to S4.1.5 are set to Done in the branch's last commit, as plan section 3.3 asks.

## M4.2 ARM64EC Wine with FEX on macOS

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L4 |
| Depends on | M4.1 |
| Decisions needed | D1 (a local Apple silicon Mac) is strongly recommended from here on (plan section 4.1); without one, every build and harness run goes through CI. |
| Size | XL |
| Branch | `feat/m4-2-arm64ec-wine-macos` |
| Design documents | `docs/design/runtime-macos-harness.md` |

**Goal.** Build the Wine fork as ARM64EC Wine for arm64 macOS with FEX as its x86-64 emulator, and run our own Win32 test programs on it through a harness that checks their output. This is the baseline: upstream-style multi-process Wine on the same XNU kernel, Mach and 16 KB pages as iOS, with a debugger and automated runs available (plan section 7.1).

**Scope.**

In:

- Wine's Unix side for arm64 macOS, built by `eng/mac/build-wine.sh` (Bash 3.2, C-0010 section 1). If the D5 base lacks merge request 11638, the fork carries it: a position-independent loader, operating-system-chosen addresses for the shared user data and the TEB, PE protections applied in two passes so that no page is writable and executable, and a TEB lookup that does not trust x18 (wine_on_ios.md KQ1 and KQ2).
  - **Deviation for macOS, accepted by recelilious on 2026-11-21 (decision C of the review of #22).** The fork trusts x18 instead. macOS writes a value of its own into `TPIDR_EL0` at every context switch, and the request's global TEB pointer is overwritten by every thread, so the request's lookup cannot work on macOS, while PE code reads the TEB from x18 itself. macOS keeps x18 for a main executable that names the macOS 12 SDK or an older one, so the loader is linked that way (`0e1e42c`), and the dispatchers take the TEB from x18 again (`dcade67`, `908c58a`) and find the syscall frame through it, as Wine 11.20 does (`51a6336`; runtime-macos-harness.md section 2.1). iOS keeps no such compatibility, so M4.3 and M4.4 settle x18 there first (the notes of M4.3 and the risks of M4.4 below).
- Wine's PE side, built with the pinned llvm-mingw for `arm64ec`, `aarch64` and `i386` (C-0009 section 3). Only the 64-bit guest path runs before M7.3.
- FEX's ARM64EC module for `arm64ec-w64-mingw32`, built by `eng/mac/build-fex.sh` and loaded by Wine as the x86-64 emulator named under `HKLM\Software\Microsoft\Wow64\amd64` (wine_on_ios.md KQ2). The FEX fork's own Darwin changes go on its stage branch, and the hooks that Wine must provide for them, such as JIT write protection and native JIT allocation (x86_to_arm_translation.md KQ3), go into the Wine fork. No code comes from FEX-darwin, Hadron or Arknights-MacOS-Runtime, which are read as evidence only (recelilious's decisions of 2026-11-15 and 2026-11-17, C-0003 1.6).
- The Win32 test programs in `tests/win32/`, our own C17 code under MIT, built with the pinned llvm-mingw and `-Werror` by `eng/mac/build-win32-tests.sh`, which takes the target as a parameter. This stage builds x86-64; M7.3 adds the i686 builds of plan section 7.2. Each prints a fixed line format and exits with 0 only when every check passed:
  - `console.exe`, the console test program and L4's sample program: a greeting naming its architecture, the CPU feature, checksum, structured exception handling and threads checks, and a result line; an argument sets its exit code.
  - `cpu_features.exe` (vendor and feature flags from CPUID) and `checksum.exe` (a fixed 64 MiB buffer from a fixed formula, its checksum beside the expected value, and the throughput).
  - `seh.exe`, the structured exception handling program: an access violation, an integer divide by zero and a `RaiseException` call, each caught by its own handler, with compiler `__try` blocks if the pinned llvm-mingw supports them here and a vectored handler otherwise (to be confirmed in this stage).
  - `threads.exe` (interlocked updates, a critical section, events, and one worker suspended, its context changed, then resumed) and `file_io.exe` (file operations on `C:`, and `GetLogicalDrives` reporting `C:`).
- The harness in `tests/runtime/`, our own C17 code under MIT, in `tests/runtime/harness/`. Each case is a JSON file in `tests/runtime/cases/` naming the program, arguments, timeout, exit code and expected output in `tests/runtime/expected/`. Here it starts Wine's loader as a child process with a fresh temporary prefix, captures the output and compares. Lines match exactly, except lines marked as patterns, such as the CPU feature and throughput lines. Expected files hold no host path.
- `eng/mac/run-harness.sh`: builds what is missing, runs the selected cases, each in a fresh harness process, writes a summary, and exits non-zero on any failure.
- Console programs need no display driver; how the harness tells Wine to run without one is to be confirmed in this stage.
- Four contract changes on the branch `contract/m4-2-runtime-harness` (plan section 8): C-0011 1.3 adds the runtime tests and a `runtime` job; C-0004 1.1 adds `tests/runtime/` and `tests/win32/`; C-0003 1.6 registers actions/cache, says which changed fork files carry a notice and moves FEX-darwin to the reference-only list; and C-0010 1.1 says how such a file is marked. The job runs on an Apple silicon macOS runner, restores the cached fork builds, builds what is missing, runs `eng/mac/run-harness.sh` and uploads the logs. recelilious decided on 2026-11-17 that it runs for every pull request and every push to `main`, and that a merge waits for it (plan decision D14).
- `docs/design/runtime-macos-harness.md`, and a `README.md` in `tests/runtime/` and `tests/win32/` (C-0004 section 3).

Out: single-process mode, the native host and the bridge (M4.3); iOS builds (M4.4); graphics (M5.1, M5.2); the WoW64 module and i686 builds, which wait for D11 (M7.3); multi-process programs (M8.1).

**Read first.** C-0001 sections 6 and 7; C-0003 sections 4, 6 and 10; C-0004 sections 1 to 3; C-0009 sections 2 and 3; C-0010 sections 1, 3, 4 and 6; C-0011 sections 1, 2 and 4; C-0012 sections 1 and 2. Research notes wine_on_ios.md (KQ1 and KQ2), x86_to_arm_translation.md (KQ2, KQ3 and KQ5) and process_and_memory_model.md (Q1). `docs/design/forks.md`; plan sections 7.1, 7.2, 7.6 and 8.

**Deliverables.**

- `eng/mac/build-wine.sh`, `eng/mac/build-fex.sh`, `eng/mac/build-win32-tests.sh` and `eng/mac/run-harness.sh`.
- Changes on `paneport/M4.2` in `external/Paneport-wine` and `external/Paneport-FEX`, and the moved pointers.
- `tests/win32/` with the six programs, and `tests/runtime/` with the harness, cases and expected outputs, each with its `README.md`.
- The `runtime` job in `.github/workflows/`, once the C-0011 change is accepted.
- `docs/design/runtime-macos-harness.md` and the contract branch.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S4.2.1 | Wine build script for macOS, carrying merge request 11638 if needed | `eng/mac/build-wine.sh`, `external/Paneport-wine` | It builds from a clean tree with the pinned tools, and the built loader prints its version |
| S4.2.2 | PE-side build for `arm64ec`, `aarch64` and `i386` | `eng/mac/build-wine.sh` | Each architecture's module list is complete, and a sample of modules shows the machine type of its folder, read with the pinned llvm-mingw's object tools |
| S4.2.3 | FEX ARM64EC build for Darwin, with the fork's Darwin changes and the Wine-side hooks | `eng/mac/build-fex.sh`, `external/Paneport-FEX`, `external/Paneport-wine` | With the module named as the x86-64 emulator, `console.exe` prints its greeting |
| S4.2.4 | Win32 test programs | `tests/win32/`, `eng/mac/build-win32-tests.sh` | They build for x86-64 with `-Werror`; on Windows 11 they print their expected lines natively and exit with 0 (optional local check) |
| S4.2.5 | Harness, runner and expected outputs | `tests/runtime/`, `eng/mac/run-harness.sh` | A planted case with one wrong expected line and one with a wrong exit code each make the runner exit non-zero and name the case; the clean set passes |
| S4.2.6 | Runtime CI job, layout proposal and build caching | `contract/m4-2-runtime-harness`, `.github/workflows/` | Once accepted, the job passes on the branch, and a second run at the same submodule commits restores the fork builds from the cache, as its log shows |

**Verification.** All without recelilious's iPhone. This stage creates the build scripts, the harness with its cases and expected outputs, and `eng/mac/run-harness.sh`.

- `eng/mac/run-harness.sh --mode multi`, on the local Mac and in the `runtime` job once it exists. Pass: each of the six programs prints exactly its expected lines (patterns where marked) and exits with 0 within its timeout; Wine reports no unhandled exception; the planted cases fail as S4.2.5 states.
- `native` job: clang-format covers `tests/runtime/` and `tests/win32/` and clang-tidy covers `tests/runtime/` (C-0011 section 2), and CTest of the harness's output comparison passes under `asan-ubsan`. clang-tidy covers `tests/win32/` in the `runtime` job, with llvm-mingw's own clang-tidy, which finds llvm-mingw's headers (runtime-macos-harness.md section 8).
- `checks` job: REUSE, gitleaks, the personal-data check over `tests/`, lychee and `tools/CheckLicenses.cs` pass.
- Until the C-0011 change is accepted, the harness runs on the local Mac, and the pull request carries its output and lists the CI check not yet run (C-0011 section 3).

**Done when.** The deliverables exist, the four contract changes are accepted (C-0012 section 1 item 3), the `runtime` job passes on the last commit, the design document is written, the definition of done in C-0012 section 1 holds, and recelilious has merged the branch. While a contract change waits for review, the stage is Blocked with that reason (plan section 2.4).

**Risks and fallbacks.**

- Merge request 11638 may not apply to the D5 base; the fallback is a base it applies to, or a port.
- Wine 11's 4K-page simulation shares protections within a 16 KB host page, which collides with W^X where a section boundary mixes code and data (wine_on_ios.md KQ1). The two-pass protections address this, and our programs can use 16 KB section alignment (`-Wl,-section-alignment=16384`, x86_to_arm_translation.md KQ2).
- Settled on 2026-11-15 and confirmed on 2026-11-17: no code comes from FEX-darwin, so the FEX fork writes its own Darwin changes from FEX's own code and Apple's documentation, and stays MIT.
- Whether the harness needs the `com.apple.security.cs.allow-jit` entitlement for the forks' `MAP_JIT` allocations, or runs without the hardened runtime, is to be confirmed in this stage, as for M3.1's tests. Confirmed on 2026-11-16: without the hardened runtime, `MAP_JIT` memory runs code with no entitlement (runtime-macos-harness.md section 9).
- If cold fork builds do not fit the job's time limit, the job splits into a cache-warming part and a test part; the runner's limits are to be confirmed in this stage.
- Expected outputs must not depend on helpers such as `wineboot` and `services.exe` (process_and_memory_model.md Q1), because M4.3 starts one process only. No Microsoft, Valve or game binary is used (plan section 7.6).

**Hands over to.**

- M4.3: the builds, the harness, the cases and expected outputs, which must pass unchanged in single-process mode.
- M4.4: the build scripts, extended for iOS.
- M5.1, M5.2, M6.1, M6.2, M6.3, M6.5, M6.6, M7.3 and M8.1: the harness, `eng/mac/run-harness.sh`, the case format, `tests/win32/` and the `runtime` job.
- L4: `console.exe`.

**Notes from earlier stages.**

- M4.1 (session log of 2026-11-10): the forks, their integration branches and the rules for fork branches, pointers and rebases are in `docs/design/forks.md` sections 1 to 5. This stage's fork changes go on `paneport/M4.2` in each fork, and `paneport/integration` is fast-forwarded only after recelilious merges (section 4.2).
- M4.1 (session log of 2026-11-10): merge request 11638 changes `configure.ac`, so the fork's rebased copy regenerates Wine's `configure` with GNU Autoconf 2.73, the version that generated Wine 11.20's. Pin it in `eng/toolchain.json` with a `--fork-tools` check in `tools/CheckToolchain.cs`, and install it with the bootstrap's `--forks`; C-0003 registers Autoconf from version 1.4 on (forks.md section 2).
- M4.1 (session log of 2026-11-10): the forks start at Wine 11.20, at FEX-2610 with two fixes of FEX-2611 to `CheckCall`, and at DXMT `6e69d0f94290` (forks.md section 2). FEX-darwin's patches are written against FEX-2610, so they apply as written; its patch imported from the Arknights runtime is MPL-2.0, a Conditional component, and stays out until the register covers it (forks.md section 11). Superseded by recelilious's decisions of 2026-11-15 and 2026-11-17: no code comes from FEX-darwin, Hadron or Arknights-MacOS-Runtime (C-0003 1.6).
- M4.1 (session log of 2026-11-10): `eng/mac/bootstrap.sh --forks` installs the pinned build tools into `$PANEPORT_TOOLS_DIR` and hands `LLVM_MINGW` to the later CI steps, or prints its `export` line on a Mac; a build script puts `$LLVM_MINGW/bin` first on its own PATH. The first fork targets configured Wine with `--without-freetype`; the real build decides on FreeType (forks.md sections 6 and 7).
- M4.1 (session log of 2026-11-10): on the `xcode-27` image, fetching the three forks at depth 1 took about 30 s (Wine's checkout is about 500 MB), Wine's `configure` 58 s and its build tools 10 s; the bootstrap's tools take about 100 s without a cache, most of it for building Bison (forks.md sections 7 and 8).
- M4.1 (session log of 2026-11-10): caching needs `actions/cache`, which C-0003 does not register yet; register it before S4.2.6 uses it, with the keys of forks.md section 8.
- M4.1 (session log of 2026-11-10): check the linker maps of the first real FEX build against the mingw-w64 runtime objects that forks.md section 9 reviewed. An object from another runtime file adds that file's notice; one from the Cephes files is not shipped, and the stage asks recelilious.
- M4.1 (session log of 2026-11-10): the third-party code inside the forks (forks.md sections 5.3 and 10) ships once it is built; list what the builds link and propose the register rows it needs before that build, beginning with FEX's 10 fetched submodules, which have no rows, and the code that the Windows-side builds compile from the forks' own trees: tiny-json, musl's and Arm Limited's code, Wine's headers, mingw-w64's `LoadConfig.S`, VIXL's `VixlUtils.inl` and Vigna's SplitMix64 in FEX, and in DXMT the MD5 code and the small vector from dxbc-spirv and Alexander Bessonov's GUID parser (forks.md section 10, a first survey that this stage completes).
- M4.1 (session log of 2026-11-11): the FEX fork marks `External/drm-headers`, `External/Catch2` and `External/jemalloc_glibc` as `update = none`, from `dd288e6` on, because each holds GPL code and the MinGW build needs none of them: nine of the DRM headers are GPL-2.0 WITH Linux-syscall-note alone, and only `Source/Tools/LinuxEmulation`, which the MinGW build leaves out, includes them; Catch2 carries a GPL-3.0 script and is used only with `BUILD_TESTING`, which the build script keeps off; jemalloc_glibc carries GPL-3.0 `config.guess` and `config.sub` and is built only with `ENABLE_JEMALLOC_GLIBC_ALLOC`, which FEX turns off for MinGW. A build that needs one of them first needs a change to C-0003, which only recelilious can make (forks.md section 5.3).
- M4.1 (session log of 2026-11-10): LGPL-2.1 section 2(b) asks that a changed file carry a notice that it was changed, with the date, and no contract says yet how Paneport marks a changed Wine file; propose the rule before the first change to a Wine file (forks.md section 11).
- M4.1 (session log of 2026-11-10): a checkout of FEX at depth 1 holds no tag, so FEX's CMake reports an empty version; the build script sets one, such as `-DOVERRIDE_VERSION`.

**Session log.**

- **2026-11-15 (UTC), first session.** Branch `feat/m4-2-arm64ec-wine-macos`, draft pull request [#22](https://github.com/recelilious/Paneport/pull/22). M4.1, the only dependency, is Done, and D1 is recorded: every Mac step runs in CI.
  - **Done.**
    - S4.2.4: the six programs of `tests/win32/`, our own C17 under MIT, and `eng/mac/build-win32-tests.sh`, which builds them for x86-64 with the pinned llvm-mingw, `-Werror`, 16 KiB sections, linker maps and a compile database. The brief's question on SEH is answered: compiler `__try` blocks, with `-fms-extensions`. clang emits `__C_specific_handler` scope tables for MinGW but has no asynchronous exceptions there, so each fault happens in a called function. The checksum's expected value, `0x5e75a40f80343ce2`, was computed independently in C, with both ways of summing the lanes, and in JavaScript with BigInt arithmetic. The programs carry the i686 code paths, which no build has run yet.
    - S4.2.5: the harness in `tests/runtime/` (case reader, comparison with exact and pattern lines, child process in its own process group, Wine's unhandled-exception reports, logs), the seven cases and six expected outputs, the two planted cases, and `eng/mac/run-harness.sh` with its template prefix. The harness joins the native CMake project: the preset `macos-harness` builds it, and `asan-ubsan` and `tsan` run its 28 CTest cases, among them a check of every committed case and expected output.
    - S4.2.1 to S4.2.3: `eng/mac/build-wine.sh` and `eng/mac/build-fex.sh`, with the checks of S4.2.1 and S4.2.2 and the linker-map listing for forks.md section 9. They have not run yet.
    - `docs/design/runtime-macos-harness.md`; READMEs of `tests/runtime/` and `tests/win32/`; `REUSE.toml` for the expected outputs; clang-tidy's scope and `eng/mac/check-native-style.sh` extended to both folders; the `ios` job builds the Win32 programs and runs llvm-mingw's clang-tidy on them, since the `native` job has no llvm-mingw.
  - **Found.** Merge request 11638 is still open; its author keeps it on GitHub as one commit, `458eb1a48180` on `trcrsired/wine` branch `apple-silicon-mac-woa`, on Wine's master of 2026-08-13; gitlab.winehq.org refuses automated clients. The request adds no `MAP_JIT`, which FEX's code buffers need on Apple silicon (design section 2.1). Wine reads the emulator's file name from `HKLM\Software\Microsoft\Wow64\amd64` and loads it from `C:\windows\system32`, falling back to its builtin folder. FEX-2610's Unix library is optional. FEX-darwin moved its pin to a commit after FEX-2611 on 2026-11-11, and its macOS support is now five patches imported from Hadron, a Mac app that plays Windows games from a Steam library; the FEX-2610 queue is its commit `ca7997932ee7`. The pinned clang-tidy flags `&&`, `||` and `!` results and `bool` conditions of `?:` that become `bool` values in C, which the code here now avoids, as the native host does.
  - **Verification.** On the workstation, with WSL's clang 22 as a Linux stand-in: the 28 CTest cases of the harness pass under AddressSanitizer and UndefinedBehaviorSanitizer; an end-to-end run with a stand-in loader passes the clean cases and fails the planted wrong line and wrong exit code with their names, and a reported unhandled exception; clang-format is clean, and clang-tidy is clean on `tests/runtime` except Linux's own declaration of `environ`, which macOS lacks. The personal-data and license checks pass. CI on the pull request runs the `dotnet`, `checks`, `native` and `ios` jobs; the pull request records their results. Not run yet: the Wine and FEX builds and the harness under Wine.
  - **Contract proposals.** On the local branch `contract/m4-2-runtime-harness`, four commits on `main`, not pushed until review (C-0012 section 2): C-0011 1.1 (`e2bc461`), the `runtime` job and its test level, running for every pull request and joining the jobs a merge needs, the two points that the brief leaves to recelilious; C-0004 1.1 (`7f07d6c`), `tests/runtime/` and `tests/win32/` in the layout; C-0003 1.6 (`c1fea91`), `actions/cache` and a pointer to C-0010 for changed files; C-0010 1.1 (`2e1ffc3`), the notice line in a changed LGPL file of a fork.
  - **Waiting on recelilious.** Three decisions, asked on 2026-11-15: downloading checkouts of the Wine and FEX forks and of merge request 11638's commit for the fork work; whether Hadron's patches may enter the FEX fork under C-0001 section 6 (recommended: no, and write FEX's macOS changes in the fork); and a scratch workflow for the Wine and FEX builds and the harness until the `runtime` job exists. The contract review.
  - **Left.** The fork changes on `paneport/M4.2`: merge request 11638 rebased onto Wine 11.20, with `configure` regenerated by GNU Autoconf 2.73, which is pinned then; `MAP_JIT` for executable allocations and the write scopes; FEX's write scopes and 16 KB guard regions; the notice lines of C-0010 1.1 once accepted. The first runs: Wine's and FEX's builds, the module list, the linker map, the template prefix and the cases, which answer the open questions of the design's section 9. The `runtime` job with `actions/cache` once C-0011 1.1 and C-0003 1.6 are accepted. The register rows for Wine's bundled PE libraries and FEX's compiled submodules and in-tree code, read from their license files, before M4.4 ships them.
  - **For later sessions.** Notes left in the briefs of M4.3 and M7.3, in the L7 brief.
- **2026-11-16 (UTC), second session.** The same branch and pull request, after recelilious's decisions. The harness passes all seven cases under Wine and FEX on the runner, and fails the planted cases with their names.
  - **Decisions.** recelilious answered the three questions on 2026-11-15, through the session that coordinates the stages. Downloads: only a checkout of the Wine fork at depth 1, of the FEX fork without submodules, and of merge request 11638's commit `458eb1a`, as source that nothing runs, deleted when the stage no longer needs them. Hadron: no code from Hadron or from FEX-darwin's patches that build on it; the FEX fork's macOS changes are written from FEX's own code and Apple's public documentation, without opening those patches. Scratch CI: a throwaway workflow on `scratch/m4-2-*` branches, with registered actions pinned by commit, no `actions/cache`, no secrets, read permissions, no artifacts, and each branch deleted after its run. On 2026-11-16 recelilious set a standing mode in which a session waits only on contract changes, open decisions, downloads, design choices and irreversible actions.
  - **Done.**
    - Wine fork, `paneport/M4.2`: `8fe7cfe` carries merge request 11638 by trcrsired, rebased onto Wine 11.20, with the request's own `configure` hunks; `42f009e` adds the notice line of C-0010 1.1 to the 18 files it changes; `53cf7fa` maps the code that FEX allocates as ARM64EC code with `MAP_JIT` and exports `__wine_jit_write_protect`; after the probes, `0e1e42c` links the loader with 16 KB segments and the SDK version 12, `dcade67` takes the TEB from x18 again in the syscall dispatcher, and `908c58a` drops the request's other uses of `TPIDR_EL0` and its reload of x18 (design section 2.1).
    - FEX fork, `paneport/M4.2`, branched from `dd288e6`: `13c0a6a` brackets every write to FEX's code buffers with a write scope, `4d07acd` makes its guard regions 16 KB on Windows builds, `026d646` does the same for the call-return stack, and `5c3cbd8` raises the x86 divide error for a zero divisor on Windows builds (design section 3.1).
    - This branch: the pointers move to those commits (`18cc96c`, `f294105`, `cc7a647`, `7b9f820`, `b4f7bd0`); the Wine build's module check accepts ARM64X modules (`3af2d16`) and checks the segments and SDK version of the loader (`cc7a647`, `b2f1053`); the FEX build reads lld's map (`3513951`); the design document, `forks.md`, and notes for M4.4 and M7.3 (`ff58c84`, `ea8b57c`, `4581329`).
    - The contract branch `contract/m4-2-runtime-harness` gains C-0003 1.6 items 4 and 5: FEX-darwin's row moves to the reference-only list, with a row for Hadron and the decision of 2026-11-15.
    - A survey of the third-party code that the builds compile (design section 10).
    - Rebase: #21 (M1.3) and #23 (M1.3's C-0011 1.1) merged into `main` on 2026-11-16, so this branch was rebased onto `32386e5`. The conflicts were tables and steps that both sides extended, and every side was kept: `eng/README.md`, `docs/design/README.md`, the `ios` job in `ci.yml` and in `.github/workflows/README.md`, the steps of `docs/design/repository-checks.md`, renumbered, and the notes for M4.4. `src/native/CMakeLists.txt` merged by itself, keeping `device.c` and the framework identifier of D3. The contract branch was rebuilt on `main` with the same five commits; its proposal for C-0011 is now version 1.2, since 1.1 is M1.3's.
  - **Found.**
    - The rebased request builds: Wine configures and builds for `arm64ec`, `aarch64` and `i386` with Xcode 27.1's clang 23.1.5 and llvm-mingw 20261104, and the loader prints `wine-11.20`. llvm-readobj reports the 64-bit modules as ARM64X files, and Wine's programs exist in the 64-bit folder only, which the first module check did not expect.
    - macOS 27 on the runner kills an arm64 executable with 4 KB segments at exec time, which is how the request linked its loader, and keeps x18 only for a main executable that names the macOS 12 SDK or an older one; it puts its own value back into `TPIDR_EL0`, on which the request relied. `bin/wine` is Wine's launcher from `tools/wine`, which execs the loader in `lib/wine/aarch64-unix`. Executing code from file mappings, from anonymous memory made executable, and from `MAP_JIT` memory all work without an entitlement, and `MAP_JIT` refuses `MAP_FIXED`, as the hooks assume.
    - FEX lowers x86 `div` and `idiv` to ARM64's division, which returns zero for a zero divisor, so no guest saw a divide error until `5c3cbd8`; the quotient overflow that also raises it is not checked yet.
    - lld's map names an archive member without its archive, so the first FEX build's count of library members was zero; mingw-w64 names its members after their library, which the check now uses. FEX's module links no object of mingw-w64's runtime, as `forks.md` section 9 asked the first real build to check.
    - The survey: Wine compiles FFmpeg's `libavutil/aarch64/crc.S`, which states GPL-2.0-or-later, and FEX's Cephes has no license text; twelve licenses and three notices are not on C-0003 section 5's list; Wine's `NOTICES.md` misses several notices. M4.4 registers this code before it ships it, and the plan of `forks.md` section 10 moves there with it.
    - The request still writes two global variables for the TEB and the syscall frame, defines its TEB Unix calls where a build for x86-64 Linux skips them, and has no WoW64 entries for its Unix calls; a 32-bit process cannot reserve the low 4 GB, which macOS keeps as page zero (design section 11, notes for M7.3).
    - lychee's failures on the pull request on 2026-11-15 were cmake.org's expired certificate and a passing 404 of lists.gnu.org, not links of this branch; both cleared on 2026-11-16.
  - **Verification.** Scratch runs of the Wine and FEX builds and the harness, each on a branch deleted after its run; their commits hold this branch as it was before the rebase:
    - [43695160263](https://github.com/recelilious/Paneport/actions/runs/43695160263), `scratch/m4-2-first-build`, Wine `42f009e` and FEX `dd288e6`: Wine configured in 44 s, built in 1572 s with 3 jobs and installed in 32 s; its module check failed on its own expectations, fixed in `3af2d16`. FEX built in 94 s, the test programs and the harness in 11 s.
    - [43880164998](https://github.com/recelilious/Paneport/actions/runs/43880164998), `scratch/m4-2-jit`, Wine `53cf7fa` and FEX `026d646`: both forks build with the hooks, and the module check passes. `wineboot --init` was killed with signal 9 about 3 s after it started, before Wine printed anything.
    - [43888072005](https://github.com/recelilious/Paneport/actions/runs/43888072005), `scratch/m4-2-diag`: the loader, `wineserver` and `ntdll.so` carry valid ad-hoc signatures, and the system logged only AMFI's notes on them, which every program built on the runner gets.
    - Probes, small programs of our own compiled and run on the runner: [43895941446](https://github.com/recelilious/Paneport/actions/runs/43895941446) (`scratch/m4-2-probe`, whose full build was cancelled once outdated), [43896386188](https://github.com/recelilious/Paneport/actions/runs/43896386188), [43896798225](https://github.com/recelilious/Paneport/actions/runs/43896798225) and [43897063226](https://github.com/recelilious/Paneport/actions/runs/43897063226) (`scratch/m4-2-probe2` to `probe4`). They found what design section 9 records about executable memory, 4 KB segments, x18 and `TPIDR_EL0`.
    - [43898193842](https://github.com/recelilious/Paneport/actions/runs/43898193842), `scratch/m4-2-loader`, Wine `dcade67`: the new loader check failed on the launcher, fixed in `b2f1053`.
    - [43905595489](https://github.com/recelilious/Paneport/actions/runs/43905595489), `scratch/m4-2-loader2`: Wine starts, creates the prefix, connects to its wineserver and loads `ntdll.dll`, then both of `wineboot`'s processes stop with a stack overflow in `ntdll.dll`.
    - [43913447326](https://github.com/recelilious/Paneport/actions/runs/43913447326) (`scratch/m4-2-seh`) and [43920675307](https://github.com/recelilious/Paneport/actions/runs/43920675307) (`scratch/m4-2-lldb2`; [43920563956](https://github.com/recelilious/Paneport/actions/runs/43920563956) was cancelled for a wrong address): the first PE code faults in `loader_init` with x18 zero, and every later use of the TEB faults again until the stack runs out. Two more probes, [43927270434](https://github.com/recelilious/Paneport/actions/runs/43927270434) and [43927636186](https://github.com/recelilious/Paneport/actions/runs/43927636186) (`scratch/m4-2-probe5`, `probe6`), showed that macOS keeps x18 in that setting, so Wine itself zeroed it; fixed in `908c58a`.
    - [43928068884](https://github.com/recelilious/Paneport/actions/runs/43928068884), `scratch/m4-2-x18`: the first harness run. The template prefix took 58 s; `checksum`, `cpu_features`, `file_io` and `threads` passed, and the other three cases failed on the divide check alone.
    - [43936699061](https://github.com/recelilious/Paneport/actions/runs/43936699061), `scratch/m4-2-de`, Wine `908c58a` and FEX `5c3cbd8`: the workflow passed. Wine configured in 64 s, built in 1799 s and installed in 31 s; FEX configured in 14 s and built in 71 s, and its map lists 235 input files and no object of mingw-w64's runtime. `wineboot` made the template prefix in 63 s, and all seven cases passed in 10 to 13 s each: `checksum`, `console_exit_code`, `console`, `cpu_features`, `file_io`, `seh` and `threads`. The planted cases failed and were named: `wrong_exit_code` exited with 3, not 4, and `wrong_line` differs in line 1. This answers S4.2.1 to S4.2.5 by script.
    - After the rebase, on the workstation: the personal-data check and the license check pass; with WSL's clang as a Linux stand-in, the harness's 28 unit cases pass under AddressSanitizer and UndefinedBehaviorSanitizer, and the end-to-end run with a stand-in loader behaves as before. CI on the pull request at `4581329`, the rebased head, passes: `checks`, `dotnet` on both runners, `native`, and `ios` in 16 min 19 s ([run](https://github.com/recelilious/Paneport/actions/runs/43940249792)).
  - **Downloads.** The three checkouts that recelilious allowed, in the session's scratchpad since 2026-11-15, read and changed as source; nothing in them was run. They stay while the review of this branch may still ask for changes to the forks, and are deleted when the stage's fork work ends.
  - **Waiting on recelilious.** The review of the four contract proposals on `contract/m4-2-runtime-harness` (C-0011 1.2, C-0004 1.1, C-0003 1.6, C-0010 1.1) and of the move of the register rows to M4.4 (design section 10); the independent review of the pull request.
  - **Left.** S4.2.6: once C-0011 1.2, C-0004 1.1 and C-0003 1.6 are accepted, the `runtime` job in `.github/workflows/ci.yml` with `actions/cache`, its first run on the branch, and a second run at the same submodule commits that restores the fork builds from the cache. Deleting the three downloads when the stage's fork work ends.
  - **For later sessions.** Notes left in the briefs of M4.4 (register rows, GPL file, Cephes, the JIT pool on iOS) and M7.3 (WoW64 gaps).
- **2026-11-17 (UTC), revision of the contract proposals.** The same branch and pull request. recelilious answered the two points that the brief leaves open, and the session that coordinates the stages checked the four proposals against `main` and this branch.
  - **Decisions.** On 2026-11-17 recelilious decided that the `runtime` job runs for every pull request and every push to `main` and that a merge waits for it, with each fork build saved to the cache as soon as it is built, a 90-minute timeout and NuGet caches saved only on `main` (plan decision D14). recelilious also confirmed that FEX-darwin as a whole, its Wine patch and scripts included, and Arknights-MacOS-Runtime are reference only, as Hadron is; M5.2 does not open Arknights-MacOS-Runtime's patches either.
  - **Done.**
    - The contract branch, rebuilt on `main` at `4d883e6` with one commit for each contract, not pushed (C-0012 section 2): C-0011 1.3 (`15ae253`), which is 1.3 because M1.3's proposal for the scan scope takes 1.2 and merges first; C-0004 1.1 (`1780260`); C-0003 1.6 (`fc7f9a1`); C-0010 1.1 (`ee947d3`). Against the earlier proposals, C-0011 states the job's trigger on its own, names the keys of the tools cache and the fork caches, saves each build as soon as it is built, moves the build and analysis of the Win32 test programs into the `runtime` job, and says that the harness's unit tests run in the `native` job. C-0004 lists every folder of `tests/` and leaves the bundling of test programs to M4.4. C-0003 extends the dating sentence of section 6, covers a file under the LGPL in any fork, and lists FEX-darwin, Hadron and Arknights-MacOS-Runtime in section 7 with their licenses. C-0010 allows several dates on one line, keys the notice on the license of the file as well as the fork's, Apache-2.0 included, narrows the exemption of generated files, and says where the line goes, when it may follow carried work and when it goes.
    - Wine fork: `f95f7a1` adds the notice lines to `configure` and `include/config.h.in`, which carry the request's hunks placed by hand, so the revised rule gives them lines of their own; this branch moves the pointer to it.
    - This branch: decision D14 and two rows of plan section 8; the briefs of M4.2, M5.2 and M7.3, `forks.md` and the design document follow the decisions.
  - **Found.** actions/cache v6.1.0, its newest release, is commit `55cc8345863c7cc4c66a329aec7e433d2d1c52a9`. Hadron's own code is under BSD-3-Clause, and each folder of its `patches/` under the license of the project it changes, as its license files say.
  - **Waiting on recelilious.** The final acceptance of the four proposals.
  - **Left.** S4.2.6, once the proposals are accepted: the `runtime` job, with the build and analysis of the Win32 test programs moved there from the `ios` job, actions/cache mapped in `eng/license-map.json` and pinned at v6.1.0, and NuGet caches saved only on `main`; its first run, and a second run that restores the fork builds. Rebasing this branch and the contract branch onto `main` once M1.3's C-0011 1.2 has merged. Deleting the three downloads when the stage's fork work ends.
- **2026-11-18 (UTC), fourth session.** The same branch and pull request, after recelilious accepted the four contract changes on 2026-11-17.
  - **Done.**
    - Contract pull request [#29](https://github.com/recelilious/Paneport/pull/29): the branch `contract/m4-2-runtime-harness`, rebased onto `main` after M1.3 accepted C-0011 1.2, with one acceptance commit for each of C-0011 1.3, C-0004 1.1, C-0003 1.6 and C-0010 1.1. It merges right before this branch.
    - This branch, rebased onto `main` at `ff70eb8`. The commit that built the Win32 test programs in the `ios` job was dropped, so the branch leaves that job as `main` has it.
    - S4.2.6: the `runtime` job (`d016f9b`), as C-0011 1.3 describes it; the `dotnet` job saves NuGet caches only on `main` (`fd32493`); the workflows README, `repository-checks.md`, the design document and `forks.md` follow (`b54318d`).
  - **Verification.** The cold run, [44421264200](https://github.com/recelilious/Paneport/actions/runs/44421264200) on `fd32493`, passed in 44 min 16 s, 2120 s of them for Wine. The warm run at the same fork commits, [44421739191](https://github.com/recelilious/Paneport/actions/runs/44421739191) on `b54318d`, restored the tools and both forks from the cache and passed in 4 min 23 s. In both, all seven cases passed and the planted cases failed with their names. `checks` fails only on the license check until #29 brings the register row of `actions/cache`.
  - **Downloads.** The three checkouts of 2026-11-15, the Wine fork, the FEX fork and merge request 11638's commit, were deleted from the session's scratchpad on 2026-11-19, once the job had passed. Nothing in them was run.
  - **Left.** The independent review of this pull request and its fixes; then the rebase onto `main` once #29 has merged, and a green run of every job.
- **2026-11-22 (UTC), fix round 1 of the review of #22.** The same branch and pull request. The independent review of the branch at `fef2aa1` confirmed 8 of its claims and 14 in part and found new defects, three of them of high severity; the session that coordinates the stages decided the fixes, and recelilious decided A to D on 2026-11-21.
  - **Decisions.** recelilious approved the four recommendations on 2026-11-21: Cephes' e-mailed BSD permission counts as its license, with its register row in M4.4 (A); #29's acceptance commit of C-0004 1.1 is corrected to the approved tree, which the coordinating session did on 2026-11-22, moving #29's head from `b6806b4` to `1c4283a` (B); the fork's trust in x18 is a deviation from this stage's scope, recorded in the scope with its basis and the notes for M4.3 and M4.4 (C); and GNU Make gets a Tool row in a later change of the register, without blocking this pull request (D).
  - **Done.**
    - The branch, rebased onto `main` at `09fb3d8`, with the notices generator of #30 and the thread-control fix of #31.
    - Wine fork, `paneport/M4.2`: `6c0601b` adds the flag for the dynamic shared user data for arm64ec, in `configure.ac` and by hand in `configure`, and `fb8609e` makes kernelbase read the data through ntdll's export (F1); `0a3519e` takes a thread's syscall frame from the thread's own data instead of a global variable (F10). The pointer moves to `0a3519e` (`5ab668d`).
    - FEX fork, `paneport/M4.2`: `9614dd8` opens a write scope in the handler for misaligned accesses before its spin lock (F2); `e124d2d` reads the divisor of DIV and IDIV once (F3); `379b052`, `bddc603` and `aa8f7a6` check the handler's write scope by a depth that each thread counts, and report a missing scope through FEX's log. The pointer moves to `aa8f7a6` (`aca91bc`).
    - The build scripts (F5 to F7), the harness and its tests (F9), the test programs' checks of F1 to F3 and F8, CI (F11 and F12) and the documents (F4, F13, A, C and D), each as the review's finding proposed.
  - **Found.**
    - F10, the intermittent abnormal exit of the threads check in run 44429601493: merge request 11638's `__wine_get_syscall_frame_c` stored the thread's syscall frame in a global variable and returned it from there, so a thread could take the frame of another that entered a dispatcher at the same time, run its syscall on that thread's kernel stack, and leave its own x18 and stack pointer for that thread to return with (runtime-macos-harness.md section 2.1). Probes in `ntdll.so` at each syscall entry and in each signal handler showed a thread's frame holding a neighbour's x18 and stack pointer after `NtAlertThreadByThreadId`, though the thread's own x18 had been right when it entered. Ruled out on the way: FEX, TSO and self-modifying code, the reuse of a dead thread's thread data, TEB or stack, an early return from `pthread_join`, a signal in the dispatchers' user-stack windows, and the kernel: a program without Wine that names SDK 12 kept every thread's x18 through 94 billion checks while 712,428 threads came and went (runtime-macos-harness.md section 9).
    - The runner keeps `MAP_JIT` memory writable and executable for every thread, so the `runtime` job cannot catch a missing write scope through the hardware (the notes for M4.3 and M4.4); and FEX's Windows C runtime has no `stderr`, so a check inside FEX's module reports through FEX's log.
    - FEX's divisor read twice showed only with `FEX_MULTIBLOCK=0` on the runner, so the `seh` case, which runs FEX's defaults, catches it only now and then (runtime-macos-harness.md section 4).
  - **Verification.**
    - F10: run [45029460328](https://github.com/recelilious/Paneport/actions/runs/45029460328), cold, on the fixed forks: with `FEX_MULTIBLOCK=0`, a native ARM64 program of the threads check's first three phases and threads.exe under FEX each passed 20 of 20 runs with this branch's `ntdll.so`, and failed 15 and 6 of 20 runs with one built from `f95f7a1`, the fork's commit before the fix. The cold job took 35 min 33 s, 1321 s of them for building Wine.
    - F2: run [44992054732](https://github.com/recelilious/Paneport/actions/runs/44992054732): a second thread's misaligned access passes with the handler's write scope; without it, the depth check reports "Write scope depth check" and the program fails.
    - F3: runs [45026809747](https://github.com/recelilious/Paneport/actions/runs/45026809747) and [45027825766](https://github.com/recelilious/Paneport/actions/runs/45027825766): with `FEX_MULTIBLOCK=0`, the divisor race gave wrong quotients in 6 of 8 runs at `5c3cbd8` and in none of 8 at `e124d2d`.
    - F1: before the fix, a program that reads the three clocks crashed in `GetTickCount` in 2 of 2 runs of a diagnosis.
    - The final runs are listed in the pull request.
  - **Downloads.** None: the CI logs and the forks' files were read through the GitHub API, in memory.
  - **Waiting on recelilious.** The Tool row for GNU Make in a later change of the register (D).
  - **Left.** The merge of #29, then the rebase onto `main` and a green run of every job.
  - **Correction.** The log of 2026-11-16 names the wrong compiler for the Unix side: Xcode 27.1's Apple clang 21.0.0 builds it, and llvm-mingw 20261104, with LLVM 23.1.5, the PE side, as the Build Wine step of run [45029460328](https://github.com/recelilious/Paneport/actions/runs/45029460328) prints.
  - **For later sessions.** Notes left in the briefs of M4.3 (x18 in single mode, `MAP_JIT` on the runner), M4.4 (`KUSER_SHARED_DATA`, `MAP_JIT`) and M7.3 in the [L7 brief](L7-steam-library.md) (`KUSER_SHARED_DATA`).
- **2026-11-22 (UTC), fix round 2 of the review of #22.** The same branch and pull request. The check of fix round 1 at `96f389a` found 43 of its 49 fixes holding and six holding in part, and 25 new defects, three of them of medium severity and none of high; the session that coordinates the stages decided the fixes, none of which needed recelilious.
  - **Done.**
    - Wine fork, `paneport/M4.2`: `51a6336` restores Wine 11.20's prologues of `__wine_syscall_dispatcher` and `__wine_unix_call_dispatcher`, which find the syscall frame through x18, and drops the request's `__wine_get_syscall_frame_c` (K1). The pointer moves to `51a6336` (`2b4ad0a`). The FEX fork stays at `aa8f7a6`.
    - The test programs: threads.exe suspends a thread that loops on a syscall 1000 times and reads its context each time (K1's check); seh.exe's filter also takes `EXCEPTION_INT_OVERFLOW` as a raise, since Windows reads the divisor again to choose the exception code (H1); and the divisor race counts its 20,000 divisions from the first divide error, within at most 10 s.
    - The harness: a case may set environment variables and run several times, and the new cases `seh_multiblock_off` and `threads_multiblock_off` run seh.exe 3 times and threads.exe 5 times with `FEX_MULTIBLOCK=0` (F3's and F10's checks); a unit case pins the truncation flag of a cut error stream (HV2).
    - The build scripts: `build-win32-tests.sh` searches a copy of each image without zero bytes and with forward slashes, so that UTF-16 and backslash forms of a local path show too, and handles an unset or empty `HOME` (H2); `build-wine.sh` fails when otool lists no segment of the loader (K3), or when a PE architecture folder that `--enable-archs` names is missing (KV1).
    - The documents, as decided: K1, K2, K4 to K7, KV2, H3, C2 to C6, CV1, CV4, R22CD8, R22CD13, R22CD14 and the nits.
  - **Found.**
    - Setting the context that it had read, the check of the syscall loop met a separate race on the fixed build: in 1 of the 10 runs of `threads_multiblock_off` in run [45049881895](https://github.com/recelilious/Paneport/actions/runs/45049881895), the thread resumed at its x86-64 RIP as its native PC and crashed. The check now reads the context only, and M4.3's thread control settles the race (runtime-macos-harness.md section 11, the notes of M4.3). M4.3 found that it does not settle it by itself (single-process-wine.md sections 7 and 13).
    - Windows 11 reads the divisor again after a divide error to choose the exception code, so a division whose divisor the other thread has just changed from 0 to 1 raises `EXCEPTION_INT_OVERFLOW`, which ended seh.exe natively there (H1).
  - **Verification.**
    - K1, with `FEX_MULTIBLOCK=0`: in run [45049881895](https://github.com/recelilious/Paneport/actions/runs/45049881895), whose check also set the context back, threads.exe hung in 20 of 20 runs with an `ntdll.so` built from `0a3519e` and passed 20 of 20 with `51a6336`; in run [45061785316](https://github.com/recelilious/Paneport/actions/runs/45061785316), reading the context only, it hung in 20 of 20 runs with `0a3519e` and passed 60 of 60 with `51a6336`.
    - The new cases, with `FEX_MULTIBLOCK=0`: seh.exe with FEX's module from `5c3cbd8` failed 17 of 20 runs (run 45049881895), so 3 runs catch a return of the double read in 99.7% of jobs; threads.exe with an `ntdll.so` built from `f95f7a1` failed before its syscall loop, F10's kind of failure, in 12 and 11 of 20 runs (runs 45049881895 and 45061785316), and in 6 of 20 in fix round 1's run 45029460328, so 5 runs catch a return of the shared syscall frame in about 96% of jobs at those 29 of 60. The two cases took 9.7 s and 17.7 s in run 45061785316, `threads_multiblock_off` still with 10 runs.
    - H1, natively on the workstation's Windows 11: the old seh.exe died with `0xC0000095` in 15 of 15 runs, and the fixed one passed 15 of 15; the new threads.exe passed 5 of 5.
    - H2: of four probe images, with a wide-string path and three backslash `__FILE__` paths, the old search found none and the new one all four; clean images pass both, and an empty `HOME` no longer flags every image.
    - K3 and KV1: with stand-ins for an otool that fails, a missing i386 folder and no PE folder at all, the old script printed "ready" and exited with 0, and the new one exits with 1; the clean stand-in passes both.
    - HV2: without the truncation flag that `child.c` sets, the new unit case fails.
    - The final runs are listed in the pull request.
  - **Downloads.** None: the CI logs and the forks' files were read through the GitHub API, in memory.
  - **Waiting on recelilious.** The Tool row for GNU Make in a later change of the register (D), and who builds FEX's redirection of reads of the shared user data, which the coordinating session asks (K2).
  - **Left.** The merge of #29, then the rebase onto `main` and a green run of every job. The message of FEX's `aa8f7a6` does not say why iOS needs the change: its depth check guards the write scope that iOS enforces. That reason goes into the FEX fork's next commit, or into the message when the branch is next rebased, without rewriting the branch before then (forks.md section 4.4, K6).
  - **Correction.** The log of 2026-11-16 says that twelve licenses and three notices are not on C-0003 section 5's list, and that FEX's Cephes has no license text. The notices are four, range-v3's three and the University of Michigan's notice that OpenLDAP carries, and Cephes has a license text, `External/cephes/LICENSE`, which rests on an e-mail in which its author allowed BSD terms (runtime-macos-harness.md section 10).
  - **For later sessions.** Notes left in the briefs of M4.3 (the dispatchers' prologue state for its context code, and the race in the ARM64EC suspension), M4.4 (Wine's x64 syscall thunks and the shared user data) and M7.3 in the [L7 brief](L7-steam-library.md) (the same thunks, and the shared user data of the i386 build).
- **2026-11-22 (UTC), rebase onto `main` after #29.** The same branch and pull request. The coordinating session's check of fix round 2 found no defect, and #29 merged as `ea8ee29`, which brings C-0011 1.3, C-0004 1.1, C-0003 1.6 and C-0010 1.1 to `main`.
  - **Done.** The branch, rebased onto `ea8ee29` without conflicts: its tree differs from `ccf0625` only by #29's changes under `docs/contracts/`. With `actions/cache` in the register on `main`, the license check of the `checks` job passes too. M4.2 and S4.2.1 to S4.2.6 are set to Done, since only the merge is left of the Done-when list (plan section 3.3).
  - **Verification.** CI on the rebased head, which the pull request lists.
  - **Left.** recelilious merges #22. Then each fork's `paneport/integration` is fast-forwarded to the recorded commit, Wine's `51a6336` and FEX's `aa8f7a6`, by recelilious or by Claude when recelilious asks, and the forks' `paneport/M4.2` branches are deleted (forks.md section 4.2). The items that wait on recelilious stay as fix round 2 lists them.

## M4.3 Single-process Wine on macOS

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L4 |
| Depends on | M4.2, M2.2 |
| Decisions needed | None from plan section 4.2. The choice between in-process `wineboot` and the template prefix (plan section 7.4) is made in this stage's design document and reviewed in the pull request. |
| Size | XL |
| Branch | `feat/m4-3-single-process-wine` |
| Design documents | `docs/design/single-process-wine.md` |

**Goal.** Run Wine as iOS needs it: the wineserver as a thread and the first Windows process as a group of threads in one process that never forks or execs (C-0004 section 1), started through the host's session API and the Wine bridge (C-0005 sections 2 and 3), while the dispatcher (M2.2) keeps the fault signals (C-0005 section 4). Every M4.2 harness test passes unchanged.

**Scope.**

In:

- `docs/design/single-process-wine.md` (S4.3.1), covering the items below with its sources (C-0001 section 6). It names the Wine helpers that are not started (`wineboot`, `services.exe`, `explorer.exe`, `winedevice.exe`, plug and play; process_and_memory_model.md Q1). Its address-space plan, which M7.3 reads, places the guest's images, the relocated shared user data and the TEBs (as merge request 11638 does, wine_on_ios.md KQ1), lists the guest reservations registered through the bridge (C-0005 section 3), and keeps room for 32-bit guest windows.
- The wineserver's event loop on a thread the host creates (C-0004 section 1), reached by the first process without a server socket in the file system (S4.3.2). Whether Wine's request channels and file descriptor passing work unchanged inside one process is to be confirmed in this stage.
- The first process started on a new pthread instead of Wine's double fork and exec of the loader (wine_on_ios.md KQ1), with no `fork`, `exec` or `posix_spawn` (S4.3.3).
- Signals (S4.3.4). The fork never installs handlers for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP or SIGABRT; it registers its guest fault handler through the bridge and marks every pseudo-process thread as a guest thread (C-0005 sections 3 and 4). The design document maps each signal upstream Wine handles (wine_on_ios.md KQ1) to its replacement; for SIGINT and SIGUSR2, which C-0005 section 4 does not name, that is to be confirmed in this stage against the dispatcher's design. Handlers never assume that x18 or `TPIDR_EL0` survive signal delivery.
- The dispatcher check (S4.3.4): test builds check after `pp_session_start` that the dispatcher still holds all six fault signals, and fail the session otherwise (C-0005 section 4).
- Thread control (S4.3.5): suspend, context read and write, wake-ups for queued system calls and termination through Mach thread calls and in-process wake-ups; the in-process wineserver never sends SIGUSR1 or SIGQUIT (C-0005 section 4).
- Teardown and exit (S4.3.6). `ExitProcess` and `TerminateProcess` end the pseudo-process's threads and report a process-exited event with the exit code, and the last exit reports session-ended (C-0005 section 2). No path calls `exit` or `_exit`. `pp_session_stop` ends the wineserver thread; a second `pp_session_start` fails with `PP_E_SESSION_EXISTS`.
- Prefix bootstrap and drive letters (S4.3.7). The design document chooses between wineboot's steps run in-process and the template prefix (plan section 7.4). With no `winedevice.exe` or `mountmgr.sys`, the fork publishes drive letters itself, since otherwise `GetLogicalDrives` returns 0 (process_and_memory_model.md Q1): `C:` for the prefix and, per launch, one letter for the program's folder. No drive maps the host's root.
- The bridge header `src/native/include/paneport/wine_bridge.h` (S4.3.8): `pp_wine_bridge_t` with the members this stage needs (logging, guest thread marking, guest reservations, fault handler registration, process and session events). It is MIT, includes no other Paneport header, and the fork's build reaches it through `src/native/include` (C-0005 section 3). The fork's entry header holds declarations only, under the fork's license.
- The host session API (S4.3.8): `pp_session_start`, `pp_session_stop`, `pp_process_launch`, `pp_process_get_state` and `pp_process_terminate` (C-0005 section 2), for the first process. The session configuration gets the members this stage uses (prefix path, architecture, environment); later stages append theirs (C-0005 section 1). `pp_process_launch` can capture standard output and error through a pipe the host gives the process as its standard handles; each line reaches the log callback marked as guest output with the process handle. Paneport.Interop bindings and conformance entries come with the new structs (C-0005 section 5).
- The JIT precondition stays (C-0005 section 2). M3.1 is not a dependency here, so a test-build hook on the harness reports `ready` and FEX allocates code memory as in M4.2, until M4.4 replaces the hook.
- The fork and exec trap (S4.3.9): test builds of the harness intercept `fork`, `vfork`, the `exec` family, `posix_spawn`, `system`, `popen` and any sending of SIGUSR1 or SIGQUIT; a call fails the case and names the caller (plan section 7.1). How the trap intercepts calls on macOS is to be confirmed in this stage.
- Single-process mode becomes the harness default; `--mode multi` stays for comparisons.

Out: a second Windows process, `CreateProcess` from a guest and helper programs (M8.1); iOS builds and the pool hand-off (M4.4); display, input and audio (M5.1, M6.1, M6.2); 32-bit guests (M7.3).

**Read first.** C-0004 sections 1 and 2; C-0005 sections 1 to 5; C-0006 section 3; C-0010 sections 3 and 4; C-0011 sections 1 and 4; C-0012 section 1; C-0001 section 6. Research notes wine_on_ios.md (KQ1 and KQ4), process_and_memory_model.md (Q1 and Q3), x86_to_arm_translation.md (KQ4) and ios_platform_constraints.md (section 3). `docs/design/runtime-macos-harness.md`, `docs/design/forks.md` and the design document of M2.2.

**Deliverables.**

- `external/Paneport-wine` on `paneport/M4.3`: the server thread, in-process start, signal and thread-control changes, exit path, prefix bootstrap, drive letters and the entry header; `external/Paneport-FEX` only if FEX needs a change. The pointers move.
- `src/native/include/paneport/wine_bridge.h` and the session and process declarations.
- `src/native/host/`: session control, the bridge table, output capture, the JIT test hook and the dispatcher check.
- `src/Paneport.Interop/` and `tests/Paneport.Interop.Tests/`: bindings and conformance entries.
- `tests/runtime/`: single-process mode, the trap and the session cases; `tests/native/`: the CTest cases.
- `docs/design/single-process-wine.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S4.3.1 | Single-process design document, with the address-space plan | `docs/design/single-process-wine.md` | Review against C-0004 section 1 and C-0005 sections 3 and 4; every Wine signal and helper has a stated replacement |
| S4.3.2 | wineserver thread and in-process connections | `external/Paneport-wine` | Harness: a session starts and stops 20 times, each in a fresh harness process, and the server thread ends cleanly each time |
| S4.3.3 | In-process start of the first process | `external/Paneport-wine` | Harness: `console.exe` prints its expected lines with the trap armed |
| S4.3.4 | Signal integration through the bridge, and the dispatcher check | `external/Paneport-wine`, `src/native/host/` | Harness: `seh.exe` passes, so its faults took the guest path; a test-only path that installs a SIGSEGV handler after session start makes the check fail the session |
| S4.3.5 | Mach thread control in the fork | `external/Paneport-wine` | Harness: `threads.exe` passes its suspend and context case, and the trap counts no SIGUSR1 or SIGQUIT |
| S4.3.6 | Teardown and exit semantics | `external/Paneport-wine`, `src/native/host/` | Harness: the process-exited event carries 0, or 3 when `console.exe` is asked for 3; after the session ends, the harness keeps running, checks itself and exits with 0 |
| S4.3.7 | Prefix bootstrap and drive letters | `external/Paneport-wine`, `tests/runtime/` | Harness: a new prefix is created without a `wineboot` process, and `file_io.exe` passes on it |
| S4.3.8 | Bridge header and the host session API, with output capture | `src/native/include/paneport/`, `src/native/host/`, `src/Paneport.Interop/` | CTest: the headers compile as C17 and C++20, a fake fork receives the table, events arrive on the host event thread (C-0005 section 1), and captured output gives the same lines however it is chunked; conformance passes |
| S4.3.9 | Fork and exec trap | `tests/runtime/` | CTest: `posix_spawn` with the trap armed is reported with its caller; disarmed, nothing is reported |

**Verification.** All without recelilious's iPhone. This stage creates single-process mode in the harness, the trap, the session cases and the CTest cases.

- `runtime` job: `eng/mac/run-harness.sh --mode single`, now the default. Pass: every M4.2 case prints the same expected lines and exit codes as in multi-process mode; the trap never fires; the dispatcher check passes after every `pp_session_start`; `console.exe` passes 20 times in a row, each in a fresh harness process.
- Session cases. Pass: a second `pp_session_start` returns `PP_E_SESSION_EXISTS`; with the hook off, `pp_session_start` returns `PP_E_JIT_NOT_READY`; the exit-code and teardown cases pass as S4.3.6 states.
- `native` job: CTest under `asan-ubsan` and `tsan` for the session state machine, event delivery and output capture; the header test and interface conformance pass (C-0005 section 5).
- `checks` job: REUSE, gitleaks, the personal-data check and lychee pass.

**Done when.** The deliverables exist, the verification passes in CI on the last commit, the design document is written, the definition of done in C-0012 section 1 holds, and recelilious has merged the branch.

**Risks and fallbacks.**

- Single-process Wine is the largest piece of work (plan section 9). Two iOS projects show it works, but no source documents how (wine_on_ios.md KQ4). The design comes from Wine's own source; of other products only public documentation is read, and none of their code is copied, translated or rewritten (C-0001 section 6).
- Process-wide state in ntdll and win32u (wine_on_ios.md KQ4) is fine with one process; the design document lists it for M8.1.
- If a console program still needs a helper, the fallback is in-process replacement code, never a second process.
- An attached debugger can deadlock Wine's exception handling (ios_platform_constraints.md section 3); whether lldb on the harness needs signals passed through is to be confirmed in this stage.
- M3.1 runs in parallel and may add the pool's regions to the bridge header; the stage that merges second rebases, and the header stays one file.
- If M1.2's log line format cannot mark guest output, a member is appended (C-0005 section 1). If the trap cannot intercept calls on the runner, the fork's calls go through wrappers that a test build replaces.

**Hands over to.**

- M4.4: the single-process runtime, the bridge, the session API, the prefix bootstrap, the trap and the dispatcher check.
- M8.1: one process grows to many; the trap and the inventory of process-wide state.
- M6.5: the session configuration, the launch and the drive letters (the L6 brief).
- M7.3: the address-space plan.
- M10.1: the dispatcher check, which it extends if it exists by then (the L10 brief).

**Notes from earlier stages.**

- M2.2 ([L2 brief](L2-phase-0-gates.md), session log of 2026-11-17): the bridge offers `pp_signals_set_guest_handler`, `pp_signals_mark_thread`, `pp_signals_unmark_thread`, `pp_signals_add_reservation` and `pp_signals_remove_reservation` of `src/native/host/signals/signals.h` unchanged; they follow C-0005 section 1. Wine's handler runs in signal context, must return, never calls the registration functions, and leaves the context unchanged when it declines; a declined fault ends the app with a record of the guest or translator role, and so does a fault inside the handler on a marked thread. Wine's own alternate stacks are kept. The Mach helpers are in `signals/thread_control.h`, and test builds run `pp_signals_check_installed` after `pp_session_start` ([signals.md](../signals.md) sections 6 to 8 and 12).
- M2.2, the Mach helpers of `signals/thread_control.h`: a state that `pp_thread_control_set_state` writes applies as written only to a thread stopped in user code. A thread suspended in a system call or a Mach trap, the usual state of a waiting guest thread, first finishes or restarts the call, and the kernel then rewrites x0 and x1, the carry flag, or pc, which a restart moves back one instruction. The wineserver therefore aborts the wait first (`thread_abort_safely`), reads the state again, and only then writes it. The helpers' error paths call `pp_error_set`, whose `_Thread_local` buffer Darwin allocates on a thread's first use and which formats with `vsnprintf`: a thread that holds another one suspended inside `malloc` can deadlock there, so M4.3 keeps such calls out of that window ([signals.md](../signals.md) section 8).
- M2.2 ([L2 brief](L2-phase-0-gates.md), session log of 2026-11-17, fix check): never send SIGSEGV, SIGBUS or SIGILL to a guest thread, not even to interrupt it. Darwin on arm64 gives a sent one a fault code and the address of the thread's last fault, so the dispatcher routes it as a fault at that address, and Wine's handler would act on a fault that did not happen ([signals.md](../signals.md) section 3).
- M4.2 (session log of 2026-11-15): `paneport_harness` is part of the native CMake project, built by the preset `macos-harness`, so single mode can link the native host there; it runs one case per process and has only multi mode, and refuses `--mode single` with a message that names this stage (runtime-macos-harness.md section 5).
- M4.2 (session log of 2026-11-15): the harness copies each program into the prefix and starts it as `C:\paneport-tests\<program>`, so no case needs a drive that maps the host's root (S4.3.7). In multi mode, `eng/mac/run-harness.sh` makes a template prefix with `wineboot`, then starts a persistent wineserver for each case outside the case's process group and ends it afterwards; single mode replaces both (runtime-macos-harness.md section 6).
- M4.2 (fix round of 2026-11-22): in single mode the harness is the process's main executable, so it must be linked with `-platform_version macos 12.0 12.0`, as Wine's loader is, for macOS to keep x18, which holds the TEB; otherwise the TEB has to be found without x18, which M4.2 found no way to do for PE code (runtime-macos-harness.md sections 2.1 and 9).
- M4.2 (fix round of 2026-11-22): the runner, a virtual M1, keeps `MAP_JIT` memory writable and executable for every thread, so the `runtime` job cannot catch a missing write scope in FEX through the hardware. Only FEX's handler for misaligned accesses has a check that stands in for it: a depth of its write scope, which the `threads` case fails on when the scope is missing (FEX `379b052`, `bddc603` and `aa8f7a6`). This stage verifies on the same runner, so a missing scope anywhere else still passes here; the first run that enforces the protection is the device check of L4's acceptance, or a run on a Mac with Apple silicon (runtime-macos-harness.md section 3.1).
- M4.2 (fix round 2 of 2026-11-22): from this stage on, thread control uses Mach calls and the in-process wineserver sends no SIGUSR1 (C-0005 section 4), so `usr1_handler`'s rebuilding of the syscall frame belongs to M4.2's multi-process mode. The Mach-based context code meets threads inside Wine's syscall dispatchers too, before they switch to the kernel stack, and must read and set their state there. Wine 11.20's prologues, which the fork restored in `51a6336`, keep it readable at every instruction: sp stays the user stack pointer, x8 and x9 hold the syscall number and the return address and x30 the stub's return, and nothing is called. A change to the prologues must keep that, and the check of threads.exe that suspends a thread in a syscall loop shows a break on macOS (runtime-macos-harness.md sections 2.1 and 4).
- M4.2 (fix round 2 of 2026-11-22): a race in Wine's ARM64EC suspension is open. In run [45049881895](https://github.com/recelilious/Paneport/actions/runs/45049881895), with Wine `51a6336`, FEX `aa8f7a6` and `FEX_MULTIBLOCK=0`, the check of a thread suspended in a syscall loop, which then set the context that it had read back with `SetThreadContext`, crashed in 1 of the 10 runs of `threads_multiblock_off`: the thread resumed at its x86-64 RIP, `0x140007D21` in threads.exe, as its native PC ("Unhandled page fault on execute access to 0000000140007D21"), after the same check had passed 20 of 20 runs in the job's diagnosis step. `context_x64_to_arm` keeps Lr, Sp and Pc, so a round trip of the thread's own context cannot do that; M4.2's reading is a race on the doorbell path of the suspension, while the thread enters or leaves simulation, in which the x86-64 context is applied as the native one. M4.2's check reads the context without setting it, and passed 70 of 70 runs that way in run [45061785316](https://github.com/recelilious/Paneport/actions/runs/45061785316). This stage's thread control by Mach calls reads and sets the contexts of ARM64EC threads, so it settles the race, and the check can then set the context again (runtime-macos-harness.md sections 4 and 11). M4.3 found that it does not settle it by itself (single-process-wine.md sections 7 and 13).
- M3.1 (session log of 2026-11-23): `paneport/jit.h` adds the first status code of a later group, `PP_E_JIT_STATE` (-10), and the first event kind, `PP_EVENT_JIT_STATE_CHANGED` (1), and raises `PP_ABI_VERSION_MINOR` and `HostAbi.Minor` to 3. The session group's `PP_E_JIT_NOT_READY` and `PP_E_SESSION_EXISTS` and its event kinds go beside them; whichever of M3.1 and M4.3 merges second renumbers its own. `pp_jit_is_ready` in `src/native/host/jit/jit_provider.h` is the precondition of `pp_session_start` ([jit.md](../jit.md) section 8).
- M4.5 (session log of 2026-11-23): the case `shared_data` reads the version fields of the shared user data at its fixed address and compares them with `RtlGetVersion`. Wine fills `NtMajorVersion`, `NtMinorVersion`, `NtBuildNumber`, `NtProductType`, `ProductTypeIsValid`, `SuiteMask` and `NtSystemRoot` only in wineboot's `create_user_shared_data` (`programs/wineboot/wineboot.c`), and it does so at every session start, not only when it makes a prefix: each wineserver maps a fresh page (`server/mapping.c`), and for the first process of a session ntdll's `run_wineboot` (`dlls/ntdll/unix/env.c`) starts `wineboot --init`, whose every run calls `create_user_shared_data`. `run_wineboot` also calls `virtual_init_user_shared_data` (`dlls/ntdll/unix/virtual.c`), which sets `TickCountMultiplier`, which the case needs, `SystemCall` and the processor fields. So single mode, which starts no `wineboot` process, must fill those fields at every session start, as `wineboot --init` does, whichever way the prefix is made, and keep the call of `virtual_init_user_shared_data`, or the case fails there, as programs that read them would. FEX's redirection of the page's reads takes the access violations of generated code through Wine's exception dispatch to FEX's `ResetToConsistentState`, as FEX's other faults go, so single mode keeps that path (runtime-macos-harness.md section 3.1).

**Session log.**

- **2026-11-23 (UTC), first session.** Branch `feat/m4-3-single-process-wine`, draft pull request [#39](https://github.com/recelilious/Paneport/pull/39). M4.2 and M2.2, the stage's dependencies, are Done.
  - **Decisions.** recelilious allowed, on 2026-11-23, checkouts of the Wine fork at `51a6336` (depth 1) and of the FEX fork at `aa8f7a6`, both without submodules, as source only, deleted when the stage's fork work ends. They are in the session's scratchpad.
  - **Done.**
    - S4.3.8, host side.
      - `paneport/wine_bridge.h` holds the bridge table: logging, a host thread for the wineserver, thread marks, reservations, the guest fault handler, and process reports. The guest fault types moved there from `signals.h`.
      - `paneport/session.h` holds the session and process groups, three status codes and three event kinds. `pp_log_line_t` gains its source and process. These make interface version 1.3.
      - `session.c`, the guest output reader and the JIT stand-in of the test builds.
      - Ordering: a program's lines reach the log callback before its exit event, and the session's end comes after that.
      - The Interop bindings and conformance entries.
      - CTest runs the session against a fake fork (`fake_wine_fork.c`, 15 cases) and the output splitter alone (4 cases).
    - The Wine fork's `paneport/M4.3` adds the entry header `include/wine/paneport.h` (`96ef4b8`). `eng/fetch-wine-header.sh` fetches it for the `native`, `ios` and `runtime` jobs.
  - **Found.** Wine's source, read for the design:
    - The server's process-wide side effects and exits, and the fixes for each.
    - `__wine_main`'s steps, and the hook for an already-connected socket (`WINESERVERSOCKET`).
    - A console program started with pipes gets no conhost.
    - `GetLogicalDrives` lists `\??\X:` symlinks that only mountmgr creates.
    - `run_wineboot` starts `wineboot.exe` for every parentless process.
    - The likely cause of the race in the M4.2 notes: FEX's `ExitFunctionEC` keeps a value in x23 while neither `InSimulation` nor `InSyscallCallback` is set. A suspension there takes the plain signal path, and the x86-64 context round trip zeroes x23. That makes the callee run natively and return natively to its x86-64 return address.
    - The session's notes folder keeps the facts with their file and line references for the next sessions.
  - **Verification.** On the workstation:
    - The personal-data and license checks pass.
    - Paneport.Interop and its tests build with no warning, and `dotnet format` passes.
    - clang-format 22 is applied.
    - WSL's clang 22 compiles every new C file with `-fsyntax-only` and the project's warnings as errors.
    - CI on #39 was still running when this entry was written; the pull request records its result.
  - **Left.**
    - S4.3.1: the design document. The decisions so far are the template prefix with an in-process boot step for the drive letters, the shared user data and the volatile keys; the wineserver as a library on a host thread; Mach thread control by in-process delivery of Wine's handlers; and the FEX fix of the x23 race.
    - The fork's single-process changes, S4.3.2 to S4.3.7.
    - S4.3.9: the trap.
    - The harness's single mode, as a child per run.
    - The brief's verification.
  - **For later sessions.**
    - The fork's build will need `src/native/include` on its include path. `eng/mac/build-wine.sh` then records the bridge header's hash, so that the cache key of the `runtime` job follows the header.
    - The `macos-harness` preset needs `PANEPORT_TEST_BUILD` for single mode.
    - Each move of the Wine pointer builds Wine cold in the `runtime` job, so fork changes are best batched.
- **2026-11-23 (UTC), second session.**
  - **Done.**
    - The native job's failures on the first session's head: a launch whose process started and ended before `pp_process_launch` looked counted as a failed start, and clang-tidy 23 found 29 points in the new host code and tests (`5977062`). The bridge's `start_thread` gives its threads 8 MiB stacks, because the wineserver runs on one, which upstream runs on a process's main thread (`adab7de`).
    - S4.3.2 to S4.3.7 in the Wine fork, on `paneport/M4.3` at `d7044ab`: the server library's entry points (`8fb790b`), ntdll's single-process mode with the process's start, the boot step and thread control (`c34c925`), the wineserver as a thread (`05a1612`), and the umask, read once before the server's thread starts (`d7044ab`). The FEX fork's new branch `paneport/M4.3` at `cb6781e`, now `ab5a40b` after its rebase onto M4.5, keeps `ExitFunctionEC`'s entry thunk offset in x5 instead of x23, which may remove the likely cause of the race in the notes of M4.2.
    - Both pointers moved (`b140765`). `eng/mac/build-wine.sh` passes the bridge header's folder to Wine's compiler, records the header's SHA-256, refuses a repository path with spaces, and checks that `bin/wineserver.so` exports the server's five entry points.
    - threads.exe's check of the syscall loop sets the context back again (`481f18f`).
    - The harness's single mode, the fork and exec trap (S4.3.9) and the session cases, by a subagent (`7c720c7`); the third session reviewed it.
  - **Verification.** CI built the fork cold on macOS, the first build of its Apple-only code, on the commit of threads.exe's check, now `481f18f` (run 45182938197), and multi mode passed every case there and on the harness's commit, now `7c720c7` (run 45183281260), `threads_multiblock_off` with the context set back. The harness's commit failed the `native` job, on the trap's caller and seven findings of clang-tidy 23, which the third session fixed.
  - **Left.** The review of the harness's work, single mode in CI, the design document and the documentation updates, and the rebase.
- **2026-11-24 (UTC), third session.**
  - **Done.**
    - The review of the harness's work, line by line, and the native job's two failures in it (`bd8962a`): the trap named itself as `execl`'s caller, because the replacements of the forms of exec that take their arguments one by one held a 1024-entry array, so their prologue called the stack probe, whose call overwrote the return address before the trap read it; a helper that is never inlined holds the array now. And seven findings of clang-tidy 23.
    - CI runs the cases and the planted cases in single mode, and prints the end of a failed case's error output and output into the job's log (`7197a3d`).
    - The Wine fork's fixes for what single mode's runs found, on `paneport/M4.3` at `45216b4`: a program not at its base runs relocated, and any other failure to load it ends the process instead of falling back to `start.exe` (`6f8ad14`); a fatal error ends the app through the dispatcher (`2659a71`); the boot step writes the volatile keys of `HKLM\Hardware\Description\System` (`c5bd94e`) and makes their missing parents one at a time (`6e36f4a`); and `perform_relocations` changes a section's whole span up to its section alignment and restores only the protections that it changed (`45216b4`). The pointer moved three times: `68ff0c1` for `6f8ad14`, `2659a71` and `c5bd94e`, `bde5e1b` for `6e36f4a`, and `cad1daa` for `45216b4`.
    - S4.3.1: [single-process-wine.md](../single-process-wine.md) (`894847a`, `4038479`, `117e2a8` and `1ed8a48`); signals.md section 12 on how thread control uses Mach (`21a3434`); runtime-macos-harness.md sections 5 to 7, 9 and 11; native-host.md; and the READMEs of `include/paneport`, `host` and `tests/native`.
    - The rebases onto `main` after #42, after #40 (M3.1) and after #43 (S3.1.6). The session's codes and events follow M3.1's (`029a79d`): `PP_E_JIT_NOT_READY` (-11), `PP_E_SESSION_EXISTS` (-12), `PP_E_NO_SESSION` (-13), the event kinds 2 to 4, and interface version 1.4. The session's start reads M3.1's `pp_jit_is_ready`, and the test hook only adds to it.
    - The checkouts of the forks that recelilious allowed on 2026-11-23 are deleted, since this stage's fork work is finished.
  - **Found.**
    - In the first run of single mode, run [45418731618](https://github.com/recelilious/Paneport/actions/runs/45418731618), every x86-64 program ended before its first line with `0xC000001D`: FEX's ARM64EC module found no `CentralProcessor\0` key, a volatile key that `wineboot` writes and the template cannot hold. A program not at its base fell back to `start.exe`, whose `CreateProcess` forked, which the trap refused and named. The wineserver creates only the last level of a key's path.
    - The fault before a program's first line that #40 met once in multi mode is a fault of relocated programs: on 16 KiB host pages, `perform_relocations` asked for a host page that would be writable and executable, macOS refused, and the restore applied a stale `PAGE_NOACCESS` to the code section. Single mode met it often, since the harness's own mappings may hold the programs' base. `main`'s multi mode keeps it until this branch merges; a rerun of the job is the workaround (runtime-macos-harness.md section 11).
    - Thread control by Mach calls does not settle M4.2's race by itself; the FEX fork's `cb6781e`, now `ab5a40b`, may remove its likely cause, and the check that sets the context back passes in both modes, though too few times to show that the cause is gone ([single-process-wine.md](../single-process-wine.md) section 13).
  - **Verification.** Run [45453104970](https://github.com/recelilious/Paneport/actions/runs/45453104970) on `2005b89`, now `cad1daa`, with Wine `45216b4` built cold and FEX `cb6781e`, now `ab5a40b`: all six jobs passed, and in single mode all 14 cases passed, `console_repeated` with 20 runs in fresh harness processes, with no refused call; the planted cases failed with exactly their two lines. The pull request records CI on the branch's last commit.
  - **Left.** The merge. If [#38](https://github.com/recelilious/Paneport/pull/38) (M4.5) merges first, the FEX fork's `paneport/M4.3` is rebased onto its `paneport/integration` and the pointer moves ([forks.md](../forks.md) section 4.2).
  - **For later sessions.** Notes left in the sections of M4.4, of M6.5 in the [L6 brief](L6-2d-game.md) and of M8.1 in the [L8 brief](L8-dock-alpha.md).
- **2026-11-25 (UTC), fix round 1 of #39.** The independent review of `eb8b86e`, now `1ed8a48` (workflow `wf_004fba9f-086`), found seven medium defects, R39HD-1, R39HD-5, R39RD-1, R39FD-1, R39FD-2, R39FD-3 and R39FD-4, and the rest low. The coordinator decided to fix all of them.
  - **Done.**
    - The rebases. [#38](https://github.com/recelilious/Paneport/pull/38) (M4.5) merged first, so the FEX fork's `paneport/M4.3` was rebased onto `paneport/integration` `a73652b` as `ab5a40b`. Its old tip `cb6781e` is tagged `paneport/archive/M4.3-aa8f7a6`, and its message now gives the iOS reason and says that the change may remove the race's likely cause. This branch was rebased onto `main` `4ad40c8`, the 15 commits without a `Stage: M4.3` line gained one (plan section 3.4), and `b140765` moves the FEX pointer to `ab5a40b`.
    - The Wine fork's `paneport/M4.3`, `af8ea28` to `7911818` (pointer `cf6a084`):
      - the start folder counted in WCHARs (R39FD-2);
      - the query of a process as the fifth entry point, which keeps C-0005 section 3 as it is (R39HD-5);
      - the launch's descriptors closed when its thread cannot start, and that thread created detached (R39HD-6, R39HV-2);
      - every `exit` call that single mode reaches replaced by `paneport_fatal`, so S4.3.6 stays Done without a deferral (R39FD-4);
      - the server's fatal errors written to standard error first (R39FD-7);
      - corrected comments and wineboot.c's copyright lines (R39FD-10, R39FD-13, R39FV-2). The last commit's message also gives the iOS reasons of `d7044ab`, `c5bd94e`, `6e36f4a` and `45216b4`.
    - The host, `79e99eb` to `bc980a5` and `900a88f`:
      - each event delivered after the lines posted before it only, with a bounded wait for a held slot (R39HD-1, R39HD-2). The queue's tail is read when the event is posted, not after its pop, since the tail read at the pop still let a flood refuse events;
      - `pp_process_get_state` asks the fork's query (R39HD-5);
      - the stop's wait for the output reader bounded by a wake pipe (R39HD-6);
      - the session checked again before a launch calls the fork (R39HD-3);
      - the session ended with `PP_E_SYSTEM` when the check after a launch fails (R39HD-4);
      - NUL bytes of a program's output replaced with U+FFFD (R39HD-7);
      - `pp_shutdown` refused with `PP_E_BUSY` during a session (R39HV-1);
      - the session's codes documented (R39HD-8);
      - the fork's entry header included as a system header (R39RV-1);
      - the session bindings called without a session (R39HD-9);
      - a case for each surviving mutant that a case can catch;
      - the output reader's non-blocking flag combined from unsigned values, which clang-tidy 23 asked for (`900a88f`).
    - The harness and CI, `6ec9cc5` to `d0161ac`:
      - `bridge_sha256` checked on every run before Wine's cache restore (R39RD-1);
      - the whole exit code compared in single mode (R39RD-5);
      - the result file's `trap_count` rules (R39RD-4, R39RV-2);
      - a prefix made only from a template folder (R39RD-6);
      - armed cases for the trap's five unpinned refusals (R39RD-3);
      - cases for the surviving mutants;
      - the documents of the harness and of the checks (R39RD-2, R39RD-7).
    - The documents (`0a62bf7` and `fe16f90`): [single-process-wine.md](../single-process-wine.md) for the fork's changes, the launch check, the stop and `pp_shutdown`, the current folder, the priorities and the sources; the commit IDs after the rebase; the three pointer moves of the third session (R39FD-6); the M4.4 and M8.1 notes; and [forks.md](../forks.md)'s row for the archive tag of a stage branch.
  - **Found.** Every `exit` call that single mode reaches could take `paneport_fatal`, because the debug channels read `WINEDEBUG` lazily, after the session's start has set the bridge. Not caught by any case: the bridge's `start_thread` refusing a stopping session, which today's fork never reaches, the 120 s launch timeout, and, in the harness, fts errors that only an allocation failure gives, `O_EXCL` on a name that the copy just made, and the copy's fallback from cloning, which APFS never takes on the runner.
  - **Verification.** Run [45556411980](https://github.com/recelilious/Paneport/actions/runs/45556411980) on `f11badd`, now `cf6a084`, with Wine `7911818` built cold and FEX `ab5a40b`: every job that ran passed, and in single mode all 15 cases passed, M4.5's `shared_data` among them; its `ios` job gave way to a newer push. The pull request records CI on the branch's last commit.
  - **Left.** The coordinator's fix check and the merge. After the merge the coordinator fast-forwards both forks' `paneport/integration`, Wine to `7911818` and FEX to `ab5a40b`, and deletes both `paneport/M4.3` branches ([forks.md](../forks.md) section 4.2).
- **2026-11-26 (UTC), fix round 2 of #39.** The coordinator's fix check of round 1 (workflow `wf_23f7ad0e-98b`, on `4216893`, now `900a88f`) found every fix holding or holding partly, and sixteen new lows: R39CH-1 to R39CH-5, R39CHV-1, R39CHV-2, R39CR-1, R39CR-2, R39CRV-1, R39CF-1 to R39CF-4, R39CFV-1 and R39CFV-2, with four open questions. The coordinator decided to fix all of them and to answer the questions.
  - **Done.**
    - The rebase onto `main` `53c36ae` (#45, #46 with C-0011 1.4, and #47), which met no conflict and keeps #47's step of the FEX fork's unit tests and #45's notes. `481f18f`, which was `f1dd106`, now hedges the x23 cause, and `c1c0445`, which was `e0ffeb9`, names the launch race without a commit ID. The documents cite the new IDs (`ce17173`).
    - The host, `8ba5998` to `734a259`:
      - the launch check in the bridge's `process_started`, which records the session's failure before the start is reported, so that a program that ends at once still fails the session (R39CH-1);
      - a launch that the fork refuses gives its process exit code 1 even when the fork reported an end of its own during the call, since the exit event waits while the launch runs (the check's question 2);
      - `pp_shutdown` collects a session that ended by itself, as `pp_session_stop` does (question 3);
      - the woken reader's limit of 64 KiB per stream made exact (R39CHV-1);
      - a test hook for the launch's wait for the start, and cases for `start_thread` during a stop, the launch's timeout, an event after a line (R39CHV-2), the exact limit and the refused launch;
      - the order of lines and events past the line wait, in session.h, event_thread.h, event_thread.c and native-host.md (R39CH-2, question 4), the race named in words (R39CH-3), two checks that could not fail removed (R39CH-4), and `NativeHost.Shutdown`'s busy refusal (R39CH-5).
    - The harness and CI, `e19f945` to `51fa54c`:
      - every copy case of `test_prefix` also runs through `pp_prefix_copy_without_clones`, so the runner tests the copy of a file's data;
      - `copy_names_what_it_cannot_read` (R39CRV-1);
      - `test_single_parent`, which runs `main.c` against a fake of the child role and pins the comparison of the whole exit code end to end;
      - `run-harness.sh` fails when the template keeps `z:` or lacks `disable` after the scrub;
      - repository-checks.md's bridge check (R39CR-1), the workflows README (R39CR-2), and the include path that `bridge_sha256` covers.
    - The check's questions 1 and 2, by reading the Wine fork at `7911818`. No thread ends inside a call of the bridge's `log`, since the fork calls it only where thread control cannot reach the caller. On the fork's failed `pthread_create`, the server reports the process's end itself, with exit code 1 on macOS. No fork commit was needed: Wine stays at `7911818` and FEX at `ab5a40b`.
    - The planted run of the bridge check, from the scratch draft pull request [#48](https://github.com/recelilious/Paneport/pull/48), closed without merging and its branch deleted: run [45788528217](https://github.com/recelilious/Paneport/actions/runs/45788528217) failed in the step that computes the cache keys, before any restore (repository-checks.md section 9).
    - The documents (`05d826d` and this entry's commit): [single-process-wine.md](../single-process-wine.md)'s exit calls (R39CF-4), sources (R39CFV-1), case times, bridge's log, launch check, reports, refused launch, `pp_shutdown` and reader's limit; the race's new crash in runtime-macos-harness.md section 11; the counts of native-host.md; and this log (R39CF-2).
  - **Found.**
    - The check of the syscall loop, which set the context back, crashed with a signature of its own. In run [45787039425](https://github.com/recelilious/Paneport/actions/runs/45787039425) on `ce17173`, whose code is that of the runs that passed before it, run 2 of 5 of `threads_multiblock_off` ended the harness child with SIGILL, with no report from Wine and no refused fork. That is one crash in the 57 runs of the case in single mode with the FEX change, up to the run on `6a3f3ab`, since the crashed job stopped the case at its second run. Its cause may be M4.2's race or single mode's own thread control, so the FEX change did not remove every cause of a crash of the set-back (runtime-macos-harness.md section 11).
    - Not caught by any case:
      - fts errors that only an allocation failure gives, and a failing `close`, which need fault injection;
      - `O_EXCL` and `O_NOFOLLOW` on a name that the copy just made;
      - the default waits of 120 s and 30 s, which the cases shorten through their hooks;
      - the fork's order of its signal setup and its report of the start, which only the fork holds.
  - **Verification.** The pull request records CI on the branch's last commit. The harness's new cases first passed on macOS in run [45794203211](https://github.com/recelilious/Paneport/actions/runs/45794203211) on `51fa54c`, whose `checks` job failed only in lychee, on patchew.org's 502 and a timeout of gnu.org.
  - **Left.** The coordinator's check of round 2 and the merge, then the fast-forwards of both forks' `paneport/integration`, Wine to `7911818` and FEX to `ab5a40b`, and the deletion of both `paneport/M4.3` branches ([forks.md](../forks.md) section 4.2). A note for M4.4 on the crash of the set-back.
- **2026-11-26 (UTC), fix round 3 of #39.** The coordinator's fix check of round 2 (workflow `wf_058e1354-289`, on `6a3f3ab`) found most fixes holding, no medium or high finding, and twelve new lows: R39C2H-1 to R39C2H-3, R39C2HV-1, R39C2HV-2, R39C2R-1, R39C2R-2, R39C2F-1 to R39C2F-4 and R39C2FV-1, several of them one defect seen from two parts. The coordinator decided to fix all of them, and that threads.exe's check reads the context only again. `main` moved to `a0ea186` with contracts only, so this branch was not rebased.
  - **Done.**
    - threads.exe's check of the syscall loop reads the context only again, as on `main`, and its comment and the programs' README say why (`d3226da`). Single mode prints M4.2's lines again.
    - The host:
      - `pp_session_stop` also waits, within its bounded wait, for a launch that is still inside the fork, whose hold of the process-exited event round 2 added, and `pp_shutdown` answers `PP_E_BUSY` until the launch returns, so that both events still arrive (R39C2H-2, `3f69ac5`);
      - a start that the fork reports after the launch's wait, and that fails the launch check, has the report itself log the error, naming the signal, and ask the fork to terminate the process with exit code 1. The report blocks SIGUSR2 while it holds the session's mutex, posts and asks (R39C2HV-1, `73b3ce0`, and two findings of clang-tidy in `eb8f584`);
      - the fake fork's modes `launch_hold_reported` and `late_sigsegv`, the cases `shutdown_refused_while_a_launch_runs`, `stop_waits_for_a_launch_in_the_runtime` and `late_start_check_ends_the_process`, and a check in both launch-check cases that the report logs no error of its own while a launch waits;
      - the host's documents (`0829452` and this entry's commit): the example of the 100 ms exception (R39C2HV-2), and the stop's wait, `pp_shutdown`'s refusal and the late start in native-host.md, signals.md, the READMEs and `NativeHost.Shutdown`'s documentation.
    - The documents (`9035350` and this entry's commit):
      - the reasons of "The bridge's log" in [single-process-wine.md](../single-process-wine.md) section 7 (R39C2H-1, R39C2F-2);
      - the time range in runtime-macos-harness.md section 9 (R39C2R-2, R39C2F-3);
      - the record of the set-back's crash: one crash in 57 runs, its own signature, its uncertain cause, the check that reads only, and M4.2's two notes amended (R39C2H-3, R39C2R-1, R39C2F-1, R39C2FV-1);
      - the note for M4.4 moved from round 2's entry into M4.4's section (R39C2F-4).
  - **Found.**
    - The report of a process's start runs on the process's first thread once the server knows it. Before this round it held the session's mutex and posted its event with SIGUSR2 unblocked, so a stop's termination that came at that moment could have ended the thread with the mutex held or inside the event's push. The SIGUSR2 block that R39C2HV-1's termination needs closes that too.
    - Not caught by any case:
      - the SIGUSR2 block in the report, which needs the fork's thread control and an interruption that lands inside the report;
      - the report's error line when the fork refuses the termination, since the fake refuses only a process that is not running and the report ends only a running one.
  - **Verification.** Local stand-in runs in WSL of the host's three programs, under ASan with UBSan and under TSan: 35 of the 36 session cases, without the one that needs the macOS backend, 13 of the event thread and 7 of the output, on the final code and on `3f69ac5` alone. Each of the round's six mutants fails its case. The pull request records CI on the branch's last commit.
  - **Left.** The coordinator's check of round 3 and the merge, then the fast-forwards of both forks' `paneport/integration`, Wine to `7911818` and FEX to `ab5a40b`, and the deletion of both `paneport/M4.3` branches ([forks.md](../forks.md) section 4.2). M4.4 takes up the set-back together with the race.

## M4.4 Runtime on iOS

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L4 |
| Depends on | M4.3, M3.1, M1.3 |
| Decisions needed | None from plan section 4.2. The packaging of Wine's Unix libraries is decided in the design document. The bundle location of the template prefix and of the test flavor's test programs needs a C-0009 change, which this stage proposes. D2 decides whether the app has extended virtual addressing, which sets the runtime's address space. |
| Size | XL |
| Branch | `feat/m4-4-runtime-ios` |
| Design documents | `docs/design/runtime-ios.md` |

**Goal.** Cross-build the single-process runtime for arm64 iOS, package it as C-0009 section 4 lays out, hand it the JIT pool that M3.1 authorizes, and ship a prefix it can start from, so that the device test flavor (M1.3) can run `console.exe`. L4 shows it to recelilious.

**Scope.**

In:

- Cross-builds for arm64 iOS (S4.4.1): Wine's Unix side, FEX and the native host, by M4.2's build scripts extended for iOS, in the `ios` job (C-0009 section 3, C-0011 section 4). Whether the PE modules built for macOS can be reused unchanged is to be confirmed in this stage.
- Packaging (S4.4.2). Wine's Unix libraries become dynamic frameworks in `Frameworks/`, signed with the app's identity (C-0009 section 4), one per module or one merged, as the design document decides; iOS loads only code bundled in the app, wrapped in frameworks (wine_on_ios.md KQ1 and KQ7). The loader finds them in `Frameworks/` and the PE modules in `wine/aarch64-windows/` and `wine/arm64ec-windows/`. Modules that need macOS-only frameworks, such as `winemac.drv` with AppKit (wine_on_ios.md KQ3), are left out and listed.
- The pool hand-off (S4.4.3). The Wine fork obtains M3.1's pool registry through a bridge member and passes it to FEX (C-0005 section 3). FEX allocates executable memory only there, writes through the writable alias, runs from the execute-only view and refuses any other executable allocation (C-0006 section 3, steps 4 and 7). How FEX's code emitter handles a write address that differs from the execute address is to be confirmed in this stage. On the harness, M3.1's macOS backend with a simulated broker replaces M4.3's hook, so the hand-off runs in CI.
- PE code pages from the pool (S4.4.4). Code the app maps itself does not execute outside the regions the debugger prepared (C-0006 section 1), and the research infers that this holds for the PE modules Wine's loader maps, FEX's included (wine_on_ios.md KQ1 and KQ7). The loader therefore places the executable sections of PE images in the pool through the alias, to be confirmed in this stage, and their share of the pool is measured. If C-0005 section 3 or C-0006 section 3 must say so, the change is proposed on a contract branch first.
- Address-space, register and TLS constraints (S4.4.5). The research reports that iOS zeroes x18 on thread switches and that PE modules must not use implicit TLS (ios_platform_constraints.md section 3), both to be confirmed in this stage. Shared data and PE images follow M4.3's address-space plan with 16 KB alignment, and the reservations fit the smaller address map of installs without extended virtual addressing (x86_to_arm_translation.md KQ2).
- The template prefix (S4.4.6), built in CI on the macOS harness with M4.3's bootstrap for the same Wine revision (plan section 7.4), with a fixed generic user name and no host name or absolute host path. The app installs it on first launch into `Library/Application Support/Paneport/prefixes/`, excluded from backup (C-0004 section 4), through an installer in Paneport.Core whose file-system and backup-flag parts Paneport.iOS implements. A version marker detects a newer template; the design document says what is then replaced. C-0009 section 4 has no bundle location for the template or the test flavor's programs, so this stage proposes one on a `contract/<summary>` branch and waits for recelilious (C-0012 section 2).
- Guest console capture on iOS (S4.4.7): M4.3's capture reaches .NET over Paneport.Interop with bounded buffering and a line length limit, never through the process's own standard output, which .NET shares. The device test flavor bundles the x86-64 programs of `tests/win32/`.
- The bundle check and size report (S4.4.8): `tools/CheckBundle.cs`, a C# file-based tool with a `--self-test` mode, compares a built app with `eng/bundle-layout.json`: architectures and folders of frameworks and PE modules, nothing missing or misplaced, nothing that C-0009 section 4 excludes, test programs only in the device test flavor, and a clean template. It writes a size report per component to the job summary.
- `docs/design/runtime-ios.md`.

Out: display, input and audio (M5.1, M6.1, M6.2); DXMT (M5.2); 32-bit pieces (M7.3); the in-app console itself (S4.0.2).

**Read first.** C-0009 sections 3 and 4; C-0006 sections 1, 3, 4 and 7; C-0005 sections 1 to 4; C-0004 sections 1, 2 and 4; C-0003 sections 3, 6 and 8; C-0010 section 4; C-0011 sections 1 and 4; C-0012 sections 1 and 2. Research notes wine_on_ios.md (KQ1, KQ7 and KQ9), ios_platform_constraints.md (sections 1, 3, 4 and 5), x86_to_arm_translation.md (KQ2, KQ4 and KQ7) and process_and_memory_model.md (Q6). `docs/design/jit.md` (M3.1), `docs/design/single-process-wine.md`, `docs/design/runtime-macos-harness.md` and the design documents of M1.3.

**Deliverables.**

- The build scripts in `eng/mac/` extended for iOS, and the `ios` job building the runtime.
- Changes on `paneport/M4.4` in `external/Paneport-wine` and `external/Paneport-FEX`, and the moved pointers.
- `src/native/host/` and `src/native/include/paneport/wine_bridge.h`: the pool member and output delivery.
- `src/Paneport.Core/`: the prefix installer; `src/Paneport.iOS/`: its platform parts and the framework embedding; `tests/device/`: the bundled programs.
- `tools/CheckBundle.cs` and `eng/bundle-layout.json`.
- `tests/runtime/`: pool mode and template cases; `tests/native/` and `tests/Paneport.Core.Tests/`: the tests below.
- `docs/design/runtime-ios.md`, the C-0009 change, and a C-0005 or C-0006 change if S4.4.4 needs one.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S4.4.1 | iOS cross-build of Wine's Unix side, FEX and the host | `eng/mac/`, `external/Paneport-wine`, `external/Paneport-FEX` | The `ios` job builds them from a cold cache, and every Mach-O it produces is arm64 for iOS |
| S4.4.2 | Framework packaging and loader paths | `external/Paneport-wine`, `src/Paneport.iOS/` | `tools/CheckBundle.cs` passes on the built app; a harness case with folders laid out like the bundle and the iOS search order starts a session |
| S4.4.3 | FEX pool allocator hook and the bridge member | `external/Paneport-FEX`, `external/Paneport-wine`, `src/native/host/` | Harness pool mode: every case passes, and a request for executable memory outside the pool is refused |
| S4.4.4 | PE code pages from the pool | `external/Paneport-wine` | Harness pool mode: a test-build counter shows no executable page mapped outside the pool, and the pool share used by PE images is reported |
| S4.4.5 | Address-space, register and TLS constraints | `external/Paneport-wine`, `external/Paneport-FEX` | Review checklist of x18, implicit TLS and the reservations against the research; a harness case passes with the address map limited to the smaller size (how the harness limits it is to be confirmed in this stage) |
| S4.4.6 | Template prefix generation and install | `eng/mac/`, `src/Paneport.Core/`, `src/Paneport.iOS/` | xUnit: a first install, an existing install, an interrupted copy and a newer template each end in a complete prefix; harness: a session starts from a copy of the generated template |
| S4.4.7 | Guest console capture on iOS | `src/native/host/`, `src/Paneport.Interop/`, `tests/device/` | CTest: lines over the limit are split and marked, and a burst beyond the buffer reports how many lines were dropped |
| S4.4.8 | Bundle layout check and size report | `tools/CheckBundle.cs`, `eng/bundle-layout.json` | `--self-test` over generated fixtures: a clean bundle passes; a missing framework, a PE module in the wrong folder, a macOS Mach-O, a test program in the main app and a planted absolute path in the template each fail and name the file |

**Verification.** All without recelilious's iPhone; the device check is L4's acceptance. This stage creates `tools/CheckBundle.cs` and its self-test, pool mode in the harness, the template generation step, and the installer and capture tests.

- `ios` job: builds the runtime, the app and the device test flavor, and runs `dotnet run tools/CheckBundle.cs` on both. Pass: every expected framework and PE module is in place with the right architecture; the main app holds no test program; neither app holds anything C-0009 section 4 excludes; the template is present and clean; the size report is in the job summary.
- `dotnet` job: `tools/CheckBundle.cs --self-test` gives every result the S4.4.8 row states, and the installer tests pass.
- `runtime` job: `eng/mac/run-harness.sh --mode pool`. Pass: every case passes with M3.1's macOS provider supplying the pool, FEX allocating only from it and the loader placing PE code in it; the refusal case passes; the template step produces the template, and a session started from a copy of it runs `console.exe`.
- `native` job: CTest shows that the fork receives exactly the registry's regions, and the output limits hold. `checks` job: the personal-data check passes over `tests/` and the template fixtures.

**Done when.** The deliverables exist, the verification passes in CI on the last commit, the contract changes it needs are accepted, the design document is written, the definition of done in C-0012 section 1 holds, and recelilious has merged the branch. The pull request marks the device path "not yet verified on device" (C-0012 section 1 item 9); L4 verifies it.

**Risks and fallbacks.**

- If PE images and FEX's code cache do not fit the default pool together, the measured shares go to recelilious; the pool size changes only through C-0006 section 4.
- Many frameworks may slow the launch; one merged framework is the fallback, still dynamic and replaceable (C-0003 section 3).
- If x18 or implicit TLS breaks an assumption in Wine or FEX: M4.2 found that no Wine-side lookup of the TEB keeps PE code working once x18 is zeroed. PE code reads the TEB from x18 itself, macOS rewrites `TPIDR_EL0` at every context switch, and the request's global pointer races between threads, so the fork removed the request's `TPIDR_EL0` lookup in `908c58a` (runtime-macos-harness.md sections 2.1 and 9). x18 on iOS is therefore settled first, in S4.4.5, before anything relies on it. No patch from a GPL fork is used (x86_to_arm_translation.md KQ7).
- A free-account install may get too small an address map; D2 is the remedy.
- Loader path mistakes surface only on the device. The bundle check catches misplaced files; whether a non-gating iOS Simulator run is worth adding is to be confirmed in this stage.

**Hands over to.**

- L4: the runtime on the device, the template prefix and the console capture.
- M5.1: the iOS build, the packaging and the bridge for the display driver.
- M6.2 and M6.3: the runtime on iOS (the L6 brief).
- M7.3: the bundle check `tools/CheckBundle.cs` and the template prefix build, both extended by S7.3.6.
- L5: the pool hand-off and the PE code placement that the phase 1 gate checks.

**Notes from earlier stages.**

- M4.1 (session log of 2026-11-11): fork branches, pointer moves and the fast-forward of `paneport/integration` after a merge are in `docs/design/forks.md` section 4.2. FEX's `CLAUDE.md` and `AGENTS.md` are upstream's contribution policy, which this stage's work in the fork leaves untouched (forks.md section 4.3).
- S9.1.1 ([L9 brief](L9-first-release.md), M9.1 session log of 2026-11-19): every file that this stage adds to the bundle needs a rule in `eng/release/bundle-components.json`, or the `ios` job warns, and a rule for a new component needs its texts there, such as the fork's license files as `{ "repository": "external/..." }`, or the job fails; a new NuGet package of the app needs a row of `eng/license-map.json` and texts too. `licenses/` at the root of the bundle belongs to the notices generator (`docs/design/release-engineering.md` sections 1 and 5).
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-15): the head embeds frameworks with a `NativeReference` of kind `Framework` in `src/Paneport.iOS/AppHead.props`, and `eng/mac/sign-adhoc.sh` signs every framework and library in the app's `Frameworks/` before the app. `eng/mac/check-app.sh` expects exactly `increased-memory-limit` as the app's entitlements and checks the host framework by name; new bundle locations need their checks there (`docs/design/ios-app-head.md` section 11).
- M4.2 (session log of 2026-11-16): the register rows for the code of other projects that Wine's PE modules and FEX's module compile come to this stage, the first that ships them; `docs/design/runtime-macos-harness.md` section 10 lists that code with its licenses. Before the modules ship, show from link maps that no module holds FFmpeg's GPL file `libavutil/aarch64/crc.S`, or leave it out of the build; register FEX's Cephes, whose author's e-mailed permission of BSD terms recelilious accepted as its license on 2026-11-21 (decision A of the review of #22), before a module that carries it ships (C-0003 section 4); and propose the licenses and notices that C-0003 section 5 does not list yet.
- M4.2 (fix round of 2026-11-22): Wine places the shared user data at an address that macOS chooses and gives the PE side its address (runtime-macos-harness.md section 2.1), but x86-64 code that reads `KUSER_SHARED_DATA` at its fixed address, `0x7ffe0000`, as Go's Windows runtime does for its clocks, reads inside the loader's page zero, and FEX passes the fault to the guest, which usually ends the program. Wine's own x64 syscall thunks read it too: the ARM64X `ntdll.dll` exports each syscall to x86-64 callers through an `EXP+#Nt...` thunk of `include/wine/asm.h` (lines 271 to 282), which tests the byte at `0x7ffe0308` before its `syscall` instruction, so every x86-64 program that calls an ntdll syscall export directly, through its imports or `GetProcAddress`, faults; the thunk keeps its Windows form, which Chromium and other programs that inspect the stubs depend on. The plan is a redirection in the emulator of guest reads of that page to the real one, written from FEX's and Wine's own code, which fixes both cases (runtime-macos-harness.md section 11). The first stage that runs x86-64 programs other than those of `tests/win32` needs it, not only a game that reads the page itself, and an x86-64 check that calls an ntdll syscall export lands with it. M4.5 builds it, a stage of its own that recelilious decided on 2026-11-23. iOS apps keep a page zero too, so the redirection is needed on the device as well, and this stage's iOS build carries it once M4.5 is done.
- M4.2 (session log of 2026-11-16): the Wine fork's `map_jit_view` and `__wine_jit_write_protect` (`dlls/ntdll/unix/virtual.c`, `53cf7fa`) are compiled for every Apple aarch64 target, iOS included, and map FEX's code with `MAP_JIT` and switch it with `pthread_jit_write_protect_np`. On iOS that memory comes from the JIT pool of M3.1 instead, so this stage replaces the `mmap` there and checks how the pool switches between writing and running; FEX's write scopes call the same export (runtime-macos-harness.md sections 2.1 and 3.1).
- M4.2 (fix round of 2026-11-22): the runner keeps `MAP_JIT` memory writable and executable for every thread, so CI cannot catch a missing write scope in FEX through the hardware; only the handler for misaligned accesses checks a depth of its scope instead (FEX `379b052`, `bddc603` and `aa8f7a6`). This stage verifies on the same runner, so the first run that enforces the protection is the device check of L4's acceptance, or a run on a Mac with Apple silicon: read a fault on a write to FEX's code buffer there as a missing scope first, and keep the depth check whatever way the pool switches (runtime-macos-harness.md section 3.1).
- M3.1 (session logs of 2026-11-23 and 2026-11-24): the pool registry is `pp_jit_pool_copy` in `src/native/host/jit/jit_provider.h`: for each region, which is 128 MiB but for the last one, which takes the rest of the pool, `exec_address`, readable and executable, `write_address`, readable and writable, both with maxima lowered where the system allows it (best effort, logged otherwise; jit.md section 6), `size`, and the signal dispatcher's handles of both views, which stay registered. The bridge member declares a struct of its own, because `paneport/wine_bridge.h` includes no other Paneport header. On the harness, the macOS backend's simulated broker, whose regions are anonymous readable and executable memory and not `MAP_JIT` memory ([jit.md](../jit.md) section 2), reaches `ready` after `pp_jit_set_enabler_opened(1)` and `pp_jit_request_pool`, with the memory stub set ([jit.md](../jit.md) sections 2, 6 and 11). M3.1 is Done with the pull request of S3.1.6, [#43](https://github.com/recelilious/Paneport/pull/43), so this stage no longer waits for M3.1.
- M9.1 ([L9 brief](L9-first-release.md), session log of 2026-11-23): the `release` job of `.github/workflows/release.yml` builds the main app with the steps of the `ios` job, the Wine runtime of M4.4 included since 2026-12-03. A stage that puts into the bundle files that a build step makes, such as the libraries of a fork or the Dock host, adds that step to both jobs in the same change. Both jobs run the full package scan on what ships: no debug symbols, no path of the job's checkout, no file of a kind that C-0009 section 4 excludes, and a reviewed entry in `eng/release/scan-allowlist.json` for every other hit (`docs/design/release-engineering.md` section 9).
- M4.5 (session log of 2026-11-23): FEX redirects x86-64 guest reads of the shared user data at `0x7ffe0000` to where Wine maps it (FEX `01b877e`, `b2ad56d` and `72b7ac6`, runtime-macos-harness.md section 3.1). iOS apps keep a page zero too, so the iOS build needs the same path: the ARM64EC frontend reads the page's address from ntdll's `__wine_get_user_shared_data` at process start, the constant-address loads that go through `LoadSource_WithOpSize` read the copy as the JIT translates them, and other reads, among them `movhps` and `movlps` even at a constant address, fault and are emulated. Check on iOS that such a fault reaches FEX's `ResetToConsistentState` with its fault address, as on macOS, and run the `shared_data` case in pool mode; the JIT writes the copy's address into generated code as a constant. Native ARM64EC code that is given the fixed address still faults.
- M4.3 (session logs of 2026-11-24 and 2026-11-25): no path of single mode that the host reaches calls `exit`. The failures of a broken start that did, the shared user data's mappings, the ARM64EC code map and the help texts of `WINEDEBUG=help` and `WINEDLLOVERRIDES=help`, call `paneport_fatal` instead (the Wine fork's `8876264`), so they end the app with a crash record; the harness's trap does not intercept `exit`, so a new call would show only in review ([single-process-wine.md](../single-process-wine.md) section 8).
- M4.3 (session logs of 2026-11-24 and 2026-11-25): Wine sets state of the host's process, which this stage checks against the app's own use: the environment, which holds the session's variables and `WINEPREFIX`, the locale through `setlocale`, the descriptor limit, the umask, SIGPIPE ignored, the SIGUSR2 handler, unbuffered standard output and error, the current folder, which `NtQueryDirectoryFile` changes with `fchdir` during each listing of a folder and sets to `/` when it cannot change it back, and the scheduling policies of the guest's threads, which the server sets with `thread_policy_set` for a guest's priorities, realtime ones included ([single-process-wine.md](../single-process-wine.md) sections 4 and 11).
- M4.3 (session log of 2026-11-24): on 16 KiB host pages, ntdll's `perform_relocations` must change whole host pages, or the system refuses one that would be writable and executable and the restore loses the old protection; the Wine fork's `45216b4` changes each section's span up to its section alignment. A program or DLL that is not at its base takes that path on the device too (runtime-macos-harness.md section 11).
- M4.3 (session log of 2026-11-24): FEX's ARM64EC module ends every x86-64 process with `0xC000001D` before any x86-64 code runs when `HKLM\Hardware\Description\System\CentralProcessor\0` is missing. The boot step writes that volatile key at every start from ntdll's SMBIOS table, so a first run on the device that ends that way points at the table there ([single-process-wine.md](../single-process-wine.md) section 9).
- M4.3 (session log of 2026-11-26): threads.exe's check of a thread suspended in a syscall loop, when it also set the context that it had read back, crashed once in the 57 runs of the case in single mode with the FEX fork's change of `ExitFunctionEC` (run [45787039425](https://github.com/recelilious/Paneport/actions/runs/45787039425)): the harness child, which is the app, ended by SIGILL inside the check, with no report from Wine and no refused fork. Its cause may be M4.2's race in the suspension of ARM64EC threads or single mode's own thread control ([single-process-wine.md](../single-process-wine.md) sections 7 and 13); the case's crash record and logs in that run's artifact, unread, would tell which. Since fix round 3 of #39 the check reads the context only, and this stage takes up the set-back together with the race. A device run that sets the context back can meet the crash too, as an app crash with a crash record rather than as a guest exception (runtime-macos-harness.md section 11).

**Session log.**

- **2026-11-27 to 2026-12-01 (UTC), first session.** Branch `feat/m4-4-runtime-ios`, pull request [#53](https://github.com/recelilious/Paneport/pull/53). M4.1, M4.2, M4.3, M4.5, M3.1 and M1.3 are Done. The main loop ran on Claude Opus 5.5. It handed the design and the hardest fork work to Claude Fable 5.2 and the rest to Claude Sonnet 5.5. Each commit names the model that wrote it.
  - **Decisions.**
    - recelilious accepted C-0009 1.4 (the template's and test programs' bundle locations, [#54](https://github.com/recelilious/Paneport/pull/54)) on 2026-11-27.
    - On 2026-11-30 recelilious accepted three more contract changes: C-0006 1.2 with C-0005 1.2 (native code in the pool, [#56](https://github.com/recelilious/Paneport/pull/56)), C-0009 1.5 (Wine's bundle folders, [#57](https://github.com/recelilious/Paneport/pull/57)) and C-0003 1.11 (the licenses of the shipped PE modules, [#58](https://github.com/recelilious/Paneport/pull/58)). Under C-0003 1.11, the LGPL libraries inside the Wine fork are covered under section 3, and the University of California's advertising clauses are handled under its withdrawal of that clause.
    - recelilious allowed depth-1 clones of both forks on 2026-11-27, deleted when the fork work ends. On 2026-11-30 they also allowed the `runtime-logs` artifacts of runs 46001477328 and 45957395451, which were read and deleted.
    - D2 decides nothing for M4.4.
  - **Done.**
    - S4.4.5 first: iOS zeroes x18 on every return to user mode. So both forks read the TEB from TSD slot 6, the harness links with the current SDK, and `eng/mac/check-pe-modules.sh` fails a native PE module that uses x18 or implicit TLS. FFmpeg's GPL `crc.S` left the build.
    - S4.4.3: bridge version 2's `get_jit_pool`, Wine's pool allocator, FEX's writes through the alias, and `--mode pool`.
    - S4.4.4: native images in the pool. In every pool case no executable page lies outside it.
    - S4.4.5: a bounded address window and the early reservation of the EXE base.
    - S4.4.1 and S4.4.2: Wine's Unix side for iOS, `wine_<module>.framework`, the loader's folders, and the `ios` job.
    - S4.4.6: the installer, and the template made in CI and shipped at 25.73 MiB, with the PE module copies materialized from the bundle at install.
    - S4.4.7: bounded capture with marked pieces and drop reports, interface 1.5.
    - S4.4.8: `tools/CheckBundle.cs`.
    - The harness keeps each crashed run's crash record. `docs/design/runtime-ios.md` records it all.
  - **Fork commits.** Wine `paneport/M4.4` from 7911818 to 4ab3f3b, and FEX `paneport/M4.4` from ab5a40b to 7f25c3d. The iOS commits were rebased onto the pool work, and their old tip is tagged `paneport/archive/M4.4-ios-0dbf596`.
  - **Left.**
    - The review, its fixes and recelilious's merge. After the merge, fast-forward both forks' `paneport/integration` and delete their `paneport/M4.4` branches (forks.md section 4.2).
    - The set-back check of `threads.exe` still fails now and then ([runtime-ios.md](../runtime-ios.md) section 10).
    - C-0011 section 4's `runtime` row names neither the PE-module check nor pool mode.
    - On the device, at L4: probes P1 to P3, the address map with `max_address`, whether `0x140000000` is free at `pp_init`, the TSD self-check, and whether `File.Copy` clones the materialized files.
- **2026-12-01 to 2026-12-03 (UTC), fix round of [#53](https://github.com/recelilious/Paneport/pull/53).** The independent review of `791b8d2` found no high finding. It found five mediums, all fixed, and lows, fixed but for one.
  - **Native.**
    - The harness's walk of the address map fails a case on a page that is writable and executable at once, and on an executable page of a pool view whose maximum protection allows writing.
    - Both counts are 0 in all 22 walks of run [47024957429](https://github.com/recelilious/Paneport/actions/runs/47024957429).
    - The reservation of the EXE base has a maximum of read and write, and a small-map case fails without the fork's line about its window.
  - **Forks.**
    - FEX's `winnt.h` has its notice line, and FEX caps a code buffer at 32 MiB, or lower when three buffers and a 4 MiB reserve do not fit (`7b67ae8`, `a4e60be` and `7f25c3d`).
    - Wine's notice dates are corrected (`4ab3f3b`).
  - **Build and installer.**
    - The notices hold the texts and credits of the third-party code in the PE modules and FEX's module.
    - A template update removes only what the previous template's list held.
    - `tools/CheckBundle.cs` fails closed on a missing template version file and on a missing test program.
  - **Left.** R53NATIVE-4: no planted run shows that the harness's own pool and address checks fail a case. `tests/native/test_address_map.c` covers the walk's counts of writable pages only.
- **2026-12-04 (UTC), follow-up on the crash of `threads.exe`'s syscall-loop check, part 1.** Branch `fix/m4-4-crash-record-v2`, pull request [#70](https://github.com/recelilious/Paneport/pull/70). The main loop ran on Claude Opus 5.5, and Claude Sonnet 5.5 wrote the managed reader.
  - **Evidence.**
    - The cases are `threads_multiblock_off`, before or in "syscall loop: 1000 suspensions with the context read".
    - Crash records version 1 of runs 46461532882, 46496427420 and 47080084910, all in pool mode: guest thread, signal 11, fault address 0x108, "A fault inside the guest fault handler.".
    - Run 46508337987 (single mode): a failed call, which Wine's `nested exception on signal stack` and `abort_thread(1)` explain.
    - Run 47197406045 (single mode): one more record of the same signature.
    - Run 47225078910 (both modes): two runs that ended with 0xc0000005 after Wine's "invalid frame ... Exception frame is not in stack limits".
    - The records name the nested fault only. They cannot tell which code faulted, or which fault opened the handler.
  - **Done.**
    - Crash record version 2: the link register, and the first fault's signal, code, address and program counter. The dispatcher stores them in the thread's slot before it marks the slot as inside the handler.
    - Paneport.Core and the harness's summary read versions 1 and 2.
    - The session's start logs the load addresses of the host's image and of `ntdll.so`.
    - The `runtime` job keeps `nm -n` of the harness and `ntdll.so` under `symbols/` of its logs ([signals.md](../signals.md) section 6, [native-host.md](../native-host.md) section 8).
  - **Decisions.**
    - The record grows to 160 bytes instead of filling bytes 0x30 to 0x3f, because byte 0x30 holds the flags, and the 15 bytes left cannot hold the 32 new ones: 8 for the link register and 4, 4, 8 and 8 for the first fault's signal, code, address and program counter, at offsets 128 to 159. Section 8 already provided for a larger later version.
    - No contract fixes the layout or the version, so there is no contract change.
    - The load addresses come from `dladdr` on the host's side, so the Wine fork does not change.
  - **Left.**
    - Part 2, in the Wine fork, after #66 (M5.2) frees the fork's pull-request slot and recelilious allows a depth-1 clone:
      - SIGUSR2's two users in `usr2_handler`;
      - `is_inside_syscall` for a thread that is still starting;
      - optionally, the ignored result of `thread_abort_safely`;
      - a pool-mode case that loops the syscall-loop check while a second thread provokes FEX's fault recovery.
    - The next crash with record version 2 and its `symbols/` places the nested and the first program counter.
    - The device's builds have no symbol listing yet: a crash on the iPhone needs `nm` of the `ios` job's frameworks of the same commit.
- **2026-12-04 (UTC), follow-up on the crash of `threads.exe`'s syscall-loop check, part 2.** Branch `fix/m4-4-thread-control`. Wine `paneport/M4.4-thread-control` from `paneport/M5.2` at 5ffba0e to e24642f. The coordinator lifted the one-Wine-PR rule for this fix while #66 waited for a CI round. #66 has since merged, and main is merged in. The main loop ran on Claude Opus 5.5.
  - **Evidence.**
    - Occurrences 7 and 8 of the crash came on main's own code. Occurrence 7 was in single mode: `threads_multiblock_off`, run 1 of 5, exit 0xc0000005, no crash record. Occurrence 8 was in pool mode: the rerun of #69 (run 47263256281, attempt 2), `threads_multiblock_off`, run 4 of 5, signal 11, no result file.
    - Occurrences 5 to 7 exited with 0xc0000005 after Wine's "invalid frame 7ff4ad230008", and none of them wrote a crash record. Each of the three named that same frame address.
    - The probe [#74](https://github.com/recelilious/Paneport/pull/74) runs `threads_stress` alone on main's Wine. It failed in run 1 of 3 with signal 11 (run 47275291046). #73's first round, on Wine a5d64f6, failed the same way (run 47275286271).
  - **Defects found by reading the code.** Their link to the crash is not proven. `threads_stress` decides.
    - `syscall_dispatcher_return_slowpath` raises SIGUSR2 and assumes that the raise never returns, but in single-process mode thread control raises SIGUSR2 too. A delivery that brought an interruption ran `usr1_handler` and returned without setting the frame, and the slowpath's and the trampoline's signals coalesce. When the raise returned, the dispatcher read its restore flags from x16, which the call clobbers, and returned with part of the frame.
    - An empty SIGUSR2 set the frame of any thread inside a system call. A SIGUSR2 whose context held the trampoline's pc lost the interruption and left `injected` set, so that thread was never interrupted again.
  - **Fork commits.**
    - `20bf46a`: an invalid frame also prints the exception's code, flags and address, the unwind's control pc, the unwound context's Rip and Rsp, the emulator stack's limits, and the memory regions of the frame and of Rsp. Every last chance of `NtRaiseException` names the exception and its first two parameters.
    - `a5d64f6`: in single-process mode the slowpath notes that it waits for its frame and raises SIGUSR2 until `usr2_handler` sets it, and ends the app after 256 tries. `usr2_handler` sets the frame only while that wait is noted and no trampoline is on its way. It does not stop the crash: `threads_stress` failed on it as on main's Wine.
    - `77f7475`, the fix for the cause below:
      - **Order.** `paneport_interrupt_thread` waits until the suspended thread is neither running nor waiting uninterruptibly in the kernel. It then reads the state and writes the trampoline's, and only after that aborts the system call.
      - **Retries.** A thread that does not get there in about 100 ms runs for a moment and is suspended again, up to 20 rounds. After that, the interruption stays pending without a trampoline and a warning is logged.
      - **Two checks that end the app**, each giving the signal stack's range and the sp it saw:
        - the trampoline's, when Darwin says the thread runs on its signal stack but it stopped outside it;
        - the fault handler's, when a fault signal's context lies off the signal stack.
      - **A pending fault at the trampoline's entry.** A fault signal posted after the write, after a wait inside the kernel in the middle of the fault, is let go once, and the faulting instruction runs again after the interruption.
      - **Also in this commit:** the slowpath blocks `server_block_set` before it ends the app, and the stage's notice lines are merged.
    - `fcad92f`: both checks block `server_block_set` before `paneport_fatal`, as section 7 of `single-process-wine.md` requires.
    - `e24642f`: aborts the system call safely before the boundary wait as well as after the write, so that an abort-safe wait ends before the state is read, and corrects the order of the kernel's steps in the comment on the pending fault.
  - **Decisions.**
    - No change for a starting thread without a syscall frame. `spawn_thread` blocks `server_block_set` around `pthread_create`, and the new thread unblocks it only at the end of `init_syscall_frame`, once the frame is set. An interruption before that waits and replays at the unblock.
    - No change for `thread_abort_safely`'s ignored result. It fails only for a thread that is ending, and `thread_get_state` then fails too and takes the existing failure path. Logging there would run while the target is suspended, where the server's thread must take no lock.
    - Rejected for the diagnostics:
      - `WINEDEBUG=+seh`, which traces every cooperative suspension and changes the race's timing.
      - A region dump by the harness, which cannot see Wine's views.
  - **Regression case.** `threads_stress`, in pool mode only, 20 runs since the fix's round (3 before). `threads.exe stress` suspends its syscall-looping thread 10000 times with the context read. Meanwhile, that thread and a second one each do `lock xadd` on a counter of their own that crosses 16 bytes, a host fault that FEX's handler serves each time. No addition may be lost from either counter, and both threads must return from their functions. It reproduces the crash in its first run, on main's Wine and on a5d64f6.
  - **Diagnostic round.**
    - This branch merges #70's record version 2 and symbol listings, and main with #66.
    - The harness child writes `images.txt`: each loaded image's `__TEXT` range and its name.
    - For a failed case, the runner prints each crash record's summary in the job's log, with the image, offset and `atos` symbol of its pc, link register and first-fault pc.
  - **The diagnostic round's record** (run 47283840116, on e66ca11, Wine a5d64f6): `threads_stress` failed in run 1 of 3.
    - **The record.**
      - Signal 11 with code 2 and fault address 0x108, on a guest thread, inside the guest fault handler.
      - pc `setup_raise_exception` + 244 and link register + 216 in `ntdll.so`.
      - The first fault was SIGBUS with `BUS_ADRALN` in FEX's JIT code, which is the stress case's `lock xadd`.
    - **Mapped by reading.**
      - On Darwin, `SP_sig` is `uc_mcontext->__ss.__sp`, at offset 0x108 of the machine context. +244 is the store of the exception frame's address into it, after the frame's copies, and `uc_mcontext` was NULL by then.
      - The exception frame, 0x460 bytes below the faulting sp, had overwritten the kernel's signal context. So the kernel had put the SIGBUS frame on the guest's own stack, not on the signal stack.
  - **Cause.**
    - Darwin keeps whether a thread runs on its signal stack as a flag. A delivery sets it, and only the handler's sigreturn clears it.
    - When the server read a thread's state before the kernel had finished delivering a signal, its write of the trampoline's state undid that delivery. The handler never ran and the flag stayed set.
    - The thread's next fault signal then came on its own stack.
    - The kernel side of this is inferred from XNU's design and was not observed. `77f7475`'s checks name the case if it recurs.
  - **The fix's first round** (run 47292389114, Wine fcad92f): no host crash and neither new check fired, but `threads_stress` failed in run 1 of 3 because a misaligned addition was lost. FEX emulates a locked access across 16 bytes, by default, as two compare-and-swaps and drops the addition when another thread changed a word in between (`StrictInProcessSplitLocks` is off), so the two threads now add to counters of their own and the case runs 20 times.
  - **The second round** (run on fcd183e8, Wine fcad92f): `threads_stress` passed 20 of 20, in 102.9 s.
  - **Review of the fork commits.**
    - **High:** aborting the system call only after the write let an interruptible wait's own event end the call between the read and the write, so its result was lost without a message.
    - **Medium:** the comment on the pending fault had the kernel's order the wrong way round.
    - **Low:** the cost of the retries on the server's thread.
    - `e24642f` aborts the call before the boundary wait as well as after the write, corrects the comment, and states the remaining cases and the cost in section 7 of `single-process-wine.md`.
  - **Left.**
    - **Closing the crash.** It closes once `threads_stress` passes 20 of 20 on e24642f too.
    - **Two cases stay open** (`single-process-wine.md` section 7):
      - A wait that is interruptible but not abort-safe, which its own event ends between the read and the write, loses the call's result without a message.
      - A fault whose delivery waits for a task exception port's reply, as under a debugger, can be undone in the same span; the trampoline's check then ends the app. Not tested on CI.
      - If `threads_stress` fails again, or either check fires, the next step is the structural route: the server interrupts with `pthread_kill(SIGUSR2)`, which needs a change to C-0005 section 4.
    - **After the 20 rounds,** the pending interruption is delivered only by the thread's next SIGUSR2: its next interruption, or `syscall_dispatcher_return_slowpath`.
    - The clone of the Wine fork on the workstation is deleted when the fork work ends.

## M4.5 Shared user data for x86-64 guests

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L4 |
| Depends on | M4.2 |
| Decisions needed | None from plan section 4.2. recelilious decided on 2026-11-23 that the redirection is a stage of its own (item K2 of the review of #22). This stage chooses how FEX finds the guest's reads of the page: when it translates them, when they fault, or both. It records the choice in the design document, and the pull request reviews it. |
| Size | M |
| Branch | `feat/m4-5-shared-user-data` |
| Design documents | Updates `docs/design/runtime-macos-harness.md` |

**Goal.** Let x86-64 guest code read the shared user data at its fixed address, `0x7ffe0000`, as it can on Windows.
- **Why the reads fault now.** The loader's page zero covers the low 4 GB on Apple silicon. So Wine places the data where macOS chooses and gives the PE side its address (M4.2, `runtime-macos-harness.md` section 2.1). Code that reads the page at its fixed address faults:
  - Wine's own x64 syscall thunks of the ARM64X `ntdll.dll`, the `EXP+#Nt...` thunks of `include/wine/asm.h`, test the byte at `0x7ffe0308` before their `syscall` instruction. So every x86-64 program that calls an ntdll syscall export directly faults.
  - Guest code that reads the page for its clocks faults too, as Go's Windows runtime does.
- **The fix.** FEX redirects those reads to the data where Wine placed it.
- **Who waits for it.** L4's acceptance does not need it. M6.6, which plays the first imported game, waits for it.

**Scope.**

In:

- **The redirection in the FEX fork (S4.5.1), on `paneport/M4.5`.**
  - A read of the page from `0x7ffe0000` to `0x7ffe0fff` by any x86-64 instruction that reads memory gets the shared user data at the address that Wine gives the PE side. That includes the thunks' `testb $1, 0x7ffe0308`.
  - A write to the page raises an access violation in the guest, as on Windows, where the page is read-only for user mode.
  - Ordinary loads and stores get no extra check.
  - The code is written from FEX's and Wine's own code and Apple's documentation (C-0001 section 6). It takes no code from FEX-darwin, Hadron or Arknights-MacOS-Runtime (C-0003 section 7).
- **The thunks keep their Windows form,** because Chromium and other programs that inspect the stubs depend on it (`runtime-macos-harness.md` section 11).
- **The check (S4.5.2).** An x86-64 test program in `tests/win32/`, as a program of its own or a check in an existing one, comes with its expected output and a case in `tests/runtime/`, and also passes natively on Windows 11. It:
  - calls ntdll syscall exports directly, through its imports and through `GetProcAddress`, for example `NtQueryPerformanceCounter`, `NtQuerySystemTime` and `NtDelayExecution`;
  - reads fields of the page at `0x7ffe0000` itself, such as `InterruptTime`, `SystemTime`, `TickCount` and `NtMajorVersion`, and compares them with what the matching APIs return;
  - checks that a write to the page raises an access violation.
- **The record (S4.5.3).** `runtime-macos-harness.md` says how FEX finds the reads and where it takes the address from, and closes the item of section 11. This brief's M4.4 notes and the L7 brief's M7.3 notes record what follows for iOS and for i386 guests.

Out:
- i386 guests, whose PE build reads the fixed address (M7.3);
- iOS builds (M4.4);
- any change to the bytes of the thunks.

**Read first.**
- C-0001 section 6; C-0003 sections 4 and 7; C-0010 section 4; C-0011 sections 1 and 4; C-0012 section 1.
- `docs/design/runtime-macos-harness.md` sections 2.1, 3.1, 4 and 11, and `docs/design/forks.md` sections 4 and 9.
- The M4.2 section of this brief, with its session logs.

**Deliverables.**

- `external/Paneport-FEX` on `paneport/M4.5`, with C-0010 section 4's notice wherever a changed file needs one. The pointer moves. `external/Paneport-wine` changes only if Wine must hand FEX the address in a new way.
- `tests/win32/`: the check and its program. `tests/runtime/`: the case and its expected output.
- `docs/design/runtime-macos-harness.md`: the record.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S4.5.1 | FEX's redirection of guest reads of the shared user data | `external/Paneport-FEX` | Harness: the S4.5.2 case passes with the new FEX, and fails with FEX `aa8f7a6` in a temporary diagnosis step |
| S4.5.2 | x86-64 check of the shared user data and ntdll's syscall exports | `tests/win32/`, `tests/runtime/` | Natively on Windows 11, the program prints its expected lines and exits with 0 |
| S4.5.3 | Record in the design document, and notes for M4.4 and M7.3 | `docs/design/runtime-macos-harness.md`, this brief, the L7 brief | Review: section 11's item is closed, and the method and its sources are named |

**Verification.** All without recelilious's iPhone.

- **`runtime` job.** Every case passes, the new one included, and the planted cases fail with their names. A temporary diagnosis step shows the new case failing with FEX `aa8f7a6`, and is dropped before the final push.
- **Natively on Windows 11.** The new program passes (S4.5.2).
- **The other jobs.** `native`, `ios`, both `dotnet` jobs and `checks` pass.

**Done when.** The deliverables exist, the verification passes in CI on the last commit, the definition of done in C-0012 section 1 holds, and recelilious has merged the branch.

**Notes from earlier stages.**

- M4.2 (fix round 2 of 2026-11-22): `runtime-macos-harness.md` section 11, "Guest reads of the shared user data at its fixed address", gives what faults, the fix, when it is needed and its check.
- M4.2 (fix round 2 of 2026-11-22): FEX's misaligned-access handler already emulates a guest access when it faults, and its scope rules are in `runtime-macos-harness.md` section 3.1.

**Session log.**

- **2026-11-23 (UTC), first session.** Branch `feat/m4-5-shared-user-data`, pull request [#38](https://github.com/recelilious/Paneport/pull/38). M4.2, the only dependency, is Done (#22), and recelilious decided on 2026-11-23 that the redirection is a stage of its own, so no decision was missing. The session stopped once on the 5-hour usage limit, at about 03:30 UTC, and went on from its handover.
  - **The choice the brief leaves to this stage: both.** FEX redirects reads of the page when it translates them and when they fault (runtime-macos-harness.md section 3.1).
    - Translation alone would miss reads through a register, as Go's runtime reads its clock, and the loads that FEX emits outside `LoadSource_WithOpSize`.
    - Faults alone would cost an exception on every call of an ntdll syscall export through its thunk.
  - **Done.**
    - S4.5.2 (`e110b64`, after the rebase of fix round 2): `shared_data.exe` in `tests/win32/`, with its case and expected output in `tests/runtime/`, and ntdll's import library in `eng/mac/build-win32-tests.sh`. It calls `NtQueryPerformanceCounter`, `NtQuerySystemTime` and `NtDelayExecution` through its imports and through `GetProcAddress`. It reads the page's version fields in 23 instruction forms, the thunks' `testb $1` on a 32-bit displacement among them, and compares them with `RtlGetVersion`. It reads the three clocks, the interrupt time also in one 64-bit load through a register. It writes to the page in 6 forms, each of which must raise an access violation that names a write at the written address. For i686, each of its five checks fails with a line that names M7.3.
    - S4.5.1: the FEX fork's `paneport/M4.5`, branched from `aa8f7a6` and made through GitHub's git data API.
      - `01b877e` lets a frontend give the JIT the page's address, and points loads from constant addresses in the page at that copy. Its message also carries the reason that `aa8f7a6`'s message lacks (K6 of the review of #22).
      - `b2ad56d` reads the address from ntdll's `__wine_get_user_shared_data` in the ARM64EC frontend, emulates other guest loads of the page when they fault in generated code (`Source/Windows/Common/SharedUserData.cpp`), and reports an atomic access to the page as a write.
      - The pointer moves (`c975afe`, after the rebase of fix round 2).
    - S4.5.3: `runtime-macos-harness.md` sections 3.1, 4, 9, 11 and 12, which close section 11's item; notes for M4.3 and M4.4 in this brief and for M7.3 in the L7 brief.
  - **Found.**
    - Wine sets `SystemCall` to 1 in the page (`virtual_init_user_shared_data`), so a thunk that reads the page takes its `int $0x2e` path, which FEX's `ECSyscallHandler` handles as it handles `syscall`.
    - Wine fills the page's version fields only in wineboot's `create_user_shared_data`, which single mode does not run (the note for M4.3).
    - The wineserver updates the page's clocks every 16 ms (`server/fd.c`), so the clock checks allow a few seconds.
  - **Verification.**
    - CI on `5b23091`, run [45109666837](https://github.com/recelilious/Paneport/actions/runs/45109666837), which carried a temporary diagnosis step. The `runtime` job built FEX `b2ad56d` cold in 115 s, with Wine from the cache, and all ten cases passed, `shared_data` in 10.7 s; the planted cases failed with their names. The diagnosis step restored FEX `aa8f7a6` from the cache and ran `shared_data` with it: the case failed after its greeting with "wine: Unhandled page fault on read access to 000000007FFE0308 at address 00006FFFFFA20128", the `testb` of the thunk of `NtQueryPerformanceCounter`, as K2 of the review of #22 said it would. The run's only other failure was llvm-mingw's clang-tidy, which asked for a trailing comma in a multi-line initializer of `shared_data_check.c`, fixed in the test commit; the step is not in the final history.
    - Natively on Windows 11 (build 26200), built with WSL's clang for the MSVC target: `shared_data.exe` printed exactly its expected lines in 10 of 10 runs, and `console.exe`, `cpu_features.exe`, `threads.exe` and `seh.exe` passed too.
    - The decoder of `b2ad56d`, outside the fork: 108 of 108 checks of its forms, with each instruction as LLVM's assembler encodes it, against a page in memory on x86-64 Linux with AddressSanitizer and UndefinedBehaviorSanitizer. Three of them expected the clearing of bits 127:64 on a load of one lane that the review of #38 found, and fix round 1 replaced the program with a test in the fork (below).
    - On the workstation, clang-format 22 and WSL's clang-tidy 22 are clean on the new files. The final CI run is listed in the pull request.
  - **Downloads.** None: the forks' files and CI's logs were read through the GitHub API, in memory, and the fork commits were made through it.
  - **Left.** The independent review of #38 and recelilious's merge. Then FEX's `paneport/integration` is fast-forwarded to the stage's last fork commit, `a73652b` since fix round 2, and `paneport/M4.5` is deleted (forks.md section 4.2). M4.3 changes the forks at the same time; the stage that merges second rebases its fork branch onto the new `paneport/integration`.
  - **For later sessions.** Notes left in this brief for M4.3 and M4.4, and in the L7 brief for M7.3.
- **2026-11-24 (UTC), fix round 1 of #38.** The independent review of `ce46f5a` (workflow `wf_fdb7227c-e35`, a checker and a skeptic for each of the fork, the test program and the docs) found one medium defect, R38FD1, and low ones. The coordinator's decisions fix every defect that a skeptic confirmed or partly confirmed, those the skeptics found themselves, and every claim that holds only partly or not at all, at the skeptics' severities. The branch was first rebased onto `main` at `078bbfa`, which made its commits `898622b`, `5ff4e78`, `cd34eb9` and `48ee09e`; the rebase of fix round 2 made them `10feff5`, `e110b64`, `c975afe` and `90c31ea`.
  - **Fixed in the fork,** on `paneport/M4.5`, through GitHub's git data API.
    - R38FD1: `b2ad56d`'s decoder cleared bits 127:64 of the register on an LD1 of one lane with Q clear, a lane in the lower half, so `movlps`, `movlpd`, `pinsr*`, `vmovlps`, `vmovlpd` and `vpinsr*` that read the page through the fault path lost the register's upper half, which Windows keeps. `72b7ac6` keeps the rest of the register, as Arm's LD1 does whatever its Q bit, the top bit of the lane index; only LD1R reads Q as a width. It also aligns three trailing comments as clang-format 22 with FEX's `.clang-format` wants; FEX's own check uses clang-format 19, which the workstation does not have.
    - R38D14 and R38FD2: the decoder's checks were in a scratch program that no repository held, and three of them expected the clearing. `b9e4fe0` adds them to the fork as a test, `unittests/Paneport/SharedUserData`, with the lane rule corrected, lanes in both halves of the register, the scaled offset of `ldr q0, [x2, #16]`, which the old checks did not pin, and LDLAR, LDAPURSB to a W register, LDP of S registers, LD1 post-indexed by a register and a load at the page's last bytes. `run.sh` builds it with AddressSanitizer and UndefinedBehaviorSanitizer and runs it on a 64-bit Linux or macOS host; FEX's build does not compile it, and `Stub` holds the two constants of FEXCore's `Context.h`. No CI job ran it then, because a job would have needed a step that C-0011 section 4 did not name.
    - The pointer moves to `b9e4fe0` (`ac45938`, after the rebase of fix round 2).
  - **Fixed in the test program** (`90ac8b7`, after the rebase of fix round 2).
    - R38FD1's regression form: a `movlps` of 8 bytes of the page into a register of all ones, which gives `NtMajorVersion` only while the register's upper half is still all ones. FEX takes its fault path for `movlps` even at a constant address, so `b2ad56d` fails it. The version fields are now read in 24 forms.
    - R38TD1: the clock checks allowed 5 s, so a copy of the page made shortly before passed them. The interrupt time, read with constant addresses and through a register, must now move by 50 ms across a sleep of 100 ms, and the tick count must move; the comment says what the slack catches.
    - R38TV1 and R38TV2: the comments say that part 1 calls the program's import thunks, which jump through the import table, and that only the interrupt time is read in one 64-bit load. In `tests/win32/README.md`, the row counts 24 forms, each of the five i686 checks fails with a line that names M7.3 (R38TD4), and the section on Windows says how the native runs are built and that no run of llvm-mingw's builds has been done (R38TD6).
  - **Fixed in the docs** (`0b06ceb`, after the rebase of fix round 2). In `runtime-macos-harness.md`: what `shared_data.exe` checks, the value of every form whichever path serves it, and that it cannot tell a redirected read from an emulated one (R38TD3, R38DD1, R38FD3); its sign-extending forms read positive fields, and FEX extends in its IR after a zero-extending load (R38TD2); which x87 loads take the fault path (R38DD5); the branches that hold the forks' commits (R38DD6); seven programs (R38TD7, R38DV1); the thunk's lines 271 to 283 (R38DV3); the sources (R38DV4); the limits of the decoder (R38F22); and the native residual, which no stage owned then (R38DD8). In this brief: the M4.3 note, which now says that single mode fills the fields at every session start, `NtSystemRoot` among them, and keeps the call of `virtual_init_user_shared_data` (R38DD2, R38DV2); the commit IDs of the first session (R38TD5, R38DD4); its native runs (R38DV5); and in its entry and in the L7 brief's M7.3 note, the five failing i686 checks (R38DD3).
  - **Verification.**
    - The decoder's test: 150 of 150 checks with WSL's clang 22 under AddressSanitizer and UndefinedBehaviorSanitizer; fix round 2 brings it to 160 (below). With `b2ad56d`'s decoder it fails 6, the lanes in the lower half, and each of 12 mutants of the decoder fails at least one check: the scale of a Q register, the post-index by a register, LDLAR, SXTW, either end of the page, sign extension to 32 bits, LDP of S registers, the lane clearing, the width of LD1R, the atomic class and the zero register. Every instruction word equals LLVM's encoding of the instruction that its check names. GCC 16 compiles it with `-Werror`; WSL has no GCC sanitizer library to link it. clang-format 22 with FEX's `.clang-format`, read through the API, is clean on the new and changed fork files.
    - CI on `dff1fe6`, run [45397564784](https://github.com/recelilious/Paneport/actions/runs/45397564784), which carried a temporary diagnosis step. The `runtime` job built FEX `b9e4fe0` cold, configured in 14 s and built in 55 s, with Wine from the cache; its map lists 236 input files and no object of mingw-w64's runtime, and llvm-mingw's clang-tidy reports nothing. All ten cases passed, `shared_data` in 13.7 s, and the planted cases failed with their names. The diagnosis step restored FEX `b2ad56d` from the cache, the module `43fe3d1b5c2b` of the first session's runs, and ran `shared_data` with it: the case failed on its `movlps` form alone, "the read through movlps, which keeps the register's upper half gave 0x0, not 0xa", so the upper half of the register was zero, and every other line passed. The step reported a failure itself, because its check of the log expected a comma that the program does not print; the log shows the expected failure. Every other job passed, `ios` in 12 min 7 s, and so did the push run [45397558120](https://github.com/recelilious/Paneport/actions/runs/45397558120). The step is not in the final history.
    - Natively on Windows 11 (build 26200), built with WSL's clang for the MSVC target: all seven programs printed exactly their expected lines, `shared_data.exe` in 70 of 70 runs, 10 and then 60 of one build, and the other six in 3 of 3 each, and `console.exe` with the argument 3 exited with 3. A build of `shared_data.exe` whose clock readers keep their first value failed exactly the three new clock checks in 3 of 3 runs.
    - On the workstation, clang-format 22 and WSL's clang-tidy 22 are clean on the changed C files, and the personal-data check finds nothing. The final CI run is listed in the pull request.
  - **Downloads.** None: the fork's files were read through the GitHub API, in memory, and its commits were made through it; nothing was cloned.
  - **Left.** recelilious's merge; then FEX's `paneport/integration` is fast-forwarded to `b9e4fe0`, `a73652b` since fix round 2, and `paneport/M4.5` is deleted (forks.md section 4.2). Proposed follow-ups, which recelilious decided on 2026-11-25 (the entry of that day): which stage owns native ARM64EC code that is given the fixed address, such as a CRT function called with a pointer into the page, M6.6 if its game needs it; a CI step that runs the decoder's test, which needs C-0011 section 4 to name it; and a check that pins the translation path, such as a FEX statistic of emulated loads that the harness expects to stay 0 for the thunk calls. Whether a local native check may build against the Windows SDK headers, which C-0003 section 5 forbids for Paneport's code, was also for recelilious, who answered it the same day; the review of #38 reproduced the native run with declarations of its own instead.
- **2026-11-24 (UTC), fix round 2 of #38.** The fix check of round 1 (workflow `wf_689454cb-527` on `b4e3b61`, a checker and a skeptic for each of the fork, the test program and the docs) found that every fix of round 1 holds or holds partly, and ten new low defects. The coordinator's decisions fix them all, at the skeptics' severities and in their words. The branch was first rebased onto `main` at `301471e`, which holds #40 and #43, with both sides' notes kept in this brief; that made its commits `10feff5`, `e110b64`, `c975afe`, `90c31ea`, `ac45938`, `90ac8b7` and `0b06ceb`, which the entries above now name.
  - **Fixed in the fork,** on `paneport/M4.5`, in `a73652b`, through GitHub's git data API.
    - R38CF1 and R38CFV1: the decoder's test checked no register offset with SXTX, the extension that FEX writes for the index of a guest load, by the default of its `AddressMode` and `GenerateMemOperand`. With FEX's defaults, a vector load through a base and an index, such as `movdqu xmm0, [rcx+rdx]`, gets one, and so does a GPR load when TSO emulation is off. Four checks, `ldr w1, [x2, x3, sxtx]`, `ldr w1, [x2, x3, sxtx #2]`, `ldr q0, [x2, x3, sxtx]` and `ldr d0, [x2, x3, sxtx #3]`, two of them with an index of 2^32, which tells SXTX from SXTW and UXTW, bring the test to 160 checks.
    - R38CFV2 and R38CDV3: `unittests/Paneport/.gitattributes` keeps the scripts there with LF line endings, so that `run.sh` also runs from a checkout that Git for Windows makes with `core.autocrlf`.
    - R38CD4: its message gives the iOS reason that C-0010 section 4 asks for, for itself and for `72b7ac6` and `b9e4fe0`, which are not rewritten.
    - The pointer moves to `a73652b` (`a5a76d0`).
  - **Fixed in the test program** (`d8e4c53`). The comment on the check that the clocks move said that it also catches a field's value taken when a load was translated. That held only with FEX's multiblock, because clang inlined `read_interrupt_time`, so its readings before and after the sleep were separate loads (the tests part's open question 2). It is no longer inlined, so both readings run the same loads, and the comment says so. The names of the `movlps` and `testb $1` forms held a comma that opened a clause which the failure line never closes (open question 3). They are reworded; they appear only in failure lines, not in the expected output.
  - **Fixed in the docs** (this commit).
    - R38CT1, R38CD1 and R38T3: `tests/win32/README.md` and the pull request say that only the interrupt time and the tick count are checked to move.
    - R38CD2: `runtime-macos-harness.md` section 4, and the notes for M4.4 in this brief and for M7.3 in the L7 brief, say which constant-address loads FEX redirects, those that go through `LoadSource_WithOpSize`, and that `movhps` and `movlps` take the fault path even at a constant address.
    - R38CD3 and R38CDV2: section 3.1 names the decoder's forms that FEX does not emit for guest memory as such, and adds bit tests on memory, FXRSTOR and XRSTOR to the loads that FEX emits without the redirection.
    - R38CDV1, R38F25 and R38D31: section 12 lists LLVM's AArch64 CPU models, read on 2026-11-24, and the FEX files behind the round's new claims.
    - R38CDV3 and R38D14: section 3.1 gives the literal command of the decoder's test, its need of LF line endings, and that initializing the submodule on the workstation waits for recelilious's approval. The count of its checks is 160.
    - The native runs (the docs part's open question): the handover's 10 of 10 was written between fix round 1's two batches, 10 and then 60 runs of one build, so 70 of 70 stands, and the entry above says so.
  - **Verification.**
    - The decoder's test: 160 of 160 checks with WSL's clang 22.1.8 under AddressSanitizer and UndefinedBehaviorSanitizer, from a case-sensitive copy of the fork's files, and 160 of 160 with GCC 16 and `-Werror`, without sanitizers. With `b2ad56d`'s decoder it fails the same 6 checks. The fix check's five mutants, which passed all 150 checks of `b9e4fe0`, now fail: `sxtx_refused` and `sxtx_as_uxtw` 8 checks each, the emulation and the value of all four SXTX loads; `sxtx_as_sxtw` 4, those of the two loads with the index 2^32; `regoff_vector_refused` 4, those of the two vector loads; and `regoff_vector_shift_wrong` 2, those of `ldr d0, [x2, x3, sxtx #3]`. Round 1's 12 mutants still fail at least one check each. Each of the test's 67 instruction words equals llvm-mc 22.1.8's encoding of its instruction, and clang-format 22 with FEX's `.clang-format` is clean on the test.
    - Line endings: in a local clone made with `core.autocrlf=true`, `run.sh` keeps LF line endings with the new `.gitattributes` and gets CRLF without it. From the root of a folder that holds the files at the submodule's paths, `wsl.exe --exec sh external/Paneport-FEX/unittests/Paneport/SharedUserData/run.sh` passes 160 of 160.
    - Natively on Windows 11 (build 26200), `shared_data.exe` built with WSL's clang 22 for the MSVC target, with declarations of the Win32 names of our own instead of the Windows SDK's headers: 70 of 70 runs printed exactly the expected lines. In that build, `read_interrupt_time` is a function of its own, which `check_clocks_advance` calls before and after its sleep. clang-format 22, and clang-tidy 22 with the same declarations, are clean on the changed file.
    - CI on the round's final head, which builds FEX `a73652b`, is listed in the pull request.
  - **Downloads.** None: the fork's files, FEX's and LLVM's sources and CI's logs were read through the GitHub API, and nothing was cloned; the one copy of a fork file kept for a local check was deleted after it. The fork commit was made through the API.
  - **Left.** recelilious's merge; then FEX's `paneport/integration` is fast-forwarded to `a73652b`, `paneport/M4.5` is deleted (forks.md section 4.2), and M4.3 rebases its FEX branch. The proposed follow-ups and the question of the Windows SDK headers in local native checks went to recelilious, who answered them on 2026-11-25 (the next entry).
- **2026-11-25 (UTC), recelilious's answers to the questions of #38.** #38 merged on 2026-11-25 at 00:36 UTC as `4ad40c8`; FEX's `paneport/integration` was fast-forwarded to `a73652b`, and `paneport/M4.5` was deleted. The same day recelilious answered the four questions that its pull request left with the words "All as recommended", which accepts the coordinator's recommendations:
  - **Native ARM64EC code at the fixed address.** Native ARM64EC code that is given `0x7ffe0000` still faults, because FEX redirects only guest instructions; an example is a CRT function called with a pointer into the page. M6.6, the performance pass for the test game, owns it, and only if its game needs it (L6 brief, M6.6 notes).
  - **A CI step for the decoder's test: yes.** The `runtime` job runs the fork's `unittests/Paneport/SharedUserData/run.sh`, 160 checks at `a73652b`, on its macOS runner, in seconds and with no new tool. C-0011 section 4 lists every job's steps, so a change of the contract named the step first: recelilious accepted it as C-0011 1.4 on 2026-11-25, with the words "Approve as drafted", and the step followed.
  - **A check that tells a redirection at translation from an emulated fault: deferred to M6.6's performance work.** An example is a FEX statistic of emulated loads that the harness expects to stay 0 for the thunk calls. Both paths give the same values; only their cost differs (L6 brief, M6.6 notes).
  - **Windows SDK headers in local native checks: no**, as C-0003 section 5 says for vendor SDK headers. Local native runs of the Win32 test programs use declarations of our own and stub import libraries made from `.def` files, as the review of #38 and fix round 2 did; the other way is the pinned llvm-mingw, once recelilious allows its download (`tests/win32/README.md`).
  - **Recorded** in `runtime-macos-harness.md` sections 3.1 and 11, in `tests/win32/README.md`, in the two entries above and in the notes for M6.6 in the L6 brief.
  - **Downloads.** None.
  - **Left.** Nothing. C-0011 1.4 came in #46, and the `runtime` job's step and its documentation after it; the pull request of the step lists the test's first run on macOS.

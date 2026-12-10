# L4 JIT Pool Layout Diagnostics Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Results | Claude (Anthropic), from recelilious's reports | 2026-12-09T22:30Z |

Back to the [evidence index](README.md).

This record holds the diagnostic sitting of 2026-12-09 (UTC) of the [L4 brief](../design/stages/L4-first-windows-program.md): the layout suite of the device test flavor, which asks the phone how the native PE images of the Wine fork can lie in the JIT code pool ([runtime-ios.md](../design/runtime-ios.md) section 5.4), and the sample program's run before it. recelilious did its ten steps on the phone in a chat with the coordinating Claude session, which sent step 1 at about 13:57 UTC, gave one step at a time and passed each reply on; the replies came between about 14:26 (step 1) and about 14:57 UTC (step 10). Claude wrote this record from those replies (C-0012 section 2: Claude cannot operate the iPhone). Every result below is the text that recelilious sent, word for word, from the pages of the app; no screenshot is attached. A detail that the replies do not give reads "Not recorded". The sitting is no C-0012 gate and no acceptance of L4: L4's own record stays a template until the run of its steps passes.

**The build.** The package was `Paneport-test-cae635d9f647` (158,965,971 bytes), from CI run [47646325358](https://github.com/recelilious/Paneport/actions/runs/47646325358). Its content is that of `main` at `89ad2587`, where [#88](https://github.com/recelilious/Paneport/pull/88) was merged. recelilious installed it over the older app from AltStore's My Apps.

The record and its attachments never hold what C-0012 section 4 forbids: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Feature | The JIT pool layout diagnostics of L4: the layout suite, and the sample program's first run on the build of #88 |
| Build: commit | `cae635d9f647`, from the package's name; the suite's page shows `cae635d`. The content is that of `main` at `89ad2587` |
| Build: version and CI run | Not recorded: Diagnostics' Build section was not read at this sitting. Device test flavor; run [47646325358](https://github.com/recelilious/Paneport/actions/runs/47646325358) |
| Flavor | The device test flavor, "Paneport Test", artifact `Paneport-test-cae635d9f647` |
| Device model identifier | `iPhone18,1`, carried over from the [L3 record](2026-12-06-l3-jit.md) on the assumption that this is the same phone: that was assumed, not read, and Diagnostics' Device section was not read at this sitting |
| iOS version and build | 27.3 (24C5049f), carried over from the [L3 record](2026-12-06-l3-jit.md); not read again |
| Signing route | A free Apple account, carried over from the [L3 record](2026-12-06-l3-jit.md); not asked again |
| Sideloading tool and its version | AltStore, which installed the package over the older app. Its version is Not recorded (2.3.3 in the L3 record) |
| `get-task-allow` | Not read at this sitting (true in the code signature and in the profile in the L3 record) |
| `com.apple.developer.kernel.increased-memory-limit` | Not read at this sitting (true in the code signature and in the profile in the L3 record) |
| `com.apple.developer.kernel.extended-virtual-addressing` | Not read at this sitting (absent in the code signature and in the profile in the L3 record) |
| JIT enabler and its version | StikDebug. Its version is Not recorded: it was asked at L3 step 1 and at L4 step 1 and not asked again |
| LocalDevVPN's version | Not recorded |
| Game Mode | Not read at this sitting (Reached in the L3 record) |
| Memory limit read during the run | 8192 MiB, from the app's log: "The session's physical memory size for Windows is 7680 MiB, from a memory limit of 8192 MiB." |

## Steps

The steps are those of the sitting, one for each message, in plain words for someone who holds the phone. The expected results are the ones that the steps told recelilious to look for. recelilious's replies were taken as fact.

| Step | What was done | Expected | Observed |
|---|---|---|---|
| 1 | Installed the package over the older app, opened Paneport Test and enabled JIT in JIT setup | The app goes to the JIT enabler and back, and the state becomes "Ready (ready)", as in L3 and L4 | JIT was "Ready (ready)", reported at about 14:26 UTC |
| 2 | Console, "Run sample program" | The app ends at once, as in L4; a program that runs to its end and shows `result: pass` is to be noted | The app ended. The next launch's crash record page is below (R0) |
| 3 | In the next launch, before JIT was enabled: Developer, "Previous run" | The signal, then the last error line of Wine with its path cut to the file name, such as "failed to load ntdll.dll error c0000017", then the last 40 lines of the log | The crash record and the last 40 lines of the log, below |
| 4 | "JIT layout suite", "Prepare launch 2: standard pool" | The page says that launch 2 is prepared | "Prepared launch 2. Enable JIT now (JIT setup), then come back and run the layout suite." |
| 5 | Enabled JIT. E0 to E2 run during the enable | The state becomes "Ready (ready)" | JIT was "Ready (ready)" |
| 6 | "Run the layout suite", then "Show the saved results" | A header line and one line for each probe (E0 for each region, E1, E2, A0, A1, B1 to B7, U1, U2, P2b, Z), each with its own result: PASS, a refused step with its error, a fault with its signal, "not run", or numbers. No probe had a pass or fail expectation: each answer decided a row of "What the results decided" | The suite ran to its end, and the app did not close. The page's text is below |
| 7 | Relaunched, "Prepare launch 3: small regions" | The page says that launch 3 is prepared | "Prepared launch 3. Enable JIT now (JIT setup), then come back and run the layout suite." |
| 8 | Enabled JIT with the 43 regions | The state becomes "Ready (ready)", with "Pool granted" of about 417 MiB in the details | JIT was "Ready (ready)". The Pool granted and Regions lines were not sent: S1 reports the mapped regions |
| 9 | "Run the layout suite" | A header line, then S1, S2, S3, S4 and Z | The suite ran to its end, and the app did not close. The page's text is below |
| 10 | Relaunched before anything else | Nothing to see: the probes changed the pool for good, so the app is relaunched before anything else | Done, reported at about 14:57 UTC |

### R0: the sample program (step 2)

The crash record of the previous run, as the "Previous run" page showed it in step 3:

```text
Crash record of the previous run: SIGABRT on the other at 2026-12-09 14:27:54 UTC.
Message: failed to load ntdll.dll error c0000017
```

The fatal error is the Wine runtime's own load of `ntdll.dll`, with `STATUS_NO_MEMORY`. The fault address was `0x000000024B1201FC`, the program counter the same and the link register `0x000000018B97E440`, which are the values that the first L4 run, of 2026-12-06 on the package `Paneport-test-880fda7f8b12`, gave (no record in this folder holds that run yet). The crash record said "Test record: No". The log of the run, from the page's last 40 lines, word for word apart from the dates:

```text
14:26:21.277 NativeHost: JIT: the app opens the JIT enabler.
14:26:27.112 not_debugged -> debugger_attached, after 62405 ms in not_debugged in all.
14:26:27.113 debugger_attached -> requesting, after 1 ms.
14:26:27.113 a pool of 512 MiB, of 512 MiB asked, is requested in 4 regions.
14:26:29.127 requesting -> waiting_detach, after 2013 ms in requesting in all.
14:26:29.128 waiting_detach -> verifying, after 2 ms.
14:26:29.170 the probe passed on 36 pages of 4 regions.
14:26:29.170 verifying -> ready, after 42 ms in verifying in all.
14:27:54.849 Information NativeHost: The session's physical memory size for Windows is 7680 MiB, from a memory limit of 8192 MiB.
14:27:54.873 The image of the host, paneport_host, is loaded at 0x10440c000.
14:27:54.873 The image of the Wine runtime, wine_ntdll, is loaded at 0x1138a0000.
14:27:54.873 memory report: physical_bytes 8053063680 available_bytes 7321269640 limit_bytes 8589934592
14:27:54.923 address space: limit 549755813888 budget 25769803776 host_bytes 536870912 window_bytes 25232932864 pieces 2 free_bytes 43571773440
14:27:54.941 The Wine session started.
14:27:54.953 Error NativeHost: failed to load <path>
```

The abort came 12 ms after the session started, with no other warning or error line before it, and with about 6.8 GiB of memory (7321269640 bytes available) and 40 GiB of addresses free. So a shortage of memory or addresses is unlikely, and a refused mapping is the likely cause. That is an inference: no log line names the call, and the call is read from the fork's code, where the `mmap` of `set_pool_image_pages` is the only return of `STATUS_NO_MEMORY` in the load of `ntdll.dll` that needs no failed allocation; B1 and E1 were refused for the same call on the device.

**The redaction finding.** The log's copy of the fatal line reads `failed to load <path>` and has lost ` error c0000017`, which the crash record kept. The cause is not established, because the raw line, with the path in the form that the fork wrote it, was not seen. By the rule that `PersonalDataRedactor` has for device paths, which takes a path up to a double quote, a comma, a semicolon or the end of the line because the paths of the app's container hold spaces, the rule probably took `ntdll.dll` for the start of one; that is an inference. Low severity: the crash record carries the text, and no change is made while it does.

### The layout suite, launch 2 (step 6)

The page's text, "Layout suite, launch 2, 2026-12-09 14:43:10 UTC, commit cae635d", with each probe's own result ([runtime-ios.md](../design/runtime-ios.md) section 5.4 says what each asks):

```text
E0: r0: 0x11cfb0000 mod64K 0x0 remap r-x/rwx entries 8192 lowering alias 0 view 0 command 436 ms predicted yes tail ok
r1: 0x12d0b0000 mod64K 0x0 remap r-x/rwx entries 8192 lowering alias 0 view 0 command 491 ms predicted yes tail ok
r2: 0x160000000 mod64K 0x0 remap r-x/rwx entries 8192 lowering alias 0 view kept command 474 ms predicted yes tail ok
r3: 0x174168000 mod64K 0x8000 remap r-x/rwx entries 8192 lowering alias 0 view 0 command 442 ms predicted yes tail ok
E1: step 1 refused (errno 13)
E2: tails 4 of 4
A0: exec 332291 pool 32768 images 3473 shared 296031 other 19 wx 0 pool_max_writable 8192; other runs: 0x108670000 16 KiB r-x/r-x tag 0 image none; 0x111088000 16 KiB r-x/r-x tag 0 image none; 0x111090000 16 KiB r-x/r-x tag 0 image none; 0x1110b8000 48 KiB r-x/rwx tag 0 image none; 0x1110e0000 16 KiB r-x/r-x tag 0 image none; 0x111244000 16 KiB r-x/r-x tag 0 image none; 0x1112b4000 16 KiB r-x/r-x tag 0 image none; 0x1112bc000 16 KiB r-x/r-x tag 0 image none; 0x113b38000 16 KiB r-x/r-x tag 0 image none; 0x113b40000 16 KiB r-x/r-x tag 0 image none; 0x113b4c000 16 KiB r-x/r-x tag 0 image none; 0x113bd8000 16 KiB r-x/r-x tag 0 image none; 0x113be0000 16 KiB r-x/r-x tag 0 image none; 0x113bec000 16 KiB r-x/r-x tag 0 image none; 0x119ab4000 16 KiB r-x/r-x tag 0 image none; 0x119ad8000 16 KiB r-x/r-x tag 0 image none
A1: all pages: PASS 32768 (0 skipped)
B1: step 1 refused (errno 13)
B2: step 1 refused (kern 2)
B3: step 2 refused (errno 13)
B4: PASS
B5: step 2 refused (kern 3)
B6: not run: no rung passed
B7: not run: no rung passed
U1: step 1 refused (errno 13)
U2: PASS
P2b: control PASS; second cur r-x max r-x; run: faulted (signal 10) at 0x11780c000 pc 0x11780c000 (+0x0 in the page)
Z: PASS in 4 regions
```

A0 lists 16 runs of other executable pages, 15 of 16 KiB and one of 48 KiB, which are 18 pages, against "other 19" in its count. The difference is unexplained and informational.

### The layout suite, launch 3 (step 9)

The page's text, "Layout suite, launch 3, 2026-12-09 14:51:58 UTC, commit cae635d":

```text
S1: regions 43 of 43; command ms min/median/max 5/8/512; total 1928 ms
S2: tails 33 of 43 mapped and written
S3: edges: PASS 33
S4: predicted 43 of 43; address mod 64 KiB not 0 in 19
Z: PASS in 43 regions
```

## What the results decided

The rows of [runtime-ios.md](../design/runtime-ios.md) section 5.4 are read from the top, and the first that holds decides:

| Row | Result |
|---|---|
| R0 names the site | `failed to load ntdll.dll error c0000017`: the load of `ntdll.dll`, which is the expected site, so the layout rows apply |
| B1 passes | B1 step 1 refused (errno 13): does not hold. This is the fork's own call, `mmap` over the view, which E1 repeated while the debugger was attached |
| U1 passes and B1 is refused | U1 step 1 refused (errno 13): does not hold. Keeping the view's maximum protection does not make a replacement possible |
| A B rung passes | B3 (rung A) passed `mprotect` to read-only and then refused the `mmap` with errno 13, B2 (rung B) was refused with kern 2 (`KERN_PROTECTION_FAILURE`), B5 (rung C) passed `munmap` and was then refused with kern 3 (`KERN_NO_SPACE`), and B6 and B7 did not run: does not hold |
| U2 passes and no rung does | **U2 PASS: holds. Pool layout D2** follows: no page of a prepared region is replaced, unmapped or remapped, and a page changes its protection in place, within the maximum that its view has |
| Edge images | Would hold only in part: the median command of S1 was 8 ms, but 10 of 43 tails could not be mapped and 19 regions are not 64 KiB aligned |
| A1 fails | A1 PASS on all 32768 pages, and Z PASS: does not hold |

Other readings:

- E1 was refused the same way while the debugger was attached, so laying anything out during the enable is closed.
- B4 passed: a `PROT_NONE` mapping over the alias works, and the view's pages run after it.
- P2b: a second mapping of a prepared page faults with SIGBUS at its first instruction, while the original page runs. Execution stays tied to the page that the debugger prepared.
- B5 suggests, as an inference, that `munmap` leaves a prepared page's range occupied, so nothing may unmap pool pages.
- E0: each region of 128 MiB took 436 to 491 ms for its command and has 8192 entries, one for each 16 KiB page. Region 3 lies at 0x8000 modulo 64 KiB. All four tails mapped.
- A0: `wx 0`, and `pool_max_writable 8192`, which are the pages of region U's view, whose maximum protection the suite plan keeps.

recelilious decided on 2026-12-09, at about 15:03 UTC, to adopt layout D2 and start work at once, and that the scan of C-0012 section 3 counts the current protection only. Nothing is verified on the device beyond what this record shows: layout D2's own calls on the image region are **not yet verified on device**.

## Metrics

| Metric | Value |
|---|---|
| Peak memory footprint | Not recorded |
| Thermal state over time | Not recorded. The log's start-up lines read "fair" |
| Memory limit | 8192 MiB, from the log |
| JIT pool granted | 512 MiB in 4 regions (the log); launch 3: 43 of 43 regions (S1). The 417 MiB of that plan is the plan's value, which the steps named, and not read from the device: the Pool granted line was not sent |
| Time to the fatal error | 12 ms after "The Wine session started." |
| Prefix install | 749 files in 1435 ms (the log's start-up lines, template version 2) |
| Commands of the pool's regions (E0) | 436, 491, 474 and 442 ms for the four regions of 128 MiB |
| Commands of the small regions (S1) | minimum 5, median 8 and maximum 512 ms; 1928 ms in all |

## Verdict

| Field | Value |
|---|---|
| Verdict | Pass for the diagnostic: both launches of the suite ran to the end, and every probe answered. It is no acceptance of L4: the sample program's first run failed at R0, and L4's own record waits for the build with layout D2 |
| Tester | `recelilious` |
| Date (UTC) | 2026-12-09 |

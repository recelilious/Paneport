# C-0006 JIT Request Protocol

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.4 |
| Date | 2026-12-23 |
| Owner | recelilious |

This contract defines how Paneport obtains executable memory for the x86 translator on iPhone 17 and 18 class devices running iOS 26 or 27. The facts behind it are collected in [ios_platform_constraints.md](../research/ios_platform_constraints.md) and [process_and_memory_model.md](../research/process_and_memory_model.md).

## 1. Platform facts this protocol relies on

- Paneport cannot use `MAP_JIT`. On iOS it needs an entitlement that Apple keeps for its own system processes and a few special cases, such as alternative browser engines; Paneport is neither.
- On iOS 26 and later, on devices where the Trusted Execution Monitor is active (A15 and M2 chips and newer, which includes every iPhone 17 and 18), a page the app writes code into does not execute until an attached debugger has written to that page. Apple does not document this; it is observed by several projects.
- The convention is documented in `INTEGRATION.md` of StikDebug/StikJIT, an MPL-2.0 repository (<https://github.com/StikDebug/StikJIT/blob/main/INTEGRATION.md>, checked 2026-10-28). The app executes `brk #0xf00d` with a command in register `x16` and arguments in `x0` and `x1`:
  - command 1, `JIT26PrepareRegion` (`x0` = address, `x1` = length), returns the prepared region in `x0`;
  - command 0, `JIT26Detach`, makes the debugger detach.
- StikDebug runs the script that the app's request names. Its built-in script, `universal.js`, handles the convention above, and `INTEGRATION.md` recommends it for an app that implements the convention. An app names it in the `script-name` parameter of the `stikdebug://enable-jit` URL, or passes a script of its own, base64-encoded, in the `script-data` parameter. The URL also carries the app's bundle identifier (`bundle-id`), with which StikDebug returns to the app, and its process identifier (`pid`), with which StikDebug finds the process.
- One project found that a region the app had mapped itself never became executable, so Paneport always requests regions with a NULL address hint and lets the debugger allocate them. The region comes back executable and not writable, with a maximum protection that also allows writing, and the app builds a writable alias of it with `vm_remap` and `vm_protect`. Paneport's device tests of 2026-12-09 found that a page of the region can be made readable and writable where it lies while its maximum protection still allows writing, and that every call the tests made to put other memory in its place was refused, even after the page was unmapped.
- Executing `brk #0xf00d` when the broker script is not attached crashes the process. A debugger without the script, such as Xcode's, does not handle it.
- Authorization is reported to last for the life of the process after the debugger detaches; one project reports the opposite, and nobody has tested what happens when the app goes to the background. The phase 1 gate checks both on a device (C-0012). After every full relaunch, authorization starts again.
- An attached debugger intercepts exceptions that Wine's own handlers need, so the debugger must detach before the Wine session starts.

## 2. Roles

| Role | Who | Notes |
|---|---|---|
| Enabler | StikDebug, a separate app under AGPL-3.0 | Paneport uses only the convention and the URL scheme described in StikJIT's `INTEGRATION.md`, and never links, embeds or copies StikDebug code. C-0003 section 9 allows this. |
| Broker script | `universal.js`, the script built into StikDebug | Named in the request (section 3 step 2). Paneport does not write, bundle, copy or read it, and relies only on the behavior that `INTEGRATION.md` documents for it: it serves commands 0 and 1 as section 1 describes. |
| App side | The native host, in `src/native/host/jit/` | Requests, maps and verifies the code pool, hands it to the translator, and reports its state through C-0005. |

`INTEGRATION.md` documents the app's side of the convention and the URL, but not the interface that a script uses, which may be documented only in StikDebug's source, so recelilious decided on 2026-11-23 that Paneport names StikDebug's built-in script instead of writing one. The published research summarizes StikDebug's scripts; that summary may be used only for observable behavior, never as a code outline.

No code from StikDebug, its bundled or community scripts (such as `universal.js`), or any other product's JIT script or helper (for example Madeira's, iCube's, Play!'s, LiveContainer's or UTM's) is copied, translated or rewritten into the host or any other part of Paneport (C-0001 section 6). An in-app enabler built on idevice (MIT) would replace StikDebug later; that needs a change to this contract and to C-0004 section 1.

## 3. Sequence

The pool is requested after the user has chosen a game, because each process runs one title (C-0004 section 1).

1. **Know the debugger state.** The host reads two things and reads them again whenever the app returns to the foreground:
   - "debugged since launch", from the code-signing status flag `CS_DEBUGGED`, which XNU never clears once set;
   - "debugger attached now", from the process's traced flag `P_TRACED`, read with `sysctl`.
2. **Ask for JIT.** When the user starts a game, the app opens StikDebug with `stikdebug://enable-jit`, naming StikDebug's built-in script `universal.js` and passing the app's bundle identifier and process identifier (section 1). The Trusted Execution Monitor is active on every target device, so the request always names the script. The host treats an attached debugger as the broker only if this launch opened that URL and `P_TRACED` became set afterwards. Any other debugger, such as Xcode's, is foreign: the state stays `not_debugged` and the host never executes `brk #0xf00d`. No Wine session can start before the state is `ready`.
3. **Request the pool.** When the broker attaches, the state becomes `debugger_attached` and .NET receives a state-change event. .NET then calls `pp_jit_request_pool` with the size from section 4, and the state becomes `requesting`. The host executes `brk #0xf00d`, for commands 1 and 0, only in the `requesting` state and only while a debugger is attached now. It sends command 1 with a NULL address for each region until the pool is complete.
4. **Map it.** For every region the host keeps the executable view and creates a writable alias. The Wine fork's memory manager is the only writer of code: it writes the translator's code and the native code sections of PE images only through the alias, and code runs only from the executable view, so the current protection of a mapping never allows both writing and execution.
5. **Detach.** The host sends command 0, and the broker script detaches the debugger. When command 0 returns, the state becomes `waiting_detach`, and the host waits until `P_TRACED` is clear.
6. **Verify.** With no debugger attached, the host writes a small test routine through the alias into the first page, the last page and one page in every 16 MiB of each region, and runs it from the executable view under the dispatcher's JIT probe route (C-0005 section 4). Any fault means authorization failed.
7. **Hand over.** The host passes the regions to the Wine fork through the Wine bridge (C-0005 section 3). The fork's memory manager allocates every range that runs native code from these regions: the translator's code buffers and the PE images of native machine types, which its loader places there. It gives no other memory execute permission and refuses an executable allocation that the regions cannot serve. Ranges of an image that hold no native code, such as its headers and data sections, stay pool memory: the fork changes their protection where they lie, to readable and writable at most, and never makes them executable again. The fork also asks the system to lower the maximum protection of each range of an image, to read and write for data and to read and execute for code, and logs every refusal.
8. **No growth.** The pool is fixed for the life of the process. If the translator's code cache fills up, it evicts and recompiles inside the pool. The host never asks for more memory after the session has started. A PE image that does not fit fails to load. The fork keeps a part of the pool for images, so that the translator's code cache cannot starve the loader. When a session runs several processes (C-0005 section 2), they use this one pool:
   - **Shares.** The rest of the pool holds the translator's code, and the fork gives each process a share of it. The share sets the size of the process's code buffers and is kept free for it. It is not a cap: a process may use more, within the fixed pool, as long as it takes no room that another process's share still keeps free.
   - **Sizes.** The title's program gets a large share, the Dock host and any other program a medium one, and a helper (C-0005 section 2) a small one. The title's program is the one that the host launches; on the Dock path it is the first program that the Dock host starts that is not a helper. So when the title's program is a launcher, the launcher gets the large share and the game that it starts a medium one.
   - **No room.** When the share meant for a new program does not fit, the program gets a smaller one. When not even the smallest fits, the program is not started, the program that asked for it gets a failure, and the session goes on.
   - **Images.** The part for images is not divided into shares. Each process loads its own copy of every native PE image that it uses, as long as there is room.

Timeouts: if the pool is not complete within 60 seconds of entering `requesting`, or the debugger has not detached within 30 seconds of command 0, the state becomes `failed`.

## 4. Pool size

| Setting | Value |
|---|---|
| Default | 512 MiB |
| Minimum | 256 MiB |
| Maximum | 896 MiB, and never more than one eighth of the memory limit (C-0005 section 2) at the time of the request |
| Per-title override | `jitPoolMiB` in the title's compatibility entry (C-0008), clamped to the minimum and maximum |

If the memory limit allows less than the minimum, the state becomes `failed`. The whole pool counts against the memory limit once it is authorized.

Shipped emulators use 64 to 288 MB. The default and the maximum above are Paneport's own choice, following a Windows-games project that measured authorization at about 2.0 s for 256 MiB, 2.5 s for 512 MiB and 3.1 to 3.3 s for 896 MiB. recelilious set these values on 2026-10-28, and the phase 1 gate confirms or corrects them (C-0012).

## 5. States

The host reports one of these states, the enum `pp_jit_state_t`, through `pp_jit_get_state` and the event callback.

| State | Meaning | What the user sees |
|---|---|---|
| `not_debugged` | No debugger is attached (`P_TRACED` is clear), or only a foreign one is. | The JIT setup screen. |
| `debugger_attached` | The broker that this launch asked for is attached; no pool has been requested yet. | A progress indicator. |
| `requesting` | The pool is being requested. | A progress indicator. |
| `waiting_detach` | The pool is mapped; the debugger is detaching. | A short wait message. |
| `verifying` | The probe is running with no debugger attached. | A progress indicator. |
| `ready` | The pool is authorized and verified. | Nothing; the game starts. |
| `failed` | A request, the detach, the probe or a timeout failed. | The reason and the advice to relaunch the app and enable JIT again. |

Leaving `failed` always needs a relaunch.

## 6. Keeping up with iOS releases

- `compat/ios-builds.json`, validated by `compat/schema/ios-builds.schema.json`, lists the iOS builds on which this protocol has been verified. Each entry holds the iOS version and build, the device model identifier and the path of its evidence record (C-0012). The list ships in the app.
- On an iOS build that is not on the list, the app warns but does not refuse to run.
- Any change Apple makes to this mechanism is handled by a change to this contract first.

## 7. Safety

- The app sends only commands 0 and 1, only in the `requesting` state and only while a debugger is attached now (section 3). The script that serves them is StikDebug's: Paneport does not write, review or ship it, so it cannot guarantee that the script performs no other operation or that it acts only on Paneport's process. It relies on the behavior that `INTEGRATION.md` documents for the script, and the device acceptance checks the result (C-0012). A StikDebug update can change the script, so every evidence record names StikDebug's version (C-0012 section 4).
- Pairing files are never committed (C-0002 section 6).

## Change log

| Version | Date | Notes |
|---|---|---|
| 0.1 | 2026-10-28 | First draft |
| 1.0 | 2026-10-28 | Accepted by recelilious |
| 1.1 | 2026-11-23 | Accepted by recelilious, together with C-0003 1.9, C-0004 1.2, C-0009 1.3 and C-0010 1.2. Comes from stage M3.1: StikJIT's `INTEGRATION.md` documents the app's side of the convention and the URL, but not the interface that a broker script uses, and recelilious decided on 2026-11-23 that Paneport names StikDebug's built-in `universal.js` in its request and writes no script of its own. Sections 1, 2 and 3 say so, and section 7 states what Paneport no longer guarantees about the script. |
| 1.2 | 2026-11-30 | Accepted by recelilious, together with C-0005 1.2. Comes from stage M4.4. Section 3 steps 4, 7 and 8: the Wine fork's memory manager allocates from the pool both the translator's code and the native code of PE images, and is the only writer of the pool; ranges without native code may be replaced by ordinary memory; a part of the pool is kept for images. |
| 1.3 | 2026-12-10 | Accepted by recelilious, together with C-0005 1.4 and C-0012 1.1. Comes from stage L4 and from recelilious's decision of 2026-12-09 for layout D2. Section 1 adds what the device tests of 2026-12-09 found about the prepared regions. Section 3 step 4: the fork is the only writer of code, and the current protection of a mapping never allows both writing and execution. Step 7: the ranges of an image without native code stay pool memory, readable and writable at most and never executable again, and the fork asks to lower the maximum protection of each range of an image. |
| 1.4 | 2026-12-23 | Accepted by recelilious, together with C-0004 1.7 and C-0005 1.7. Comes from stage M8.1 (S8.1.4) and from recelilious's answer of 2026-12-21 to question Q4 (`docs/design/pseudo-processes.md` sections 9 and 13). Section 3 step 8 says how the processes of a session use the one pool: each gets a share of the room for translated code, by the kind of program; a program for which not even the smallest share fits is not started; and the part for images is not divided. The pool's size and the rule that it never grows do not change. The code comes with stage S8.1.4. |

<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# guest/dockhost

The Dock host (C-0007 section 6): the headless host that lets Valve's own client code run inside the Wine session. The program loads the client library that the app put into the prefix, but only a build that it knows, signs it in with the player's token, asks for the license and lets it launch the title. The table of the builds that it knows is empty until the iPhone has confirmed an interface record, so in the app it refuses every library. [dock-host.md](../../../docs/design/dock-host.md) section 7 describes it.

| File | What it holds |
|---|---|
| `main.c` | The program's entry. Built three times: for `dockhost.exe`, for the device test build, and for the test build with the parts of [tests/win32/dockhost](../../../tests/win32/dockhost) |
| `arguments.c`, `arguments.h` | The command line: `--app`, `--client` and `--prepare` |
| `exit_codes.h` | The exit codes, the only report of the program that ships |
| `steps.c`, `steps.h` | The steps in their order and the time limits of the program that ships |
| `payload.c`, `payload.h` | Takes the token's payload apart: the account's name and the refresh token, where they lie |
| `try.c`, `try.h` | The modes `--try`, `--second-round` and `--third-round` of the device test build: their arguments, the load, the first round of [dock-host.md](../../../docs/design/dock-host.md) section 7.5, and the end. Only the third takes a token. The program that ships holds none of the modes, and nothing of the files down to `report.c` |
| `round.c`, `round.h` | What the second and the third round share: the one way to a function of an object, the messages, the verdicts, every step up to the last answer that needs no account, and the shutdown |
| `second_round.c`, `second_round.h` | The second round, a session without an account (section 7.6) |
| `third_round.c`, `third_round.h` | The third round, the sign-in with the player's account (section 7.7). The end of the file holds its whole order |
| `token_id.c`, `token_id.h` | Reads the account's ID from the token |
| `round_entries.h` | The positions that both rounds call and the events that they know, by the IDs of the [interface record](../../../docs/design/dock-interfaces.md). A test compares them with it |
| `account_entries.h` | The positions that the third round calls beyond those, with the same test |
| `object_check.c`, `object_check.h` | The guard before a call through an object of the library: it compares addresses and calls nothing |
| `candidate.c`, `candidate.h` | The candidate port of the first round: find three exports, get the client object, check its table, shut it down |
| `candidate_names.c` | The names that the rounds ask for, from the interface record. The device test build alone links it; the test program has names of our own |
| `report.c`, `report.h` | The lines that a round writes, whose three forms sections 7.5 to 7.7 define |
| `faults.c`, `faults.h` | The handler of the first and the second round that reports each fault of the process as it happens, with the module that it lies in (section 7.5). The third round sets none up |
| `watch.c`, `watch.h` | The end of the program through `TerminateProcess`: by a thread of its own when a step takes too long, and by the main thread after the last step. The thread also overwrites the token when the session ends, and limits what follows |
| `session_end.c`, `session_end.h` | The event that tells the program that the session ends: a call to the Wine fork's ntdll. ([dock-host.md](../../../docs/design/dock-host.md) section 7.4) |
| `guard.c`, `guard.h` | The program's one token buffer, and the callbacks that overwrite it when the library ends the process by a fault or through `ExitProcess` |
| `token.c`, `token.h` | What the token's buffer looks like, and the port through which the token comes: the export of the Wine fork's ntdll |
| `library.c`, `library.h` | The check of `steamclient64.dll` and its load |
| `records.c`, `records.h` | The table of the supported libraries. The program that ships has an empty one |
| `client_port.h` | The functions through which the steps talk to the library. Each record names an implementation |
| `sha256.c`, `sha256.h` | SHA-256, so that no further system library runs beside the token |
| `observer.h` | What the test build hears of a run. The program that ships has none and prints nothing |
| `client-pins.json` | The pins of the supported Valve client builds: for each build the served package files, with their byte size and SHA-256 hash, the same for the library `steamclient64.dll` inside them, and the SHA-256 hash of the list of all unpacked files. It ships inside `Paneport.Core` as an embedded resource, and the app never downloads it. It lists no build yet. |

## Building and testing

`eng/mac/build-dockhost.sh` needs `LLVM_MINGW`, the folder of the pinned llvm-mingw. It builds `dockhost.exe`, `dockhost_try.exe`, `dockhost_test.exe` and `dockhost_unit.exe` into `build/dockhost/x86_64/` and checks the program that ships; with `--product` it builds and checks that one alone, for the main app, with `--try` the variant that the device test flavor bundles in its place, and with both options the two. It runs on macOS, and on Windows in Git Bash.

The `runtime` job runs the cases `tests/runtime/cases/dockhost_*.json` under Wine. On Windows they run without it:

```bash
eng/mac/build-dockhost.sh
dotnet run tools/RunDockHostCases.cs
```

## The pins

Adding a build to `client-pins.json` is a reviewed change with an evidence record (C-0007 section 6). The format, the rules that make the app refuse the whole table, and the facts that are still unconfirmed are in [dock-host.md](../../../docs/design/dock-host.md) section 2.

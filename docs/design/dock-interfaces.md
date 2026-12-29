# Interfaces of Valve's Steam Client

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-22T17:01Z |

Back to the [design index](README.md).

This is the interface record that C-0007 section 6 allows. It lists what the Dock host ([dock-host.md](dock-host.md)) has to know about Valve's client library to call it: exported names, the place of each function in its interface, parameters, results and numbers.

**Every entry is a candidate. Nothing here is established** until a test build on the iPhone has confirmed it on the pinned client build. Whoever writes the Dock host works from this file and never opens the project that it was read from.

What the first round on the iPhone needs is complete in section 6, with the tests T1 to T3 of section 14. The other sections serve the later rounds. The weakest part is the preparation of a CEG title (section 10).

## 1. How to read an entry

### 1.1 The columns

| Column | What it says |
|---|---|
| ID | A short name of ours for the entry, so that code, tests and evidence can point at it |
| Position | The place in the interface's table of functions, counted from 0 |
| Parameters, result | Kinds and widths in our own words, without the object itself, which is always the first argument |
| File | The number of the file in section 16 that the fact comes from, always at the commit of section 2.1 |
| Status | See section 1.2 |
| Risk | See section 1.3 |
| Doubt | The grade of section 3.4 |
| Test | The step of section 14 that confirms it |

The letter of an ID names the interface: X exported functions, N names to ask by, C the client object, H its utilities, U the user, A the app manager, I app information, D the one function that holds updates back, K cloud saves, E events, B blocks of memory.

A number whose width is not given has 32 bits, also when it is a result. "Yes or no" as a result means one byte: 0 is no, anything else is yes. Only that byte of the register counts (section 3.3).

### 1.2 The status of an entry

| Status | Meaning |
|---|---|
| Candidate | Read in the source, not tried. Every entry starts here |
| Confirmed | An evidence record of a run on the iPhone names the entry, the build, and the size and SHA-256 of the library |
| Refuted | A run showed something else. The entry stays, with what was seen |

### 1.3 Risk levels

| Level | What the call can do, also if the entry is wrong |
|---|---|
| R0 | Nothing: it only looks up a name |
| R1 | It calls some function of a client that knows no account, and is meant to change nothing |
| R2 | It changes the state of a client that knows no account |
| R3 | A token or an account is in play, and the call is meant to read only |
| R4 | A token or an account is in play, and the call hands the token over or changes something at Valve or on the disk |

## 2. The source

### 2.1 What was read

| | |
|---|---|
| Project | OpenSteamClient/OpenSteamworks, <https://github.com/OpenSteamClient/OpenSteamworks> |
| Commit | `d0abbe85f4b8314607836e1c588bb48813f642a4` of 2026-09-23, on `master` |
| Folders | `OpenSteamworks` and `OpenSteamworks.Data`. Each holds a license file with the MIT license, both with the same text |
| Read on | 2026-12-22 |

The commit was fixed before the first file was opened. C-0007 section 6 wants the design document to name it, and dock-host.md section 9 does.

### 2.2 What was not read

The Claude session that wrote this record is the reader of C-0007 section 6. It opened no other folder, commit or fork of the project, no project that it credits and no package that it uses. The copy was fetched in a way that brings no file of another folder or commit. The session opened none of the other sources that C-0007 section 6 closes: madeira-dock, Madeira, SteamRE/open-steamworks, their forks, the Steam helper of Valve's Proton, and the headers of the Steamworks SDK. It opened no file of `docs/research`. No other session or agent took part in the reading. The reader writes no code of the Dock host and no line of its design.

Of this repository it read the contracts, `dock-host.md` with its section 9.4, and `client-pins.json`. An earlier version of `dock-host.md`, which it read too, named a file for library folders whose source is closed by now. This record takes nothing from it. The public pages that it used are these:

- Valve's web documentation without an account: "steam_api.h", "ISteamUtils" and "ISteamUser", below <https://partner.steamgames.com/doc/api/>, for numbers and events that Valve itself publishes.
- Microsoft, "x64 calling convention", <https://learn.microsoft.com/en-us/cpp/build/x64-calling-convention>.
- "Itanium C++ ABI", <https://itanium-cxx-abi.github.io/cxx-abi/abi.html>, sections 2.5.2 and 3.1.3.1. Compilers for Linux follow it.
- LLVM at commit `2c7cc1d1f9385ce431d9de8908bf19cf3b60bc67`, <https://github.com/llvm/llvm-project>, `clang/lib/AST/VTableBuilder.cpp` and `clang/lib/CodeGen/MicrosoftCXXABI.cpp`, for how Microsoft's layout differs from it.
- RFC 7515 and RFC 7519, <https://www.rfc-editor.org/rfc/rfc7519>, for the form of the token.

### 2.3 How facts were taken over

- **Exact names stand here only where the library compares them:** the three exported functions and the text that the first of them expects. Every other function is described by what it does, in our words, with its position. The project's names for functions, types and constants were left where they are.
- **Positions.** In every file but the client object's, the source numbers the functions from 1, in the order in which they stand and without a gap. The position here is that number less one. That number 1 is the first place in the table is an inference: the tool that turns the numbers into calls lies in a folder that this session may not open. The client object's file has no numbers and is kept by hand, so there the position is the order in the file.
- **Whether the project uses a function itself** was looked up for each entry, because its author would have noticed a call that fails.
- **Numbers that Valve publishes too** were compared with Valve's pages, and every value that this record takes over agrees (sections 7.3, 7.5 and 9).
- This record holds no code, no comment and no declaration of the project.

## 3. What is doubtful

### 3.1 Where the project's own data comes from

The project does not say how its data was won. Its license names one person as the copyright holder. Its interface files say that a tool wrote them in part and that people then corrected types and names. A few files say that the tool gives nothing for their interface, and one (file 51) mentions a tool for analyzing programs. So part of the data was most likely taken from Valve's client itself, by means that the project does not describe. Whether it also took over data that older projects had gathered on the same interfaces, such as those that C-0007 section 6 closes, is not said, and this session could not check it without opening them. The MIT license can cover only what the project's authors were free to give. That is why this record takes facts and nothing else. What remains is the legal risk of C-0007 section 8, which recelilious has accepted for the Dock host.

### 3.2 Its age against today's client

The project names the build of Valve's client that its numbers were made for: 1745623383 (file 11). Valve's version numbers seem to be the time of the build in Unix seconds (dock-host.md section 2.4), and then that is 2025-04-25. The version in Valve's manifest, as the M8.2 session read it on 2026-12-22, is about 600 days later.

- A function that Valve added or took out since then moves every later function of the same interface. So a low position is safer than a high one.
- Only the client object is asked for by a name with a version. The other interfaces come from it by position, and nothing announces a change in them. The project warns that with a client of another build the wrong functions get called, and it does not check (file 20).
- Only one commit could be read, so this record cannot say how often positions moved in the past.

**This doubt lies on every entry, and the grades of section 3.4 do not repeat it.** Section 14.3 shows how a call with a known answer settles it for all lower positions of the same interface at once.

### 3.3 The Linux client and the 64-bit Windows client

The Dock host loads the 64-bit Windows library. The numbers of the project seem to come from the 32-bit Linux one: several labels count an address as 4 bytes (files 5 and 7), and one function places the hidden address of a result as Linux does (file 50). The project itself runs on 64-bit Windows and 64-bit Linux and treats the positions as equal on both, with the exceptions in this table.

| What differs | What it means here | Source |
|---|---|---|
| Functions of the same name in one class: Microsoft's compiler puts them together at the place of the first, in reverse order | Such neighbors may be swapped on Windows: positions 77 and 78 of the user, 23 and 24 of the app manager. This record uses none of them, and no other position moves, because in these files they always stand side by side. A pair that the project has renamed would not be seen | LLVM |
| A virtual destructor takes two places on Linux and one on Windows | In the client object they stand at 80 and 81, behind everything that is used here. The other interfaces of this record list none | LLVM, Itanium C++ ABI, file 3 |
| A result that is an object of a class comes back through a hidden address. On Windows this is so for every such result of a class's function, even one of 8 bytes, and the object comes before the hidden address. On Linux the hidden address comes first | Functions with such a result are left out: positions 10 and 132 of the user | LLVM, Itanium C++ ABI |
| Addresses have 8 bytes instead of 4 | The message block has 24 bytes (section 7.2) | Files 24, 2 |
| The project packs blocks to 8 bytes on Windows and to 4 elsewhere | The layouts below are those for 8. Where a 64-bit ID stands in a block, its place is uncertain, and the row says so | File 2 |
| The upper bits of a register that returns a small value are undefined | A yes or no is read from the lowest byte only | Microsoft |
| A 64-bit ID that is passed by value | It travels like a 64-bit number, as a block of 8 bytes does. This holds only if Valve's class for it has no copy constructor of its own, which the source cannot show | Microsoft. The condition is general knowledge of its compiler |

### 3.4 Grades of doubt

| Grade | When |
|---|---|
| Low | The project's own code makes this call or reads this event, and the source marks nothing in it as uncertain. For a number: Valve publishes the same one |
| Medium | One of the two is missing |
| High | Both are missing, or the source contradicts itself, or the meaning is this session's inference |

The grades compare the entries with each other, for the build that the project was made for. They say nothing about section 3.2.

## 4. The build this record is for

`src/guest/dockhost/client-pins.json` lists no build today (dock-host.md section 2.7), so no entry is tied to a build yet. When a candidate pin is chosen, this section names its version, and the size and SHA-256 of `steamclient64.dll`. A second build gets a status of its own for every entry.

## 5. What the Dock host needs, and where it stands

The needs are those of dock-host.md section 9.2, the steps those of its section 4.3, and the codes those of its section 6.

| Need | Step | Exit codes that hang on it | Section here | State |
|---|---|---|---|---|
| 1. A client object from the library | 3 | 68, 69, 78 | 6 | Candidates for all of it |
| 2. A user session without `steam.exe` | 4 | 69 | 7 | Candidates for all of it |
| 3. The refresh token, what goes with it, and the answer | 4 | 70, 71, 73 | 8 | Candidates for all of it. By the source, the account's name goes with the token |
| 4. Whether the account may run an app, and when the answer is final | 5 | 72, 79 | 9 | Candidates. When it is final is partly an inference |
| 5. The preparation of CEG files, its progress and result | 6 | 74, 80 | 10 | Two uncertain functions. Meaning of their numbers unknown |
| 6. The library folder, the app manifest, and no update by the client | 7 | 75 | 11 | Candidates for the folder and against updates. Nothing on the manifest's fields |
| 7. The launch, how a running title is recognized, and how the title finds the client | 7, 8 | 73, 75, 76 | 12 | Candidates. How the title finds the client is known in part |
| 8. Signing off and shutting down | after 8 | none | 13 | Candidates |

Questions that cut across all of them:

| Question | Answer |
|---|---|
| How do answers and events arrive? | The caller fetches them, one at a time, and frees each one (section 7.2) |
| Which thread may call? | One thread for everything is the safest reading. The project says that its sign-in must not be called from several threads (file 15) |
| Which calls may block? | Not in the source |
| How is text passed? | As UTF-8 that ends in a zero byte. The project has functions that free a text after a call (file 21), but the code that uses them lies in a closed folder. So it is likely, not certain, that the library keeps no address of a text. A function that gives text returns an address of its own or fills a buffer whose size it is told |
| What does the library expect a user interface to answer? | Not in the source (section 15) |
| Which program files does the client write itself? | Not in the source. T1, T4 and T6 list new files |

## 6. Loading, the client object and shutting it down

This section is all that the first round needs.

### 6.1 Exported functions

All three use the C calling convention, which on 64-bit Windows is the usual one.

| ID | Exported name | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|
| X1 | `CreateInterface` | 1. Address of the name of section 6.2. 2. Address of a 32-bit number that takes a failure code. The project sets it to 0 before the call and only prints it, so its values are unknown | Address of an object, 0 if there is none | 1 | Candidate | R0 to find, R1 to call | Low | T1, T2 |
| X2 | `Steam_BGetCallback` | 1. Pipe number, 32 bits. 2. Address of a message block (B1), which the library fills | Yes if there was a message | 1 | Candidate | R0 to find, R1 to call | Low | T1, T4 |
| X3 | `Steam_FreeLastCallback` | 1. Pipe number, 32 bits | None | 1 | Candidate | R0 to find, R1 to call | Low | T1, T4 |

The project loads the library by the path of its file, looks up the three names, and stops if one is missing (file 1).

**Companion libraries.** On Windows the client's logging lies in `tier0_s64.dll`, to which the client library is linked dynamically (file 22). So this file has to lie beside it. The source names no other companion. T1 shows whether the loader misses one.

### 6.2 Names of interfaces

| ID | Name to ask by | What it gives | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|
| N1 | `CLIENTENGINE_INTERFACE_VERSION005` | The client object | 2 | Candidate | R1 | Low | T2 |

This is the only name that the Dock host passes. Every other interface comes from the client object by position (file 3). The digits at the end look like a version. If Valve has changed the client object since, the library may no longer know the name and return 0. This record has no second name to try.

### 6.3 The function of the client object that ends it

The first 8 bytes of an interface object are the address of its table of functions (file 21). The function at position p is the entry p of that table, 8 bytes each. The object's address is the first argument of every call.

| ID | Function | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| C1 | Ends the client if no pipe is open any more | 49 | None | Yes if it ended | 1, 3 | Candidate | R1 | Medium | T3 |

**For the position:** the project calls C1 at the end of every run (file 1), and the interfaces that it takes from later positions work in its own code (positions 58 and 72 of the client object). **Against it:** the project ignores the answer, so a wrong position could have gone unnoticed, and this file has no numbers. That is why the grade is not low.

**If it is wrong by one:** position 48 takes no argument either and seems to write something out before files are checked. Position 50 gives an interface and expects a user number and a pipe number. Neither is known to touch an account.

### 6.4 The first round in order

1. Load the library and find X1, X2 and X3 (T1).
2. Call X1 with N1 (T2).
3. Call C1 on the object (T3).
4. End the process.

No pipe and no user is made in this round. X2 and X3 are found and not called. Nobody signs in, and no token is in the process.

**What C1 answers here is not known.** The project calls it only after it has closed its pipe, and does not look at the answer. So both answers pass, and T3 writes the byte down.

**Unloading.** The project unloads the library after C1 (file 1). If a thread of the library still runs then, unloading takes its code away. So the end of the process is the safer end, and unloading is a try of its own after T3 has passed.

## 7. A user session, and how events arrive

### 7.1 The session

The source knows two ways (files 12, 20). One joins a client that already runs. The other makes the calling process the running client itself, and no `steam.exe` takes part in it. The Dock host needs the second.

| ID | Function of the client object | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| C2 | Makes a new user session and a pipe to it | 2 | Address of a 32-bit pipe number, which it fills | User number, 32 bits. A 0 in either number is a failure | 3, 12 | Candidate | R2 | Low | T4 |
| C3 | Gives the user interface (U) | 8 | User number, pipe number | Address of the interface | 3, 12 | Candidate | R1 | Low | T4 |
| C4 | Gives the utilities (H) | 14 | Pipe number only | As C3 | 3, 12 | Candidate | R1 | Low | T4 |
| C5 | Gives the app information (I) | 17 | User number, pipe number | As C3 | 3, 12 | Candidate | R1 | Low | T4 |
| C6 | Gives the cloud saves (K) | 24 | User number, pipe number | As C3 | 3, 12 | Candidate | R1 | Low | T4 |
| C7 | Gives the app manager (A) | 43 | User number, pipe number | As C3 | 3, 12 | Candidate | R1 | Low | T4 |
| C8 | Gives the interface that holds updates back (D) | 67 | User number, pipe number | As C3 | 3, 12 | Candidate | R1 | Low | None, see section 11.3 |
| C9 | Lets the client do one round of its own work | 19 | None | None | 3, 13 | Candidate | R1 | Low | T4 |
| C10 | Do this user and this pipe belong together? | 7 | **Pipe number, user number** | Yes or no | 3 | Candidate | R1 | Medium | T4 |
| C11 | Gives the name of a universe | 12 | Universe number, 32 bits. 1 is the public one | Address of a text | 3 | Candidate | R1 | Medium | T4 |
| C12 | Releases the user session | 6 | **Pipe number, user number** | None | 3, 12 | Candidate | R2 | Low | T4 |
| C13 | Closes the pipe | 1 | Pipe number | Yes or no | 3, 12 | Candidate | R2 | Low | T4 |

**Mind the order of the two numbers.** The functions that give an interface take the user first. C10 and C12 take the pipe first. Both numbers are 32 bits wide and signed (file 23).

**The order of a session** in the source (files 12, 1): C2, then all interfaces, then the event loop, then the sign-in. At the end C12, C13, C1, and the library is unloaded.

Only when its caller wants to act as the client's own user interface does the project also tell the client so through three of the utilities. The Dock host is no user interface, so they are left out here.

### 7.2 Fetching events

**B1, the message block** (file 24), 24 bytes on 64-bit Windows:

| Offset | Width | What it holds |
|---|---|---|
| 0 | 32 bits | User number |
| 4 | 32 bits | Number of the event |
| 8 | 64 bits | Address of the event's data |
| 16 | 32 bits | Size of the data in bytes |

The block ends with 4 unused bytes. Its layout has the status Candidate, the risk R1, the doubt Low and the test T4.

**The loop** (file 13): C9 once, then X2. If it says yes, the data is read, and only then X3 is called, once for each message. This repeats until X2 says no, and then the project waits about 15 ms. The data most likely belongs to the library, so nothing may point at it after X3.

The source ties C9 to the events of the client's browser surface, and says that calling it too often leads to odd waiting times in the client's `connection_log.txt`. Whether a client without that surface needs C9 at all is open. In each round the project also runs a function of the interface for game controllers. The tool gives no positions for that interface, so this record cannot name it, and whether it matters here is open.

**Calls that answer later.** Some functions return a call number of 64 bits, and the result follows as an event. The project holds its loop while it makes such a call, so that the answer cannot pass by unseen (files 13, 14). A program that makes every call and fetches every event on one thread gets the same without a lock.

| ID | Function of the utilities | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| H1 | Is this call done? | 22 | Call number, 64 bits. Address of a byte that says whether it failed | Yes or no | 6, 14 | Candidate | R1 | Medium | T8 |
| H2 | Why did it fail? | 23 | Call number | A 32-bit number: -1 it did not, 0 the client is gone, 1 the network, 2 no such call, 3 another event was expected | 6, 14, 27 | Candidate | R1 | Medium | T8 |
| H3 | Fetches the result | 24 | Call number. Address of a buffer. Its size, 32 bits. The number of the expected event, 32 bits. Address of a byte that says whether it failed | Yes or no | 6, 14 | Candidate | R1 | Medium | T8 |
| H4 | Gives the folder that the client takes for its own | 0 | None | Address of a text | 6 | Candidate | R1 | Medium | T4 |
| H5 | Gives the number of the client's build | 33 | None | 64 bits | 6 | Candidate | R1 | Medium | T4 |

The source marks the parameters of H1 to H3 as uncertain, but its own code uses all three. The order (file 14): H1, and if it says no, wait for E4 with the same call number. Then H3 with the event number and the size that E4 names. If a failure byte is set, H2 gives the reason.

### 7.3 Events that the Dock host reads

Offsets are in bytes. All numbers have 32 bits unless the row says otherwise.

| ID | Number | Size | Layout | What it says | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| E1 | 101 | 0 | No data | The client is connected to Steam | 28 | Candidate | R1 | Medium | T6 |
| E2 | 102 | 8 | 0: result number. 4: one byte, yes if it keeps trying | A connection or a sign-in failed | 29, 15 | Candidate | R1 | Low | T6 |
| E3 | 103 | 4 | 0: result number | The connection to Steam ended | 30, 15 | Candidate | R1 | Low | T6 |
| E4 | 703 | 16 | 0: call number, 64 bits. 8: number of the event that holds the result. 12: its size | A call that answers later is done | 31, 14 | Candidate | R1 | Low | T8 |
| E5 | 1020087 | 10 | Ten single bytes. 6: connected to Steam's servers. 8: the app information is there. The others are unknown | The state after a sign-in. It comes more than once, and the sign-in is complete when bytes 6 and 8 are both 1 | 32, 15 | Candidate | R3 | Low | T6 |
| E6 | 1020094 | 264 | 0: one byte, yes if all are to be read again. 4: count. 8: up to 64 app IDs | Licenses changed | 33 | Candidate | R3 | Medium | T7 |
| E7 | 1270006 | 16 | 0: app ID. 4: old state. 8: new state. 12: app error | The state of an app changed (section 11.2) | 34, 9 | Candidate | R1 | Low | T5, T8 |
| E8 | 1270010 | 12 | 0: app ID. 4: old update state. 8: new update state | An update of an app went on (section 11.2) | 35 | Candidate | R1 | Medium | T8 |
| E9 | 1270027 | 524 or 528 | 0: game ID, 64 bits. 8: app error. 12: 512 bytes of text | The result of a launch (section 12) | 36, 16 | Candidate | R4 | Low | T8 |
| E10 | 1020030 | 20 | 0: process ID. 4: four unknown numbers of 16 bits. 12: one byte, yes if it ended. 16: unknown | A process of a title started or ended | 37 | Candidate | R3 | Medium | T8 |
| E11 | 1020078 | 12 | 0: process ID. 4: app ID. 8: unknown | A process of an app started | 38 | Candidate | R3 | Medium | T8 |
| E12 | 1280025 | 4 | 0: app ID | Another app is downloading now | 39 | Candidate | R3 | Medium | T8 |
| E13 | 1280031 | 4 | 0: folder number | The library folders changed | 40 | Candidate | R1 | Medium | T5 |
| E14 | 1080003 | 84 or 88 | 0: app ID. 4: the owner's ID, 64 bits. 12: seconds left. 16: 65 bytes of text | A borrowed title must stop | 41 | Candidate | R3 | Medium | None: family sharing is not supported at first (C-0007 section 7) |

- Valve's public pages ("ISteamUser", "ISteamUtils") describe E1 to E4 with the same fields. This session saw no event numbers there. The numbers of H2 agree with "ISteamUtils".
- **E9 and E14** hold a 64-bit ID, and the project counts it as if it needed no alignment. If Valve's ID is aligned like a 64-bit number, E9 has 528 bytes instead of 524 with the same offsets, and in E14 everything after the app ID moves up by 4. So the size for H3 comes from E4, not from this table.
- **E10 and E11** hold a process ID and no path. E10 holds no app ID.
- The text in E9 and E14 may hold something personal, such as a path or a name. It must not go into a log.
- The client sends many other events. An event with an unknown number is freed with X3 and ignored.

### 7.4 When a message has an unexpected size

The size in B1 is the check of a layout at no cost: an event of this table whose size differs refutes its layout, and its data is then not read.

### 7.5 Result numbers

The numbers of E2, E3 and of U2 in section 8. All of them up to 108 agree with Valve's public list ("steam_api.h"). Those above 108 stand in the project only.

| Group | Numbers |
|---|---|
| Good | 1 |
| Not signed in, or the token or the account is refused | 5 invalid password or ticket, 15 access denied, 17 banned, 18 no such account, 21 not signed in, 27 expired, 43 account disabled, 65 wrong code, 71 code expired, 73 account locked, 126 the saved sign-in is not valid |
| Steam Guard asks for something | 63 and 66 a code by mail, 85 a code from the authenticator, 88 that code was wrong |
| Signed in somewhere else | 6 and 50, and 34 this session was replaced |
| No connection, or Steam is busy | 3 no connection, 16 timed out, 20 service not available, 35 connecting failed, 48 try another server |
| Too many tries | 84, 87 |
| Something else has to happen first | 118 the terms must be accepted, 119 this client is no longer supported |
| Other | 2 a failure without a reason, 22 still pending, 81 files that were sent to the CEG server are not valid |

File 42 holds them. Status Candidate, risk R1, doubt Low up to 108 and Medium above, test T6.

## 8. Signing in with the refresh token

| ID | Function of the user | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| U1 | Takes the token for the next sign-in | 56 | 1. Address of the token's text. 2. Address of the **account name's** text | None | 4, 15 | Candidate | R4 | Low | T6 |
| U2 | Starts the sign-in | 1 | The account's ID, 64 bits, by value | Result number. 1 means that it was started, not that it succeeded | 4, 15 | Candidate | R4 | Low | T6 |
| U3 | Is somebody signed in? | 4 | None | Yes or no | 4, 15 | Candidate | R1 | Low | T4, T6 |
| U4 | The state of the sign-in | 5 | None | A 32-bit number: 0 off, 1 connecting, 2 connected, 3 signing in, 4 signed in, 5 signing off | 4, 43 | Candidate | R1 | Medium | T4, T6 |
| U5 | Is the client connected to Steam? | 6 | None | Yes or no | 4, 15 | Candidate | R1 | Low | T4, T6 |
| U6 | Is it still trying to sign in? | 9 | None | Yes or no | 4 | Candidate | R1 | Medium | T6 |
| U7 | Must the user accept terms at the next sign-in? | 137 | None | Yes or no | 4 | Candidate | R3 | Medium | T6 |
| U8 | Is the account locked? | 222 | None | Yes or no | 4 | Candidate | R4 | Medium | None, see below |
| U9 | Does another session of the account play? | 220 | Address of a 32-bit number that takes an account number | Yes or no | 4 | Candidate | R4 | Medium | None, see below |

**The order in the source** (file 15):

1. Both texts are there and not empty. The token is a refresh token, never an access token.
2. The account's ID comes from the token itself. A token has three parts with dots between them. The middle part is base64url without padding (RFC 7515) and holds JSON, and its field `sub` is the ID in decimal digits.
3. U3 says no.
4. U1, then U2. If U2 does not give 1, the sign-in has failed with that result number.
5. It has succeeded when E5 comes with bytes 6 and 8 set.
6. It has failed when E2 or E3 comes before that, with a result number. The project ends its try at the first of them, also when E2 says that the client keeps trying.

There is no time limit in the source, so the 90 s of dock-host.md section 4.3 stand alone.

**By the source, the account's name goes with the token.** A name is personal, and no argument of `dockhost.exe` may be (dock-host.md section 7.1). So the name and the token take the token's way together, as one secret (dock-host.md section 5, C-0005 section 2).

**The library's own copy.** The source does not say whether the library copies the token inside U1. What the project does with its own text speaks for a copy, without proving it (section 5). T6 overwrites the buffer only after the answer in its first run and right after U1 in its second.

**U8 and U9 stand on either side of position 221,** which ends the game that another session of the account plays (section 14.5). A shift by one place reaches it, and this record has no call with a known answer above 222 that would rule the shift out. So no test calls them, and the Dock host can do without both: a locked account shows as result 73, and a game elsewhere as app error 35.

**Playing elsewhere** is not a sign-in result. It shows as app error 35 of a launch (section 12). The results 6, 34 and 50 speak of a second sign-in, not of a game.

**If the position of U1 is wrong,** another function gets the token as its text and may write it to a file or a log. So T4 must have confirmed a later position of the same interface before any call gets a token. The second round does so in a process of its own, in which no token is (section 14.3). In the third round T4 runs again, and the token already waits in the program's own buffer then. It is given to no call before U1, and it is overwritten when T4 ends the round.

## 9. The license

| ID | Function | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| U10 | User: does the account have this app? | 181 | App ID, 32 bits | Yes or no | 4, 15 | Candidate | R3 | Low | T7 |
| U11 | User: which apps does the account have? | 182 | Address of a list of app IDs. Its length, 32 bits. One byte, which the project sets to 1 without saying why | Their number. With no list and the length 0 it only counts | 4, 15 | Candidate | R3 | Low | T7 |
| A1 | App manager: the state of an app in one block | 71 | App ID. Address of the block B2, which it fills | Yes or no | 5, 16 | Candidate | R3 | High | T7 |

**When the answer is final.** Where the project has joined a client that already runs, it reads U11 as soon as E5 says that the sign-in is complete, and waits for nothing else (file 15). So its author found the list there at that moment. E6 tells of later changes. No function is known that says whether all licenses have arrived. So this is an inference: a yes from U10 is final at once, and a no counts only after E5 is complete and a short wait has brought no E6 that changes it.

**B2, the state of an app** (files 25, 5), without gaps:

| Offset | Width | What it holds |
|---|---|---|
| 0 | 32 bits | Release state: 1 not available, 2 before release, 3 preload only, 4 released, 5 disabled |
| 4 | 32 bits | Ownership flags, below |
| 8 | 32 bits | State flags of section 11.2 |
| 12 | 64 bits | ID of the owner |
| 20 | 32 bits | Time of purchase, Unix seconds |
| 24 | 32 bits | Number of the last change |
| 28 to 47 | 5 numbers of 32 bits | Unknown |

The source contradicts itself on the size: the fields of this table add up to 48 bytes, the block's own file says 44, and the label in the interface file counts 36. So some of the unknown numbers may not exist, and an offset may be wrong too. If Valve aligns the owner's ID like a 64-bit number, it lies at 16, and everything after it moves by 4. A test hands over a zeroed buffer of 256 bytes, so that a longer block does no harm. Status Candidate, risk R3, doubt High, test T7.

**Ownership flags** (file 44). Those up to 262144 agree with Valve's public list ("steam_api.h"): 1 owns a license, 2 did not pay, 4 not in this region, 16 not on this platform, 32 borrowed through family sharing, 64 free weekend, 256 a borrowed license is in use, 512 the purchase is pending, 1024 expired, 2048 permanent, 8192 canceled, 65536 a rental that is not started, 131072 a rental. Only in the project: 2097152 a trial with a time limit. Status Candidate, risk R3, doubt Low up to 262144 and Medium above, test T7. The release states stand in the project only: doubt Medium, otherwise the same.

## 10. Preparing a CEG title

**This is the weakest part of the record.** The source has two functions about an app's "custom binaries". That this is the preparation of CEG files is an inference from the words, since CEG makes a program for one user. The project never calls either of them, and marks the parameters of both as uncertain.

| ID | Function of the user | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| U12 | How far is the preparation? | 70 | App ID. Two addresses, each of a 64-bit number that it fills. Unknown meaning, perhaps done and total | A 32-bit number of unknown meaning, perhaps a result number | 4 | Candidate | R3 | High | T9 |
| U13 | Asks for the preparation | 71 | App ID. Two single bytes, each a yes or no of unknown meaning. A 32-bit number of unknown meaning | As U12. Works only in the client's own process, which the Dock host is | 4 | Candidate | R4 | High | T9 |

- **Progress and result.** No event is known for it. U12 has to be asked again and again, if it answers at all.
- **Result 81** of Valve's public list says that files sent to the CEG server are not valid. So a refusal by Valve may arrive as this number.
- **What a title without CEG answers** is unknown.
- **Perhaps nobody has to ask.** The project launches titles without these two functions. Whether the launch (A16) then prepares a CEG title by itself, as it seems to on a PC, is open. T8 on a CEG title would show it, and step 6 of the Dock host would not be needed.

## 11. The library folder, the app manifest and updates

### 11.1 Folders and installed apps

| ID | Function of the app manager | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| A2 | How many library folders are there? | 75 | None | 32 bits | 5, 16 | Candidate | R1 | Low | T4 |
| A3 | The path of a library folder | 76 | Folder number, 32 bits. Address of a buffer. Its size, 32 bits | Length of the text | 5, 16 | Candidate | R1 | Low | T4 |
| A4 | Adds a library folder | 77 | Address of the path's text | Folder number. Below 0 is a failure | 5, 16 | Candidate | R2 | Low | T5 |
| A5 | Reads the library folders again | 83 | None | None | 5 | Candidate | R2 | Medium | T5 |
| A6 | How many apps lie in a folder? | 84 | Folder number | 32 bits | 5, 16 | Candidate | R1 | Low | T5 |
| A7 | Which apps lie in a folder? | 85 | Folder number. Address of a list of app IDs. Its length | Their number. With no list and the length 0 it only counts | 5, 16 | Candidate | R1 | Low | T5 |
| A8 | In which folder does an app lie? | 82 | App ID | Folder number | 5, 16 | Candidate | R1 | Low | T5 |
| A9 | The state of an app | 4 | App ID | Flags of section 11.2 | 5 | Candidate | R1 | Medium | T5 |
| A10 | The install folder of an app | 5 | App ID. Address of a buffer. Its size | Length of the text | 5 | Candidate | R1 | Medium | T5 |
| A11 | Is the client still looking for installed apps? | 17 | None | Yes or no | 5 | Candidate | R1 | Medium | T5 |

**A4 may spare the app a file.** dock-host.md section 4.2 leaves open whether the client needs a file that tells it of the folder. The source names none. A4 adds a folder in the running client, so T5 tries it before anything is written by hand.

**The app manifest.** The source says nothing about its name, its place or its fields. What the client makes of the copied manifest shows only in A6 to A10: the title must appear in the folder, and its state must be "installed" and nothing else.

### 11.2 State numbers

**State of an app** (file 45), flags that add up: 1 not installed, 2 an update is needed, **4 installed**, 8 an update is queued, 16 an update is offered, 32 files are missing, 128 files are damaged, 256 an update runs, 512 it is paused, 1024 it has begun, 2048 being removed, 8192 **the app runs**, 32768 being moved, 65536 being ended, 131072 information is being fetched.

**State of an update** (file 46), flags that add up: 1 running, 4 checking files, 16 reserving space, 32 downloading, 64 staging, 128 verifying, 256 committing, 512 running a script, 1024 stopping.

Status Candidate, risk R1, doubt Medium, tests T5 and T8.

### 11.3 Keeping the client from changing the title

| ID | Function | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| A12 | App manager: switches all downloads on or off | 39 | One byte, 0 for off | Yes or no | 5, 16 | Candidate | R2 | Low | T5 |
| A13 | App manager: are downloads switched on? | 40 | None | Yes or no | 5, 16 | Candidate | R1 | Low | T5 |
| A14 | App manager: how the client updates one app | 49 to set, 48 to read | To set: app ID and a 32-bit number. To read: app ID. The numbers (file 47): 0 as usual, 1 no update, 2 this one first | To set: yes or no. To read: the number | 5 | Candidate | R2 | Medium | T5 |
| A15 | App manager: which app is downloading? | 42 | None | App ID, 0 for none | 5, 9 | Candidate | R1 | Low | T5, T8 |
| D1 | Holds the updates of one app back for a time | 0 | App ID. Seconds, 32 bits | None | 8 | Candidate | R4 | Medium | None, see below |

- **A12** fits C-0007 section 4 best, which says that the Dock host never downloads game content. Whether it holds before the sign-in, and whether it stays off through the sign-in, is not in the source. T5 sets it, and T6 reads A13 again.
- **D1 is in no test.** Its interface comes from C8, and nothing supports the position of C8. If C8 gave another interface, D1 would call the first function of that one, and in the app manager this installs a title. A12 does what the Dock host needs.
- **A14 with 1** may mean "only when the title is launched" and not "never". The source has only a name for it. So it is no protection until T8 has shown what a launch does.
- **What the client does with a title that it finds out of date,** and whether it refuses the launch then, is open. App error 19 (section 12) suggests that it refuses.

## 12. The launch

| ID | Function | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| A16 | App manager: launches a title | 2 | 1. **Address** of a game ID of 64 bits. 2. Launch option, 32 bits. 3. What it was launched from, 32 bits. 4. Address of a text, which the project leaves empty | Call number, 64 bits. The result is E9 | 5, 16 | Candidate | R4 | Low | T8 |
| A17 | App manager: ends a title | 3 | App ID. One byte, yes for by force | Yes or no | 5, 16 | Candidate | R4 | Low | None: the app ends the session |
| I1 | App information: which launch options fit this computer? | 4 | App ID. Address of a list of 32-bit numbers. Its length | Their number, also if the list is too short | 7, 17 | Candidate | R3 | Low | T8 |
| I2 | App information: one value | 0 | App ID. Address of the key's text, for example `common/name`. Address of a buffer. Its size | Length. 0 means that there is no information on the app, 1 that the value is empty | 7, 17 | Candidate | R3 | Low | T7 |
| U14 | User: does this title run? | 67 | Game ID, 64 bits, **by value** | Yes or no | 4 | Candidate | R3 | Medium | T8 |
| U15 | User: does any title run? | 92 | None | Yes or no | 4 | Candidate | R1 | Medium | T4, T8 |
| U16 | User: how many titles run? | 131 | None | 32 bits | 4 | Candidate | R1 | Medium | T4, T8 |
| U17 | User: the process ID of a running title | 133 | Which one, 32 bits, most likely counted from 0 | 32 bits | 4 | Candidate | R3 | Medium | T8 |

**The arguments of A16:**

- **Game ID** (file 26): bits 0 to 23 hold the app ID, bits 24 to 31 the kind (0 for an app), bits 32 to 63 belong to mods. So for a normal title it equals the app ID.
- **Launch option** (files 16, 18): the name of an entry below `launch` in the `config` section of the app information, read as a decimal number. Each entry there names a program, its arguments and the systems it fits. Which one is the default is not in the source. I1 gives those that fit, and T8 takes its first.
- **What it was launched from:** 0 means that nothing is said (file 48). The project passes 0 unless its caller says otherwise.

**The result.** E4 says that the call is done, and H3 fetches E9. App error 0 is success. The app errors (file 49) that the Dock host can tell apart:

| App error | Meaning | Exit code of dock-host.md that fits |
|---|---|---|
| 5, 25, 26 | No license, not released, not in this region | 72 |
| 35 | Another session of the account plays | 73 |
| 6, 7 | No connection, timed out | 75 |
| 13, 18, 28, 49, 50 | Damaged files, not installed, program missing, bad signature of a file, files missing | 75 |
| 19, 55 | An update is needed, the title updates itself | 75 |
| 16, 20 | It runs already, the client is still busy with it | 75 |
| 29, 41 | Wrong platform, needs a 64-bit system | 75 |
| 33, 45 | A shared library is in use, parental control | 75 |
| 46 | Creating the process failed | 75 |
| 47 | The client is too old | 75 |
| 1, and all others | No reason, or one that is not listed here | 75 |

These numbers and the values of the arguments above: status Candidate, risk R4, doubt Medium, test T8.

**How a running title is recognized.** Four signs, in the order in which this session would trust them: U14 with the game ID, flag 8192 of the app's state in A9 or E7, E11 with the app ID, and E10 with a process ID. A result of 0 in E9 says only that the launch was accepted. T8 writes down which of them come, and when.

**What the project itself leaves open:** whether whoever launches also has to synchronize the cloud saves and to run the title's install scripts. It does neither. If T8 shows that the client does not do it, these are the candidates:

| ID | Function | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| K1 | Cloud saves: do what belongs before a launch | 80 | App ID | None | 10 | Candidate | R4 | Medium | Not planned |
| K2 | Cloud saves: do what belongs after the end | 81 | App ID | None | 10 | Candidate | R4 | Medium | Not planned |
| K3 | Cloud saves: is it still working on this app? | 79 | App ID | Yes or no | 10 | Candidate | R4 | Medium | Not planned |
| U18 | User: which app's install script runs? | 99 | None | App ID, 0 for none | 4 | Candidate | R3 | Medium | T8 |

**No test calls K1 to K3.** They stand side by side, position 78 next to them synchronizes an app's saves, and nothing supports their positions. A slip could overwrite a player's saves, so even the question K3 waits until a call with a known answer above 81 is found.

**How the title's Steam API finds the client.** The source gives one fact (files 19, 20). In the registry, `HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam` has a 32-bit number `SteamPID` with the process ID of the running client, and programs learn from it that Steam runs. According to the project, whoever makes a session of its own should set the value, and the key must be writable for that. Nothing in the two folders calls the function that sets it, so whether the library also writes it is unknown. T4 compares the registry before and after. Status Candidate, risk R1 to read, doubt Medium. Whether the Dock host may write it itself is a question for dock-host.md section 3 and not for this record.

The project also expects Valve's Windows service or something in its place, small programs that ask the graphics drivers, 32-bit support libraries and environment variables, without naming them (file 20). dock-host.md section 10 already asks what happens without the service.

## 13. Signing off and shutting down

| ID | Function of the user | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| U19 | Signs off | 3 | None | None | 4 | Candidate | R4 | Medium | T6 |

The project never signs off. It releases the user (C12), closes the pipe (C13) and ends the client (C1). So whether U19 has to come first, and whether Valve's servers then let the account play elsewhere sooner, shows only on the device. The candidate order is: U19, wait until U4 gives 0 or E3 comes, then C12, C13, C1.

While a pipe is still open, C1 should say no. T4 uses this to confirm it.

## 14. Tests on the iPhone, from harmless to risky

### 14.1 Rules for all of them

- The order is that of dock-host.md section 10: each step runs only when the one before it did what this record says.
- **A test confirms a candidate. It never looks for one.** If a step refutes an entry, the round stops, the entry becomes Refuted, and nobody tries the positions next to it.
- Every step writes down: the client's build, the size and SHA-256 of the library, the exit code, the time it took, the threads before and after, the loaded libraries, the files and registry values that are new, open connections, and the memory. Nothing personal goes into the evidence.
- **Zeros in the unused places.** Every call passes 0 for the arguments that its function does not take, up to the third after the object. On 64-bit Windows a function ignores arguments that it does not know. If the position is wrong and the neighbor expects a number or an address, it gets 0 and not a chance value. This is an idea of this session, not a fact of the source.
- From the second round on, a test runs in a prefix made for it, which is deleted afterwards, because the client leaves settings in it.
- A step that needs the account runs only after recelilious has agreed to it (C-0007 section 6).

### 14.2 The first round: no pipe, no user, no token

| Step | What the test build does | Entries | What passes | What refutes |
|---|---|---|---|---|
| T1 | Checks size and hash, loads the library by its full path, and finds the three exported functions. R1 to load, because the library's own start code runs then, and R0 to find | X1 to X3, found | The library loads and all three are there | The loader misses a library, a name is missing, or the load does not end within the limit |
| T2 | Sets the failure code to 0 and calls X1 with N1. R1 | X1, N1 | An address that is not 0 | 0, and then the failure code goes into the evidence. A crash, or no return within the limit |
| T3 | Calls C1 once, writes down the lowest byte of the answer, waits 5 seconds, then ends the process. R1 | C1 | The call returns, whatever it says, and the process lives until it ends itself | A crash, or no return within the limit |

**The limit** for each step is the 60 s that dock-host.md section 4.3 gives to the library, a guess until the device shows better.

**The end.** The process ends itself with `TerminateProcess`. The usual end runs the library's own end code first, which can wait for something that never comes. A usual end is a try of its own, like unloading (section 6.4).

**What a step writes down** needs a way out of the process. The Dock host has only its exit code, so `dock-host.md` has to say how the test build reports the rest.

**One more guard for T3** is an idea of this session too, and dock-host.md decides whether it is wanted. Before the call, the test build checks that the object's first 8 bytes point into the loaded library, and that the entries 0 to 49 of that table do so too. It compares addresses and reads no code. If one lies elsewhere, the object is not what this record takes it for, and the step ends without a call.

T3 passes also if a harmless neighbor was called, so it confirms only that the call returns. T4 confirms the meaning.

### 14.3 The second round: a session without an account

Proposed here, and not yet agreed: C-0007 section 6 names only loading, the client object and the shutdown for the first round. No token is in the process. Whether the client opens a connection to Valve in this round is unknown, so the coordinator decides on it first.

**Calls with a known answer.** If a function gives an answer that is known beforehand, its position is right, and with it most likely every lower position of the same interface, because a function that was added or taken out would have moved it. These are the calls. The answers marked "expected" are inferences of this session:

| Interface | Call | Known answer | Supports the positions |
|---|---|---|---|
| Client object | C11 (12) with 1 | A short text that names the public universe | 0 to 11 |
| Client object | C1 (49), first with the pipe open, then after C13 | Expected: first no, then yes | 13 to 48 |
| Utilities | H4 (0) and H5 (33) | The client folder. Expected for H5: the version of the pinned build, as Valve's manifest names it | 0 to 32, with H1 to H3 |
| User | U21 (172), then U22 (173) | The text that was set, a fixed one of ours with nothing personal in it | 0 to 171, with every entry of the user but U8 to U11 |
| User | U20 (74) | Expected: a folder below the client folder. An empty text settles nothing, since nobody is signed in | 0 to 73, with U1 to U6, U12 to U14 and U19 |
| App manager | A3 (76) with folder 0, and with the number that A4 gave | Expected for 0: the client folder. For the other: the path that was added | 0 to 75 |
| App manager | A7 (85) with that number | The one app ID of the copied manifest | 77 to 84 |

Three functions serve only these checks:

| ID | Function of the user | Position | Parameters | Result | File | Status | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|---|
| U20 | Gives the folder of the user's data | 74 | None | Address of a text | 4 | Candidate | R1 | Medium | T4 |
| U21 | Sets the name of this computer | 172 | Address of a text | None | 4 | Candidate | R2 | Medium | T4 |
| U22 | Reads that name back | 173 | Address of a buffer. Its size, 32 bits | Not used: the source declares none, and its label counts one byte | 4 | Candidate | R1 | High | T4 |

U10 and U11 lie above all of these. Nothing supports them before T7, whose own answers are known. The functions from 174 to 191 around them read settings or send requests. None of them ends a session or gives anything up, as far as their names tell.

| Step | What the test build does | What passes | What refutes |
|---|---|---|---|
| T4 | C2, C10 and C11. Then C1 with the pipe still open, before any other interface is asked for. Then C3 to C7, a few rounds of the loop, H4, H5, U3 to U5, U15, U16, U20 to U22, A2 and A3. At the end C12, C13 and C1 again. R1 and R2 | Every known answer comes. U3 says no, U4 gives 0 or 1; 2 is unexpected, is written down, and the round goes on. U15 says no, U16 gives 0. An empty text from U20 is no verdict | Any other answer. The step ends at the first one. In the second round no token is in the process. In the third the token that waits in the program's buffer is overwritten then, and no call has had it |
| T5 | As T4, with the session's library folder of dock-host.md section 4.2: A12 off, A13, A4 with `L:\`, then A11 until it says no, A6 to A10, A14, A15. R2 | The title is the only app in the folder, its state is 4, its folder is right, no download starts, and no file of the title or of its manifest changes | The title is missing, has another state, or a file changes |

Whether the client looks at library folders before anybody has signed in is not known. If it does not, T5 moves behind T6.

### 14.4 The third round: with the account

Each step needs recelilious's agreement first.

| Step | What the test build does | What passes | What refutes |
|---|---|---|---|
| T6 | T4, with every answer right. Then the loop until no message is left, U1 and U2 with the token, the loop until E5 is complete, U3 to U7, A13, then U19 and the shutdown. An E2 or E3 that waited before U1 is dropped, because it answers no sign-in. U19 is called only right after U3 said yes and U4 gave 4, and then on every way out, also when no answer came in 90 s. R4 | E5 with bytes 6 and 8, U3 says yes and U4 gives 4, and after U19 U3 says no and U4 gives 0. 1 or 2 there is written down and passes too, since the client may stay connected without an account | U3 or U4 does not change with a complete E5 or with U19. Any other result number, or no answer in 90 s, stops the round. It refutes U1 or U2 only if Paneport's own Steam service can sign in with the same token at that time and the number names no other cause, such as no connection |
| T7 | T6 up to the sign-in, then the loop until I2 with `common/name` has something about an app that every account is expected to have. U10 for that app and for a number that is no app, U11 without a list and with one, U10 for three apps of the list, and A1 for the expected app. Then U19 and the shutdown as in T6. An argument says whether the token is overwritten right after U1 or once the sign-in is decided, as in T6. R3 | The count of U11 is above 0 and the same twice, U10 says yes to the apps of the list and no to the number that is no app. What U10, U11, I2 and A1 say about the expected app is written down, and agrees with what Paneport's own Steam service knows | Any other count, or another answer of U10 about the list or the number. An answer about the expected app refutes only if Paneport's own Steam service knows better. A sign-in that fails only when the token is overwritten right after U1 refutes nothing: the library then keeps the address and not the text |
| T8 | T7 and T5, then I1 and A16 with a title without DRM, the loop, U14 to U18, E7 to E12. Then a SteamStub title. R4 | E9 with app error 0, a process of the title runs, and no file of the title changes | An app error, no process in 180 s, or a changed file |
| T9 | T7, then U12 for a title without CEG and for one with it, A16 with the CEG title, and only if that is refused U13 and U12 again. R4 | The CEG title starts, with Valve's code doing the preparation | It does not start, or U12 gives nothing that can be told apart |

### 14.5 Positions that the Dock host must never call

They destroy or change something, and a slip in a number could reach them. The Dock host's own table should hold no position that is not an entry of this record, and a test can check that. These are the ones that would do the most harm:

| Interface | Positions | What they do | File |
|---|---|---|---|
| User | 2, 51 | Make a saved sign-in worthless, perhaps at Valve too | 4 |
| User | 58 | Forgets the sign-in data that the client holds | 4 |
| User | 221 | Ends the game that another session of the account plays | 4 |
| User | 260 | Gives up a license | 4 |
| App manager | 0, 1, 68 | Install, remove and move a title | 5 |
| App manager | 27, 29 | Check a title's files, and mark them as damaged | 5 |
| App manager | 80, 86 | Remove a library folder, and force another install folder | 5 |

## 15. What this record does not answer

1. What a CEG preparation takes and answers (section 10).
2. Whether the library asks a user interface something during a launch, such as terms of a game, a choice of launch options or a conflict of cloud saves, and what happens if nobody answers.
3. Who synchronizes cloud saves and runs install scripts (section 12).
4. Whether the library writes `SteamPID` itself, and what else a title's Steam API looks for (section 12).
5. Whether the library needs Valve's Windows service (dock-host.md section 10).
6. Which fields the client expects in an app manifest, and whether it needs a file that names the library folder (section 11.1).
7. How the client is kept from checking or removing a title by itself. The source has functions that do so on request (section 14.5), and none that forbids it.
8. Which program files the client writes itself.
9. Which calls may block, and for how long.
10. Whether every license has arrived when E5 is complete (section 9).
11. Which launch option is the default (section 12).
12. What the failure code of X1 and the unknown bytes of the events mean.
13. How far the positions have moved since April 2025 (section 3.2).
14. Whether 32-bit titles work. C-0007 section 6 does not support them yet, and nothing was looked up for them.

## 16. Files read

All paths are those of the project at the commit of section 2.1. The list names sources. It says nothing about how the Dock host is to be built.

| No. | File | What it was read for |
|---|---|---|
| 1 | `OpenSteamworks/Native/NativeSteamClient-Statics.cs` | Loading, the exported functions, the end |
| 2 | `OpenSteamworks/SteamPlatform.cs` | The name of the client object, the packing of blocks |
| 3 | `OpenSteamworks/Generated/IClientEngine.cs` | The client object |
| 4 | `OpenSteamworks/Generated/IClientUser.cs` | The user |
| 5 | `OpenSteamworks/Generated/IClientAppManager.cs` | The app manager |
| 6 | `OpenSteamworks/Generated/IClientUtils.cs` | The utilities |
| 7 | `OpenSteamworks/Generated/IClientApps.cs` | App information |
| 8 | `OpenSteamworks/Generated/IClientAppDisableUpdate.cs` | Holding updates back |
| 9 | `OpenSteamworks/Helpers/DownloadsHelper.cs` | Which app is downloading, the event E7 |
| 10 | `OpenSteamworks/Generated/IClientRemoteStorage.cs` | Cloud saves |
| 11 | `OpenSteamworks/Generated/VersionInfo.cs` | The client build of the data |
| 12 | `OpenSteamworks/SteamClient.cs` | The order of a session |
| 13 | `OpenSteamworks/Callbacks/CallbackManager.cs` | The event loop |
| 14 | `OpenSteamworks/Callbacks/CallbackManager-CallResults.cs` | Calls that answer later |
| 15 | `OpenSteamworks/Helpers/UserHelper.cs` | The sign-in, the list of apps |
| 16 | `OpenSteamworks/Helpers/AppManagerHelper.cs` | The launch, library folders, downloads |
| 17 | `OpenSteamworks/Helpers/AppsHelper.cs` | Values of the app information |
| 18 | `OpenSteamworks/KeyValue/AppDataConfigSection.cs` | Launch options |
| 19 | `OpenSteamworks/Utils/SteamPIDFile.cs` | The registry value of the running client |
| 20 | `OpenSteamworks/README.md` | What the client expects around it |
| 21 | `OpenSteamworks/CppSourceGen/Utils/CppClassMarshal.cs`, `OpenSteamworks/CppSourceGen/Utils/StringMarshal.cs` | The form of an object, text |
| 22 | `OpenSteamworks/Native/NativeSteamClient-Hooks.cs` | The companion library |
| 23 | `OpenSteamworks.Data/steamtypes.typedef` | Widths of numbers |
| 24 | `OpenSteamworks.Data/Structs/CallbackMsg_t.cs` | The message block |
| 25 | `OpenSteamworks.Data/Structs/AppStateInfo_s.cs` | The state block of an app |
| 26 | `OpenSteamworks.Data/Structs/CGameID.cs` | The game ID |
| 27 | `OpenSteamworks.Data/Enums/ESteamAPICallFailure.cs` | Why a call failed |
| 28 | `OpenSteamworks/Callbacks/Structs/SteamServersConnected_t.cs` | E1 |
| 29 | `OpenSteamworks/Callbacks/Structs/SteamServerConnectFailure_t.cs` | E2 |
| 30 | `OpenSteamworks/Callbacks/Structs/SteamServersDisconnected_t.cs` | E3 |
| 31 | `OpenSteamworks/Callbacks/Structs/SteamAPICallCompleted_t.cs` | E4 |
| 32 | `OpenSteamworks/Callbacks/Structs/PostLogonState_t.cs` | E5 |
| 33 | `OpenSteamworks/Callbacks/Structs/AppLicensesChanged_t.cs` | E6 |
| 34 | `OpenSteamworks/Callbacks/Structs/AppEventStateChange_t.cs` | E7 |
| 35 | `OpenSteamworks/Callbacks/Structs/AppUpdateStateChanged_t.cs` | E8 |
| 36 | `OpenSteamworks/Callbacks/Structs/AppLaunchResult_t.cs` | E9 |
| 37 | `OpenSteamworks/Callbacks/Structs/AppLifetimeNotice_t.cs` | E10 |
| 38 | `OpenSteamworks/Callbacks/Structs/AppStartedProcess_t.cs` | E11 |
| 39 | `OpenSteamworks/Callbacks/Structs/DownloadingAppChanged_t.cs` | E12 |
| 40 | `OpenSteamworks/Callbacks/Structs/LibraryFoldersChanged_t.cs` | E13 |
| 41 | `OpenSteamworks/Callbacks/Structs/StopPlayingBorrowedApp_t.cs` | E14 |
| 42 | `OpenSteamworks.Data/Enums/EResult.cs` | Result numbers |
| 43 | `OpenSteamworks.Data/Enums/ELogonState.cs` | States of the sign-in |
| 44 | `OpenSteamworks.Data/Enums/EAppOwnershipFlags.cs`, `OpenSteamworks.Data/Enums/EAppReleaseState.cs` | Ownership flags, release states |
| 45 | `OpenSteamworks.Data/Enums/EAppState.cs` | State of an app |
| 46 | `OpenSteamworks.Data/Enums/EAppUpdateState.cs` | State of an update |
| 47 | `OpenSteamworks.Data/Enums/EAppAutoUpdateBehaviour.cs` | How an app is updated |
| 48 | `OpenSteamworks.Data/Enums/ELaunchSource.cs` | What a launch came from |
| 49 | `OpenSteamworks.Data/Enums/EAppError.cs` | App errors |
| 50 | `OpenSteamworks/Generated/IClientShortcuts.cs` | A sign that the data comes from Linux (section 3.3) |
| 51 | `OpenSteamworks.Data/Enums/ERegistrySubTree.cs` | A sign of how the data was won (section 3.1) |

**Opened, and no fact taken:** in `OpenSteamworks`, the license, the project file, the other files of `Native`, `CppSourceGen` and `Attributes`, the files on creating a client, the helper for settings, two console commands, five exception types, about twenty more events, and the interface files on settings, compatibility tools, installation, processes, modules, the shared connection, messages and controllers. All interface files were run through a script that compared their numbering. In `OpenSteamworks.Data`, the license, the readme, the project file, a second file of types, the blocks for account IDs, update information and Valve's own list types, and about fifteen more lists of numbers.

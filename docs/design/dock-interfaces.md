# Interfaces of Valve's Steam Client

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-22T11:30Z |

Back to the [design index](README.md).

**State: outline only. This file holds no interface fact yet, and the source has not been opened.** The sections below come from what [dock-host.md](dock-host.md) needs.

This is the interface record that C-0007 section 6 allows. It lists what the Dock host ([dock-host.md](dock-host.md)) has to know about Valve's client library to call it: exported names, the place of each function in its interface, parameters, results and numbers. **Every entry is a candidate. None is established** until a test build on the iPhone has confirmed it on the pinned client build. Whoever writes the Dock host works from this file and never opens the project that it was read from.

## 1. How to read an entry

### 1.1 The columns

| Column | What it says |
|---|---|
| ID | A short name of ours for the entry, so that code, tests and evidence can point at it |
| Position | The place in the interface's table of functions, counted from 0 |
| Parameters, result | Kinds and widths in our own words, without the object itself, which is always the first argument |
| File | The number of the file in section 16 that the fact comes from |
| Doubt | The grade of section 3.4 |
| Test | The step of section 14 that confirms it |

### 1.2 The status of an entry

| Status | Meaning |
|---|---|
| Candidate | Read in the source, not tried. Every entry starts here |
| Confirmed | An evidence record of a run on the iPhone names the entry, the build, and the size and SHA-256 of the library |
| Refuted | A run showed something else. The entry stays, with what was seen |

### 1.3 Risk levels

| Level | What the call can do if the entry is wrong |
|---|---|
| R0 | Nothing: it only looks up a name |
| R1 | It calls some function of a client that knows no account, and is meant to change nothing |
| R2 | It changes the state of a client that knows no account |
| R3 | An account is signed in, and the call is meant to read only |
| R4 | An account is signed in, and the call changes something at Valve or on the disk |

## 2. The source

### 2.1 What was read

To be filled in: the project, the commit, the date, the two folders, the license check of each.

### 2.2 What was not read

To be filled in: the reading statement that dock-host.md section 9.4 asks of the writer of a record.

### 2.3 How facts were taken over

To be filled in.

## 3. What is doubtful

### 3.1 Where the project's own data comes from

### 3.2 Its age against the pinned build

### 3.3 The 32-bit Linux client and the 64-bit Windows client

### 3.4 Grades of doubt

## 4. The build this record is for

`src/guest/dockhost/client-pins.json` lists no build today (dock-host.md section 2.7), so no entry is tied to a build yet.

## 5. What the Dock host needs, and where it stands

The needs are those of dock-host.md section 9.2, the steps those of its section 4.3, and the codes those of its section 6.

| Need | Step | Exit codes that hang on it | Section here | State |
|---|---|---|---|---|
| 1. A client object from the library | 3 | 68, 69, 78 | 6 | Open |
| 2. A user session without `steam.exe` | 4 | 69 | 7 | Open |
| 3. The refresh token, what goes with it, and the answer | 4 | 70, 71, 73 | 8 | Open |
| 4. Whether the account may run an app, and when the answer is final | 5 | 72, 79 | 9 | Open |
| 5. The preparation of CEG files, its progress and result | 6 | 74, 80 | 10 | Open |
| 6. The library folder, the app manifest, and no update by the client | 7 | 75 | 11 | Open |
| 7. The launch, how a running title is recognized, and how the title finds the client | 7, 8 | 73, 75, 76 | 12 | Open |
| 8. Signing off and shutting down | after 8 | none | 13 | Open |

Questions that cut across all of them:

- How answers and events arrive, who has to fetch them, how often, and what has to be freed.
- Which calls may block, and from which thread they may be made.
- How text is passed and returned, and who owns the buffers.
- What the library expects a user interface to answer. The Dock host has none.
- Which program files the client writes itself (dock-host.md section 7.2).

## 6. Loading, the client object and shutting it down

### 6.1 Exported functions

| ID | Exported name | Parameters | Result | File | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|

### 6.2 Names of interfaces

| ID | Name to ask by | What it gives | File | Risk | Doubt | Test |
|---|---|---|---|---|---|---|

### 6.3 Functions of the client object

| ID | Function | Position | Parameters | Result | File | Risk | Doubt | Test |
|---|---|---|---|---|---|---|---|---|

### 6.4 Shutting down before anybody signed in

## 7. A user session, and how events arrive

### 7.1 The session

### 7.2 Fetching events

### 7.3 Events that the Dock host reads

| ID | Number | Layout | What it says | File | Doubt | Test |
|---|---|---|---|---|---|---|

## 8. Signing in with the refresh token

Questions: which function takes the token; whether an account name or an ID goes with it; whether the library keeps its own copy, so that the Dock host can overwrite its buffer at once; what starts the sign-in; how success, refusal, "plays elsewhere" and "no connection" are told apart.

## 9. The license

Questions: which function answers; what says that the answer is final and not only "not known yet".

## 10. Preparing a CEG title

Questions: how it is asked for; how progress and result arrive; what a title without CEG answers.

## 11. The library folder, the app manifest and updates

Questions: how a folder that is not the client's own is added; which state of an app counts as installed; what keeps the client from updating, checking or removing the title.

## 12. The launch

Questions: which function starts the default launch option; what it asks a user interface; which numbers it answers; how a running title is seen; what the client announces so that the title's Steam API finds it.

## 13. Signing off and shutting down

## 14. Tests on the iPhone, from harmless to risky

The order is that of dock-host.md section 10: each step runs only when the one before it did what this record says. In the first round nobody signs in, and no token is in the process. A test that needs the account follows only after recelilious has agreed to it (C-0007 section 6).

| Step | What the test build does | Entries that it confirms | What passes | What refutes | Account |
|---|---|---|---|---|---|

## 15. What this record does not answer

## 16. Files read

| No. | File | What it was read for |
|---|---|---|

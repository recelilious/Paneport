# Paneport Development Plan

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-29T00:46Z |

> This plan splits Paneport's development into stages that can each be verified. It is a living document: stage sessions update the status and session log of their own stage, and leave their notes for later stages in those stages' briefs (section 3.3). It does not override the [contracts](../contracts/README.md). Where the two differ, the contracts win, and any change the plan needs in a contract goes through the contract process first.

## 1. How to use this plan

- This file defines the three stage levels, how a stage session works, the prerequisites and decisions, the full stage map with its dependencies, and the engineering choices that set the order of work.
- Each Large stage has a brief in [stages/](stages/README.md). The brief holds that stage's acceptance steps and the detailed briefs of the Medium and Small stages inside it.
- recelilious starts one conversation per Medium or Large stage with the kickoff prompt in section 3.2. Small stages are done inside the session of their parent.

## 2. Stage levels

### 2.1 Definitions

| Level | Prefix | What it is | How it is verified | Who accepts it |
|---|---|---|---|---|
| Large | `L` | A milestone with a visible result that recelilious can try by hand, on the iPhone or on Windows. | Manual acceptance steps written in the brief, and an evidence record under `docs/evidence/` (C-0012 section 4). A Large stage that matches a C-0012 gate uses that gate's criteria. | recelilious |
| Medium | `M` | A substantial piece of work that is not visible on its own, often at kernel level: a toolchain, a runtime subsystem, a protocol. | Scripts and automated tests: CI jobs, test suites and the macOS harness (section 7.1). The brief states the commands and the pass criteria. | Claude verifies it; recelilious reviews the pull request. |
| Small | `S` | A self-contained module with its own purpose and interface. | Its own check where one is possible: a unit test, a build, a script run or a review checklist. It may not be fully verifiable on its own. | Checked inside its parent's session. |

### 2.2 Nesting

- A Large stage contains Medium stages, Small stages or both, plus its own integration work.
- A Medium stage contains Small stages, plus its own glue work.
- A Small stage contains nothing.
- Containment is optional. A Small stage may sit directly under a Large stage. A Medium stage may stand alone when no Large stage fits; its brief then says `Parent: none` and how it is checked.

### 2.3 Identifiers

| Form | Meaning | Example |
|---|---|---|
| `L<n>` | Large stage n | `L4` |
| `M<n>.<m>` | Medium stage m inside `L<n>` | `M4.3` |
| `S<n>.<m>.<k>` | Small stage k inside `M<n>.<m>` | `S4.3.2` |
| `S<n>.0.<k>` | Small stage k directly inside `L<n>` | `S4.0.1` |

An identifier never changes once its stage has started. A stage added later takes the next free number. A stage that is dropped keeps its number with the status `Dropped`.

### 2.4 Status values

| Status | Meaning |
|---|---|
| Planned | Not started. |
| Ready | Every stage it depends on is done, and the decisions it needs are made. |
| In progress | A session is working on it. |
| Blocked | Waiting on a decision, a dependency or an outside event; the reason is written next to it. |
| Done | A Medium or Small stage whose verification passed and whose branch is merged. |
| Accepted | A Large stage that recelilious accepted and whose evidence record is merged. |
| Dropped | Will not be done; the reason is written next to it. |

### 2.5 Sizes

Sizes are rough and mainly useful for comparing stages.

| Size | Expected sessions |
|---|---|
| XS | Part of one session |
| S | One session |
| M | One or two sessions |
| L | Two to four sessions |
| XL | Four or more sessions |

## 3. Working in stage sessions

### 3.1 One session per Medium or Large stage

- Each Medium or Large stage gets its own conversation. A stage that needs more than one session continues in a new conversation that starts from the stage's session log.
- Small stages are done in the session of their parent.
- A Large stage's own session is its integration session. It starts when all of the stage's Medium stages are done, wires their results together, does the stage's own Small stages, prepares the acceptance steps and the evidence record template, and runs the checks that need everything together.
- Sessions for stages that do not depend on each other can run in parallel (section 6.3).

### 3.2 Kickoff prompt

recelilious starts a stage session with this prompt, filling in the stage identifier:

```
Paneport stage session: <stage ID>.
Read CLAUDE.md, docs/contracts/README.md and the contracts the stage brief lists,
docs/design/development-plan.md, and the brief of <stage ID> in docs/design/stages/.
Check that every stage it depends on is Done or Accepted; if one is not, stop and tell me.
Work on the branch the brief names. Follow the brief's scope, verify as it says,
update the stage's status and session log, commit and push as C-0002 says,
and finish with a short summary in Chinese of what changed and what I should check.
```

A continuation session uses the same prompt with `Continue <stage ID>` in its first line.

### 3.3 Session checklist

At the start:

1. Read the files the kickoff prompt names.
2. Confirm that every dependency is Done or Accepted. If one is not, stop and report.
3. Confirm that the decisions the brief needs are recorded (section 4.2). If one is not, ask recelilious.
4. Update `main`, create or check out the stage branch, and set the stage's status to In progress.

During the work:

- Stay within the brief's scope. Work outside it goes into the session log as a proposed follow-up, or becomes a new stage once recelilious agrees.
- Every new component gets the design document that C-0012 section 1 requires, under `docs/design/`.
- A contract change goes on its own `contract/<summary>` branch, in its own commit, and is pushed only after recelilious has reviewed it (C-0012 section 2). A stage branch never carries contract commits.
- Changes inside a fork are committed in that fork repository on a `paneport/<stage ID>` branch and pushed there. The stage branch of this repository then moves the submodule pointer.

At the end:

1. Run the brief's verification and record the results in the pull request.
2. Update the stage's status and append to its session log: the date in UTC, what was done, what is left, and what the next session of this stage must know. When a Medium stage's verification passed and only the merge is left of its Done-when list, set it and its finished Small stages to Done in the branch's last commit. The status then reaches `main` with the merge, so the stages that depend on it can start as soon as recelilious merges. A Large stage stays In progress until recelilious accepts it; the commit that fills in its evidence record with a Pass verdict sets it to Accepted. A stage that is not finished stays In progress, or becomes Blocked with the reason.
3. Put each note for a later stage into that stage's section of its brief, or into its parent's section for a Small stage, because a session reads only its own stage's brief (section 3.2). The note goes under the **Notes from earlier stages.** heading right before that section's session log, one line per note, and cites its source: the stage and the date of its session log, or the design document and section. Create the heading where a section has none yet. The session's own log only records that it left the note.
4. Commit following C-0002 and push the stage branch. Open a pull request unless recelilious asks otherwise.
5. Give recelilious a short summary in Chinese, including the manual checks for a Large stage.

### 3.4 Branches and commits

- Stage branches are named `<type>/<stage ID>-<summary>`, with the identifier in lowercase and its dots replaced by hyphens, for example `feat/m4-3-single-process-wine`.
- Commit messages follow C-0002. The body ends with a `Stage: <stage ID>` line, placed before the co-author trailer.
- recelilious merges stage branches (C-0002 section 2).

## 4. Prerequisites and decisions

### 4.1 Environment

| Need | First needed by | Notes |
|---|---|---|
| Windows 11 with the .NET 10 SDK and VS 2026 or Rider | L0 | C-0009 section 1. |
| GitHub Actions on the public repository | L0 | Standard runners are free while the repository is public (C-0011 section 4). |
| An Apple silicon Mac with the pinned Xcode | L1 (recommended), M4.2 (strongly recommended) | CI can build the app without a local Mac. Debugging the runtime from M4.2 on without a Mac, Xcode and Instruments is very slow. |
| An iPhone 17 Pro, 17 Pro Max, 18 Pro or 18 Pro Max with Developer Mode | L1 | C-0001 section 2. |
| An Apple ID for signing | L1 | A free Personal Team allows three sideloaded apps, and AltStore, StikDebug and Paneport already use all three. A paid account removes that limit and gives one-year profiles. |
| AltStore 2.2 or later on Windows | L1 | The supported install route from Windows (C-0009 section 5). |
| StikDebug, a pairing file and LocalDevVPN on the iPhone | L3 | C-0006. Pairing files are never committed. |
| A Steam account with suitable games | M2.3, L6 to L8 | The test titles are chosen in decision D6. |

### 4.2 Decisions for recelilious

The last column holds recelilious's answer and the date it was given. A stage session checks it before it starts (section 3.3).

| ID | Decision | Needed before | Options or default | Recorded |
|---|---|---|---|---|
| D1 | Is a local Apple silicon Mac available? | M1.1, M4.2 | Without one, every Mac step runs in CI, and runtime debugging is much slower. | No local Mac (2026-10-29). Every Mac step runs in CI. |
| D2 | Free or paid Apple developer account? | L1 | Paid is recommended: no three-app limit, one-year profiles, extended virtual addressing. | Free account (2026-10-29). |
| D3 | The app's bundle identifier | M1.3 | C-0009 section 4 leaves it to recelilious. | `io.github.recelilious.paneport` (2026-11-15). The host framework derives `io.github.recelilious.paneport.host` from it, and the device test flavor shares it (D12). |
| D4 | Who creates the fork repositories `Paneport-wine`, `Paneport-FEX` and `Paneport-dxmt` on GitHub | M4.1 | recelilious creates them, or authorizes Claude to create them with `gh`. | Under recelilious's GitHub account (2026-10-29). recelilious confirmed the names `recelilious/Paneport-wine`, `recelilious/Paneport-FEX` and `recelilious/Paneport-dxmt` (2026-11-10), and M4.1 created them as public GitHub forks of `wine-mirror/wine`, `FEX-Emu/FEX` and `3Shain/dxmt`, with `paneport/integration` as the default branch ([forks.md](forks.md) section 1). |
| D5 | The upstream versions of Wine, FEX-Emu and DXMT to start from | M4.1 | M4.1 proposes versions with reasons; recelilious approves. | The newest versions that work together (2026-10-29). recelilious approved (2026-11-10): Wine 11.20; FEX-2610 with two fixes of FEX-2611 to the bounds check of `CheckCall`; DXMT `main` at `6e69d0f94290`; llvm-mingw 20261104. Wine 11.20 with FEX-2610 is the newest pairing reported working on Apple silicon; [forks.md](forks.md) section 2 gives the reasons. |
| D6 | Test titles from recelilious's own library | M6.6, L7, L8 | A 2D or indie DX11 game (L6); a DRM-free Steam game and a 32-bit or fixed-base game (L7); a SteamStub-protected AAA game from the 2010s and a game that needs a launcher service (L8). | L6: Gunbrella, the version from GOG (2026-12-23), chosen by recelilious. It is a 64-bit Direct3D 11 game without a Steam marker, and the [L6 brief](stages/L6-2d-game.md#l6-a-2d-game) holds it against what the title must fit. L7: title A is Dusk City (Steam app 2973120), chosen by recelilious on 2026-12-24; title B, the 32-bit game, is the free demo of Disjunction from GOG, chosen by recelilious on 2026-12-26. L8: open. |
| D7 | Whether the `ios` CI job runs on every pull request or only before merging | M1.1 | C-0011 section 4 leaves it to recelilious once the job's run time is known. | Every pull request (2026-11-01) and every push to `main` (2026-11-04). It replaces "only before merging" (2026-10-29), which M1.1 applied with a label: a job that runs only with a label is skipped without it, GitHub counts a skipped job as passed, and C-0011 section 3 requires the `ios` job to pass on the last commit. An iOS build of `main` catches two pull requests that pass alone and break together, and direct commits. Other branch pushes skip the job, because the pull request's run covers them. In M1.1 the job took 1.5 to 3 minutes (2026-10-31). recelilious kept the decision unchanged on 2026-11-16, when the job took 16 to 18 minutes with both flavors of the app that M1.3 added: 18 minutes on M1.3's pull request (2026-11-15) and 16.5 minutes on `main` (2026-11-16). |
| D8 | Whether the JsonSchema.Net license terms are acceptable | M8.3 | If not, another validator is chosen (C-0011 section 5). | Our own validator (2026-11-23): asked "For D8, use our own small JSON Schema validator instead of JsonSchema.Net?", recelilious answered "Use our own". Paneport does not use JsonSchema.Net. The compatibility check, `tools/CheckCompat.cs`, validates with a small validator of our own, written for the JSON Schema keywords that the schemas in `compat/schema/` use, and fails on any other keyword. |
| D9 | How the app asks the user to relaunch after a session | M6.5 | C-0004 section 1 leaves it to a design document. | A button that ends the app, after which the user opens it again (2026-12-04): asked how the app asks for the relaunch, with the three options of the M6.5 brief, recelilious answered, in Chinese, with option (b): "b: the button ends the app" ([session-flow.md](session-flow.md) section 3.3). |
| D10 | Whether exporting saves to `Documents/` is enough while saves are not backed up | L7 | C-0004 section 4 open item. | Enough (2026-12-17): asked whether, until cloud saves work (C-0007 section 7), a notice that saves in the prefixes are not backed up and an export of a prefix's user folder to `Documents/` is enough, recelilious answered, in Chinese, that it is enough. C-0004 1.5 turns the open item into a rule and adds the folder `Documents/Saves/`, and S7.0.2 built the notice and the export ([save-export.md](save-export.md)). C-0004 1.6, from the review of that stage's pull request, has the export stage its copy in `Library/Caches/Paneport/`, so that it deletes nothing in `Documents/Saves/`. |
| D11 | The paths for 32-bit guests (FEX WoW64 or Box64) and for the graphics APIs beside Direct3D 10 and 11 | M7.3, then when Direct3D 11 is finished | C-0004 section 2 open items. M7.3 settles 32-bit guests. | 32-bit guests: FEX's WoW64 module (2026-12-17). recelilious answered, in Chinese, "adopt FEX WoW64", before the phase 1 gate's verdict that C-0004 section 2 had waited for. C-0004 1.5 records it, in the same change as D10, and Box64 stays the fallback and is not a component (S7.3.5, built ahead; [the L7 brief](stages/L7-steam-library.md)). The other graphics APIs: recelilious set their order on 2026-12-23. Direct3D 11 and 10 stay the goal for now. Then come Vulkan, Direct3D 9, OpenGL and Direct3D 12, in this order, and none of them starts before Direct3D 11 is finished: Gunbrella has passed the 10-minute test of L6, and a few more Direct3D 11 games on different engines play normally. How many games, which ones and what "normally" means in figures is open. The order chooses no path, so the open items of C-0004 section 2 stay open. |
| D12 | Whether the device test app shares the main app's bundle identifier | M1.3 | Sharing it keeps the free account's three-app limit; recommended. | Shared (2026-10-29). |
| D13 | How the Steam sign-in QR code is drawn | M2.3 (S2.3.10) | A QR code library registered under C-0003, or a small encoder of our own. | Net.Codecrete.QrCodeGenerator, a library registered by C-0003 1.7 (2026-11-21). |
| D14 | Whether the `runtime` CI job runs on every pull request, and whether a merge waits for it | M4.2 (S4.2.6) | The brief of M4.2 leaves both to recelilious; C-0011 1.3 settles both. | Every pull request and every push to `main`, and a merge waits for it (2026-11-17). Other branch pushes skip the job, because the pull request's run covers them. Each fork build is saved to the cache as soon as it is built, so that a failing harness, a timeout or a cancelled run keeps it; the job times out after 90 minutes, raised to 120 minutes on 2026-12-04 (C-0011 1.7) when the job also builds LLVM 15 and DXMT: asked to accept C-0011 1.7 as drafted, with that limit, recelilious answered "approve as drafted", and a cold run of Wine, LLVM 15 and DXMT had taken 75 min 44 s (run 47118294588); raised to 150 minutes on 2026-12-23, decided by Claude under the delegation of 2026-12-22, because a run with the cases of M8.1 and a cold Wine, FEX and DXMT had taken 117 min 26 s (run 51281916171); and NuGet caches are saved only on `main`, because the repository's caches are limited to 10 GB and held 11 GB on 2026-11-17, mostly NuGet caches saved for each branch and pull request. The repository has no branch protection or rulesets, so a merge waits for the job by process, as for the `ios` job. A cold build of Wine takes about 30 minutes of the job (scratch run 43936699061 of M4.2). Since C-0011 1.12 (2026-12-24) the `builds` job makes the forks' builds, with a limit of 150 minutes, the `runtime` job's limit is 120 minutes, and a merge waits for both, as for the `ios` job. |
| D15 | Whether Claude may push and delete the test tags `v0.0.0-dryrun.<n>` and delete their draft releases | M9.1 (its dry run) | C-0009 section 6 gives release tags to recelilious; without this permission recelilious pushes and deletes the test tags and deletes the drafts. | Allowed (2026-11-23): Claude may push and delete test tags of the form `v0.0.0-dryrun.<n>` and delete their draft releases. Release tags, and publishing a release, stay recelilious's (C-0009 section 6). |

## 5. Stage map

### 5.1 Large stages

| Stage | Title | What recelilious sees | C-0012 gate | Depends on | Brief |
|---|---|---|---|---|---|
| L0 | Foundation | The Paneport shell running on Windows with sample data, and green CI | none | none | [L0](stages/L0-foundation.md) |
| L1 | Paneport on the iPhone | The app installed on the iPhone, with a diagnostics page showing the native host and the memory limit | none | L0 | [L1](stages/L1-app-on-iphone.md) |
| L2 | Phase 0 gates | The overlay test, the four-hour signal test and a Steam sign-in with a small download, all on the iPhone | Phase 0 | L1 | [L2](stages/L2-phase-0-gates.md) |
| L3 | JIT on the iPhone | JIT enabled through StikDebug, and a passing JIT self-test | none | L1, M2.2 | [L3](stages/L3-jit-on-iphone.md) |
| L4 | First Windows program on the iPhone | A Windows x86-64 test program running inside the app, with its output in an in-app console | none | L2, L3 | [L4](stages/L4-first-windows-program.md) |
| L5 | One triangle | A Direct3D 11 triangle rendered full screen on the iPhone | Phase 1 | L4 | [L5](stages/L5-one-triangle.md) |
| L6 | A 2D game | An imported 2D or indie DX11 game played for 10 minutes | Phase 2 | L5 | [L6](stages/L6-2d-game.md) |
| L7 | Steam library and downloads | Signing in, browsing the library, downloading a DRM-free game and playing it | Phase 3 | L6, M2.3 | [L7](stages/L7-steam-library.md) |
| L8 | Dock alpha | A SteamStub-protected game launched through the Dock host | Phase 4 | L7 | [L8](stages/L8-dock-alpha.md) |
| L9 | First release | Version 0.1.0 installed from a GitHub release, with its open-source licenses screen | Release acceptance (C-0012 section 5) | L8 | [L9](stages/L9-first-release.md) |
| L10 | Runtime migration to CoreCLR | The app working on CoreCLR, with the signal test passing again | Runtime migration, before 2027-05-11 | L2, and .NET 11 for iOS released | [L10](stages/L10-coreclr-migration.md) |

### 5.2 Medium stages

| Stage | Title | Parent | Depends on | Size | Verified by |
|---|---|---|---|---|---|
| M0.1 | Solution scaffold and repository hygiene | L0 | none | M | `dotnet` build, test and format check; REUSE |
| M0.2 | Repository checks and CI | L0 | M0.1 | M | CI jobs on a pull request, including a planted failure |
| M0.3 | Shell skeleton with a fake host | L0 | M0.1 | M | Headless UI tests |
| M1.1 | macOS build environment and the iOS CI job | L1 | L0; D1, D7 | M | The `ios` CI job produces an app |
| M1.2 | Native host skeleton and interface conformance | L1 | M1.1 | L | CTest with sanitizers; the interface conformance test |
| M1.3 | iOS app head | L1 | M1.1, M1.2, M0.3; D3, D12 | L | The `ios` CI job produces an ad-hoc-signed `.ipa` |
| M2.1 | Overlay gate | L2 | M1.3 | M | Hit-test unit tests; the device gate |
| M2.2 | Signal dispatcher | L2 | M1.2, M1.3 | L | Routing and Mach tests with CTest on macOS; the device gate |
| M2.3 | SteamKit2 on the device | L2 | M1.3, M0.3; D13; merges after S9.1.1 | L | Unit tests with fakes; a desktop run; the device gate |
| M2.4 | Managed exception record | L2 | M2.2, M1.3; starts after #24, #33, #37 and #44 | M | Unit tests of the record; headless UI tests of the dispatcher's entry point; CTest of the host's record of an abort; a device check |
| M2.5 | Simulator walk | L2 | M1.3 | S | The `ios` job, since C-0011 1.14 the `pages` job, walks the pages of the device test flavor in the iOS simulator, with planted pages that must fail |
| M3.1 | JIT provider and broker script | L3 | M2.2, M1.3 | L | macOS tests with a simulated broker ([jit.md](jit.md) section 2); device acceptance |
| M4.1 | Forks, submodules and toolchains | L4 | M1.1; D4, D5 | M | A fresh clone builds the first fork targets |
| M4.2 | ARM64EC Wine with FEX on macOS | L4 | M4.1; D14 | XL | Win32 test programs pass on the macOS harness |
| M4.3 | Single-process Wine on macOS | L4 | M4.2, M2.2 | XL | The same tests in single-process mode, with fork and exec trapped |
| M4.4 | Runtime on iOS | L4 | M4.3, M3.1, M1.3 | XL | iOS builds and bundle checks in CI; device acceptance |
| M4.5 | Shared user data for x86-64 guests | L4 | M4.2 | M | An x86-64 test program that reads the page and calls ntdll's syscall exports passes on the macOS harness |
| M5.1 | iOS display driver | L5 | M4.4 | L | The harness renders into a layer it provides |
| M5.2 | DXMT on the runtime | L5 | M5.1 | L | Triangle pixels checked on the macOS harness |
| M6.1 | Input stack | L6 | M5.1, M2.1 | L | Synthetic input read back by a Win32 test program |
| M6.2 | Audio stack | L6 | M4.4 | M | An audio test program; logic tests on macOS |
| M6.3 | Memory governor and file-backed tier | L6 | M4.4 | L | Policy tests on macOS; device measurements |
| M6.4 | Compatibility database core | L6 | M0.3 | M | Schema and loader tests |
| M6.5 | Game import and session flow | L6 | M6.4, M5.2, M2.1; D9 | L | Classifier tests with synthetic PE files; UI tests |
| M6.6 | Performance pass for the test game | L6 | M6.1, M6.2, M6.3, M6.5, M4.5; D6 | L | Frame-time and memory measurements |
| M7.1 | Sign-in, library and downloads | L7 | M2.3, M6.4 | L | Tests with fake services; a desktop download |
| M7.2 | Classification and direct launch of Steam titles | L7 | M7.1, M6.5 | M | Classifier and launch-decision tests |
| M7.3 | 32-bit and fixed-base programs | L7 | M4.4; D11 | L | i686 and fixed-base test programs on the harness |
| M8.1 | Multiple pseudo-processes | L8 | M4.3 | XL | Multi-process test programs on the harness |
| M8.2 | Dock host | L8 | M8.1, M7.1, M7.2 | XL | Unit tests with fakes; device runs only |
| M8.3 | Compatibility checks and reports | L8 | M6.4; D8 | M | The CI compatibility check, with failing fixtures |
| M8.4 | AAA performance and launcher-service titles | L8 | M8.1, M8.2, M6.3; D6 | L | Measurements on the device |
| M8.5 | Native interface | L8 | M6.5, M7.2; one Small stage also M8.4 | XL | Unit tests of the texts and the view models; a picture of each page from the simulator walk; runs on the device |
| M8.6 | Games from Steam without Steam | L8 | M7.2, M8.3; S8.5.3 and S8.5.5 of M8.5 | M | Unit tests with synthetic data; pictures of the page from the simulator walk; runs on the device |
| M9.1 | Release workflow and compliance artifacts | L9 | M1.3 (the release itself waits for L8); its S9.1.1 comes first, before M2.3 merges | L | A dry-run release produces every artifact |
| M10.1 | Signals and threads on CoreCLR | L10 | L2, and .NET 11 for iOS released | M | Contract changes; dispatcher tests with CoreCLR on macOS |
| M10.2 | Build and runtime migration | L10 | M10.1 | L | Every CI job on .NET 11; the 60-minute interplay run of M10.1 (D1: no local Mac); the device gate |

Small stages are listed in each Large stage's brief.

## 6. Dependencies and order

### 6.1 Large stages

```mermaid
flowchart LR
  L0 --> L1 --> L2
  L1 --> L3
  L2 -. "M2.2" .-> L3
  L3 --> L4 --> L5 --> L6 --> L7 --> L8 --> L9
  L2 --> L4
  L2 --> L10
```

### 6.2 Medium stages by track

```mermaid
flowchart TD
  subgraph Shell["Shell and platform"]
    M0_1["M0.1"] --> M0_2["M0.2"]
    M0_1 --> M0_3["M0.3"]
    M1_1["M1.1"] --> M1_3["M1.3"]
    M0_3 --> M1_3
    M1_3 --> M2_1["M2.1"]
    M1_3 --> M2_4["M2.4"]
    M1_3 --> M2_5["M2.5"]
  end
  subgraph Runtime["Native runtime"]
    M1_1 --> M1_2["M1.2"]
    M1_2 --> M1_3
    M1_2 --> M2_2["M2.2"]
    M1_3 --> M2_2
    M2_2 --> M3_1["M3.1"]
    M1_1 --> M4_1["M4.1"] --> M4_2["M4.2"] --> M4_3["M4.3"]
    M2_2 --> M4_3
    M4_3 --> M4_4["M4.4"]
    M4_2 --> M4_5["M4.5"]
    M3_1 --> M4_4
    M4_4 --> M5_1["M5.1"] --> M5_2["M5.2"]
    M5_1 --> M6_1["M6.1"]
    M4_4 --> M6_2["M6.2"]
    M4_4 --> M6_3["M6.3"]
    M4_4 --> M7_3["M7.3"]
    M4_3 --> M8_1["M8.1"]
  end
  subgraph Steam["Steam"]
    M1_3 --> M2_3["M2.3"]
    M2_3 --> M7_1["M7.1"] --> M7_2["M7.2"]
    M7_2 --> M8_2["M8.2"]
    M8_1 --> M8_2
    M8_2 --> M8_4["M8.4"]
  end
  subgraph Data["Data, quality and release"]
    M0_3 --> M6_4["M6.4"] --> M6_5["M6.5"]
    M5_2 --> M6_5
    M6_4 --> M7_1
    M6_5 --> M7_2
    M6_4 --> M8_3["M8.3"]
    M1_3 --> S9_1_1["S9.1.1"] --> M9_1["M9.1"]
    S9_1_1 -. "merged first" .-> M2_3
  end
  M6_1 --> M6_6["M6.6"]
  M6_2 --> M6_6
  M6_3 --> M6_6
  M6_5 --> M6_6
  M4_5 --> M6_6
  M2_1 --> M6_1
  M2_2 --> M2_4
  M2_1 --> M6_5
  M6_3 --> M8_4
  M6_5 --> M8_5["M8.5"]
  M7_2 --> M8_5
  M8_4 -. "S8.5.7" .-> M8_5
  M7_2 --> M8_6["M8.6"]
  M8_3 --> M8_6
  M8_5 -. "S8.5.3, S8.5.5" .-> M8_6
  L0n["L0"] --> M1_1
  M0_2 --> L0n
  M0_3 --> L0n
```

### 6.3 Suggested order of sessions

Stages in the same wave do not depend on each other and can run in parallel. A later wave can start a stage as soon as that stage's own dependencies are done.

| Wave | Stages |
|---|---|
| 1 | M0.1 |
| 2 | M0.2, M0.3 |
| 3 | L0, M6.4 |
| 4 | M1.1 |
| 5 | M1.2, M4.1 |
| 6 | M1.3, M4.2 |
| 7 | L1, M2.2, M2.3, S9.1.1 |
| 8 | M2.1, M2.4, M2.5, M3.1, M4.3, M4.5, M7.1, M8.3, M9.1 |
| 9 | L2, L3, M4.4, M8.1 |
| 10 | L4, M5.1, M6.2, M6.3, M7.3 |
| 11 | M5.2, M6.1 |
| 12 | L5, M6.5 |
| 13 | M6.6, M7.2 |
| 14 | L6, M8.2, M8.5 |
| 15 | L7, M8.4, M8.6 |
| 16 | L8 |
| 17 | L9 |
| Before 2027-05-11 | M10.1, M10.2, L10 |

S9.1.1, the notices generator of M9.1, runs ahead of its stage as a session of its own. recelilious decided this on 2026-11-17, after the post-merge review of M1.3 found that the public artifacts of the `ios` job carry third-party binaries without their notices. S9.1.1 places the notices in every app bundle that the `ios` job builds, and M2.3 merges only after it ([L9 brief](stages/L9-first-release.md)).

M4.5 was added on 2026-11-23. The review of #22 found that x86-64 guest code that reads the shared user data at its fixed address faults on Apple silicon, Wine's own x64 syscall thunks included, so every x86-64 program that calls an ntdll syscall export directly. recelilious decided that FEX's redirection of those reads is a stage of its own. It needs only M4.2, so it can run beside M4.3. L4's acceptance does not wait for it; M6.6, which plays the first imported game, does ([L4 brief](stages/L4-first-windows-program.md)).

M2.4 was added on 2026-11-26. The review of #42, the fix of the device test flavor's Settings crash on L1's device run, found that neither flavor records a managed exception that ends the app: the host's crash record of the abort that follows names no exception, so on Diagnostics a managed exception looks like a native fault, while the phase 0 signal gate asks for no native crashes (C-0012 section 3). recelilious decided that the record is a stage of its own, added after the pull requests then open: its contract changes are drafted first for recelilious's approval, and its implementation starts once they are accepted, which recelilious did on 2026-11-27. It also starts after the pull requests that were open when recelilious chose this, on 2026-11-26: #24 (L1), #33 (M2.3), #37 (M9.1) and #44 (M8.3). That wait is an order of work, not a dependency. So, unlike the other stages of wave 8, M2.4's implementation does not run in parallel with those pull requests. It needs M2.2 and M1.3, both Done, and L2's integration waits for it ([L2 brief](stages/L2-phase-0-gates.md)).

M2.5 was added on 2026-12-03. Two device runs of the test flavor had ended when a page was opened: the Settings page on 2026-11-24 (#42) and the Steam gate page of #33 on 2026-12-03. Each cost recelilious a device run. recelilious agreed to have CI open the pages in the iOS simulator and accepted C-0011 1.6 for it first (#61). It needs M1.3, whose test flavor it walks, and nothing waits for it ([L2 brief](stages/L2-phase-0-gates.md)).

M8.5 was added on 2026-12-24. recelilious chose Apple's own controls for the player's pages on 2026-12-22 and approved the design of the pages on 2026-12-23. On 2026-12-24 they let the work start beside the work on games: "可以和整个页面UI的重新设计部署并行做" ("It can be done in parallel with redesigning and rolling out the UI of all the pages"). It needs M6.5 and M7.2, whose pages it takes over, and its S8.5.7 also needs the frame rate control of M8.4. L8's acceptance does not wait for it, because today's pages can start the titles of the phase 4 gate ([L8 brief](stages/L8-dock-alpha.md)). S8.5.11 to S8.5.20, the control presets, were added on 2026-12-28 at recelilious's request. S8.5.28, receiving game files from a computer over the local network, was added on 2027-01-01. recelilious asked whether it can be done and how much work it is, and answered the assessment with "排进计划" ("put it into the plan"). It comes after the run of the present package on the iPhone. S8.5.30 and S8.5.31, the saves that lie outside the user folder in the export of saves, were added on 2027-01-01, when recelilious accepted C-0004 1.15.

M8.6 was added on 2026-12-31. Most games from Steam have the Steam API in their files and take the Dock path, which can start no game yet. Asked how such a game should be allowed to start directly, recelilious answered "手机上直接试" ("try it directly on the phone"), and accepted the contract changes the same day. Later that day they asked why the app forbids a start instead of letting the player see the error afterwards, and S8.6.6 was added for that as the most urgent work. It needs M7.2 and M8.3, whose rules it extends, and the pages of S8.5.3 and S8.5.5. L8's acceptance does not wait for it: the phase 4 gate asks for a protected game through the Dock host, which this stage does not touch ([L8 brief](stages/L8-dock-alpha.md)).

The critical path runs through the native runtime: M0.1, M1.1, M4.1, M4.2, M4.3, M4.4, M5.1, M5.2, M6.5, M6.6, L6, M7.2, L7, M8.2, M8.4, L8. M4.1 should start as soon as M1.1 is done, in parallel with the work on L1 to L3.

## 7. Engineering choices that shape the plan

### 7.1 The macOS harness

The runtime is first brought up on macOS on Apple silicon. macOS shares the XNU kernel, Mach, 16 KB pages and Metal with iOS, but it allows a debugger, `MAP_JIT` with the same dual-mapping layout the iOS code pool uses, and automated runs on GitHub's Apple silicon runners. A small harness program in `tests/runtime/`, our own MIT code, starts the native host and a Wine session on macOS, runs Win32 test programs and checks their output.

- The harness is how Medium stages M4.2 to M8.1 are verified by script.
- Code that needs UIKit stays in Paneport.iOS. The iOS display driver uses only QuartzCore, Metal and the Wine bridge, so it runs inside the harness with a layer the harness provides (M5.1).
- In single-process mode the harness traps `fork`, `exec` and `posix_spawn`, so a test fails if anything calls them (M4.3).
- Running the harness in CI needs a change to C-0011 that adds a job for it. M4.2 proposes that change.

### 7.2 Our own Win32 test programs

`tests/win32/` holds small C programs that we write and build with llvm-mingw for x86-64 and i686: console output, CPU features, a checksum benchmark, structured exception handling, threads, file I/O, an XInput reader, an audio tone, a Direct3D 11 triangle and multi-process tests. Medium stages never need third-party binaries. Real games appear only in Large-stage acceptance, on recelilious's own devices (C-0001 section 7).

### 7.3 The device test app

`tests/device` builds a test flavor of the app with the developer screens the gates use. With decision D12 it shares the main app's bundle identifier, so it replaces the main app when installed and fits the free account's three-app limit; keychain items survive the switch.

### 7.4 One Wine prefix built ahead of time

On iOS, `wineboot` cannot run as a separate process. The planned approach builds a template prefix on the macOS harness in CI, ships it in the app and copies it into `Library/Application Support/Paneport/prefixes/` on first launch. M4.3's design document makes the final choice between this and running `wineboot` in-process.

### 7.5 Wine's built-in runtime libraries first

Games first use Wine's built-in C and C++ runtime libraries. Provisioning Microsoft's redistributable runtimes on the device stays in the backlog (section 10) unless a test title needs it.

### 7.6 Valve binaries stay off CI

Tests that need Valve's client run only on recelilious's own devices. CI uses fakes and test doubles that we write (C-0001 section 7, C-0007 section 6).

### 7.7 Design documents and evidence

- Every component gets its design document in `docs/design/` before or with its first code (C-0012 section 1 item 8). Each brief names the documents its stage writes.
- Every Large stage ends with an evidence record (C-0012 section 4). S0.0.1 created the gate table in `docs/evidence/README.md` together with L0's record, every gate at "No record yet". Each gate's row gets its verdict and a link with that gate's first record (C-0012 section 3).

## 8. Contract changes the plan expects

Each of these goes through the contract process (C-0012 section 2) when its stage reaches it.

| Stage | Contract | Expected change |
|---|---|---|
| M0.1, M0.2 | C-0003 | Register any package or GitHub Action that the register does not list yet, before it is added. |
| M1.3 | C-0011 | Clarify that the `ios` job may ad-hoc sign the `.ipa` it uploads, with no Apple identity, so that CI builds can be sideloaded with their entitlements. C-0009 section 6 already describes the same signing for releases. |
| M2.3 | C-0003 | Register the SteamKit2 dependencies that have no row yet, such as ZstdSharp.Port, and a QR code library if one is chosen. |
| M2.4 | C-0005, C-0010 | Say in C-0005 section 2 that an unhandled .NET exception leaves a managed exception record of its own beside the host's crash record, which the app reads with it on its next launch; and in C-0010 section 2 what that record may hold, the type and method names but never the message, what an unhandled exception is, and that nothing goes on after one. |
| M4.1 | C-0003 | Register the build tools the forks need, such as Python, bison, flex and autoconf, record llvm-mingw's license, and record the mingw-w64 runtime review. |
| M4.2 | C-0011 | Add a `runtime` CI job that builds the forks and runs the macOS harness. |
| M4.2 | C-0004 | Add `tests/runtime/` and `tests/win32/` to the repository layout. |
| M4.2 | C-0003 | Register actions/cache, say which changed fork files carry a notice, and move FEX-darwin to the reference-only list with Hadron and Arknights-MacOS-Runtime. |
| M4.2 | C-0010 | Say how a fork file that we change is marked. |
| M4.4 | C-0009 | Add bundle locations for the template prefix and the bundled test programs. If PE code pages must come from the JIT pool, also C-0005 section 3 or C-0006 section 3. |
| M5.2 | C-0003 | Register any LLVM libraries that DXMT's Mach-O side links. |
| M6.3 | C-0004 | Give the file-backed tier's backing file a place in section 4, if it needs one. |
| M7.3 | C-0004 | Record the decision on 32-bit guests (D11). Drafted early, as C-0004 1.5 with D10, after recelilious's answer of 2026-12-17 (S7.3.5). |
| When Direct3D 11 is finished (D11) | C-0004 | Settle the paths for Vulkan, Direct3D 9, OpenGL and Direct3D 12 when the turn of each comes. |
| M8.3 | C-0003, C-0011, C-0004 | Record the JsonSchema.Net decision (D8): drop its row from the register of C-0003 and its paragraph from section 5 of C-0011. Add `tests/compat/`, the title files on which the compatibility check tests itself, to the tree of C-0004 section 3. |
| M8.5 | C-0001, C-0004, C-0010, C-0011 | Let the player's pages on the iPhone be native pages, UIKit from C#, beside the Avalonia pages, which stay for the desktop head and the developer mode. Say how native pages are tested. |
| M8.5 | C-0008, C-0004 | Give the player's own defaults for all programs a file and a place in the order of the layers. Give the file manager its folders and rules in C-0004 section 4. |
| M8.5 | C-0004, C-0008 | Give the player's control presets a folder. Say which presets a title names, what one may hold, and how a code from someone else is checked. |
| M8.5 | C-0004, C-0010 | Let files come into `Documents/Import/` over the local network too, and say what protects that. Let the app hold the page that the computer's browser shows for it, because pages with code are allowed in the web site alone today. recelilious reads the texts before the work starts. |
| M8.6 | C-0007, C-0008 | Let the player start a Steam title without Steam, and let the app take `ceg` and the program from what Steam says. Accepted on 2026-12-31 as C-0007 1.8 and C-0008 1.9. Warn before a start instead of refusing it: accepted on the same day as C-0007 1.9 and C-0008 1.11. |
| M9.1, L9 | C-0003 | Register any shipped component that the release dry run finds missing from the register. |
| M10.1 | C-0005, C-0009, C-0010, C-0012 | Signal handling and the runtime on CoreCLR. Accepted on 2026-12-18 as C-0005 1.5, C-0010 1.4, C-0009 1.7 and C-0012 1.2 (S10.1.2). |

## 9. Risks that shape the order

| Risk | How the plan responds |
|---|---|
| Apple changes the JIT mechanism in a point release | JIT is proven early and alone (L3), and verified iOS builds are listed (C-0006 section 6). |
| The .NET runtime and Wine fight over signals | The signal gate (L2) passes before the Windows runtime runs on the device, because L4 depends on L2. |
| Single-process Wine is the largest piece of work | It is built on the macOS harness first, with one Windows process before many (M4.3, then M8.1). |
| The memory limit of about 6 to 8 GB | The memory governor and the file-backed tier come before larger games (M6.3 before L8). |
| Mono for iOS ends with .NET 10, supported until 2027-05-11 | L10 is scheduled before that date, and only one Mono-specific call is used until then. |
| Valve changes its client | Client builds are pinned, and the Dock host refuses unknown ones (C-0007 section 6). |
| Fork builds are slow in CI | The `builds` job caches fork builds by revision (M4.2; the `runtime` job until C-0011 1.12). |
| No local Mac (D1: none, 2026-10-29) | Every build and harness run goes through CI, so debugging is slower from M4.2 on. A Mac stays recommended from M4.2 on, and D1 can be revisited. |

## 10. Backlog

Not yet broken into stages:

- Vulkan, then Direct3D 9, OpenGL and Direct3D 12, once Direct3D 11 is finished (D11). C-0003 allows MoltenVK for Vulkan. Vulkan alone does not bring Direct3D 9: DXVK's Direct3D 9 cannot start on MoltenVK. On KosmicKrisp, Mesa's Vulkan driver for Metal 4, it lacks one feature, and nobody has run that driver on an iPhone yet. [graphics_apis_2026-12.md](../research/graphics_apis_2026-12.md) compares the ways to all four and names the first tests.
- An input check page for players, in Settings and without Windows. It shows what the app receives from a controller, a keyboard, a mouse and touches. Asked for by recelilious on 2026-12-23. The app has it ([input.md](input.md) section 11, [native-pages.md](native-pages.md) section 17).
- A check program inside Windows, in the library from the start. It shows whether the same input arrives there, and checks picture, sound and frame rate. Asked for by recelilious on 2026-12-23. It is now two stages of M8.5: S8.5.22 builds the program ([game-check.md](game-check.md)), and S8.5.23 puts it into the library. recelilious accepted the contract changes for it on 2026-12-31.
- Games on a browser engine, such as NW.js and Electron. Most of their 64-bit engines ask for more addresses than the phone has in one piece, by calculation and by a first run in the phone's map on a Mac. The 32-bit build of the same engine asks for none of them, and nobody has tried one yet. [web_engine_games_2027-01.md](../research/web_engine_games_2027-01.md) lists the steps. A game that is nothing but a web page might also be shown by iOS's own web view, without Windows ([web_page_games_2027-01.md](../research/web_page_games_2027-01.md)). Whether Paneport should do that is for recelilious to decide, and only a phone can tell whether it plays the sound of such games. Until then the app names the engine as the likely cause after a failed start ([session-flow.md](session-flow.md) section 3).
- Wine Mono for .NET games, downloaded on the device (C-0003 section 8).
- Microsoft's redistributable runtimes on the device.
- Cloud saves for Direct-path titles (C-0007 section 7).
- The Steam overlay, Steam Workshop and family sharing.
- Isolating helper programs in app-extension processes (C-0004 section 2).
- Control presets for games that the project checks and shares, in the code of S8.5.12. Asked for by recelilious on 2026-12-28 as a plan for after the first release.
- Playing with the phone held upright, for arcade games and others that are higher than wide. Asked for by recelilious on 2026-12-31, to be planned for after the first release if it is much work, which it is: about four Small stages. The format of the control presets gets its place for it before that.
- External displays, controller haptics, iPad support, and languages beside English and Simplified Chinese (M8.5).

## 11. Sources

- Contracts C-0001 to C-0012 in [docs/contracts](../contracts/README.md).
- The [roadmap](../research/roadmap-2026-10.md) and the research notes in [docs/research](../research/README.md).

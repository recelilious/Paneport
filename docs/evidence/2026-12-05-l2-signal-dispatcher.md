# Signal Dispatcher Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Results | Claude (Anthropic) for the Paneport project | 2026-12-06T04:18Z |

Back to the [evidence index](README.md).

recelilious ran steps 11 to 15 of the [L2 brief](../design/stages/L2-phase-0-gates.md) on 2026-12-05, with the installed package named below: the 4-hour run on the signal gate page began at 16:44:06 UTC, and the page wrote its record at 20:44:07 UTC. A side chat guided the run and passed recelilious's reports on, and Claude wrote this record from them in the L2 continuation session (C-0012 section 2: Claude cannot operate the iPhone). Where a result rests on recelilious's word alone, the row says so. Steps 1 and 2 were done on the same package earlier that day, and their copy is in Logs.

The gate (C-0012 section 3, which is authoritative): "Over at least 4 hours of continuous running on the device, managed null-reference faults are caught as exceptions, guest faults take the guest path, and there are no native crashes and no garbage-collector hangs. The record confirms the call that turns off Mono's crash chaining (C-0005 section 4)."

The record and its attachments never hold what C-0012 section 4 forbids: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Gate or feature | Phase 0, Signal dispatcher |
| Build: commit | `4724145f49da6d6d55436960857031300499eda2`, the merge of [#80](https://github.com/recelilious/Paneport/pull/80) into `main` |
| Build: version | 0.1.0 (1050), device test flavor; the package `Paneport-test-4724145f49da` of CI run 47474866030 on `main` |
| Device model identifier | iPhone18,1 |
| iOS version and build | 27.3 (24C5049f) |
| Signing route | A free Apple account |
| Sideloading tool and its version | AltStore 2.3.3 (My Apps) |
| `get-task-allow` | true in the code signature; true in the profile |
| `com.apple.developer.kernel.increased-memory-limit` | true in the code signature; true in the profile |
| `com.apple.developer.kernel.extended-virtual-addressing` | absent in the code signature; absent in the profile |
| JIT enabler and its version | None: the run uses no JIT |
| Game Mode | Active: iOS announced that Game Mode was on, and the record reads "Game Mode level reached: yes" |
| Memory limit read during the run | 8,192 MB at step 2; the run's record reads lowest 8,191 MB, highest 8,192 MB |

## Steps

The phone was on its charger, on recelilious's report. Each row gives the report or the page's record where there is one.

| Step | What to do | Expected | Observed |
|---|---|---|---|
| 11 | In Developer, tap "Signal gate". | The startup check reads "Crash chaining: Off: mono_set_crash_chaining(FALSE) resolved and returned" and "Dispatcher: installed for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT". | The call is confirmed by the copy of steps 1 and 2 on this package, which reads "Crash chaining: Off: mono_set_crash_chaining(FALSE) resolved and returned" (Logs), and the installed check by the run's record: "met: Dispatcher installed: for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT". The report of the run does not quote the page's own startup lines. |
| 12 | Tap "Start 4-hour run" and leave the app in the foreground without touching it. | The status line reads "Running: leave the app in the foreground for 4:00:00."; the counters rise and the elapsed time advances. | The run started at 16:44:06 UTC (the record's "Started" line) and ran for 4:00:00 of 4:00:00. The record reads "Foreground: never left". |
| 13 | After at least 4 hours, read the page's result, which is the run's record. | "Verdict: PASS" and every criterion below it met. | "Verdict: PASS", with every criterion met (Logs): the run valid; 4:00:00; 662,965,440 null-reference exceptions thrown and as many caught; 662,965,440 reads through a null pointer made and as many caught; 662,965,440 faults passed to the runtime's handler; 222,512,564 guest faults raised by mark and as many handled, 222,511,513 raised by address and as many handled; 0 unexpected faults; 801,082 garbage collections; the longest heartbeat gap 0.146 s, below the 2 s threshold; the dispatcher installed for all six signals. The app did not end during the run. |
| 14 | In Settings, open Privacy & Security, Analytics & Improvements, Analytics Data. | No crash report of Paneport, whose name starts with `Paneport.DeviceTest`, dated during the run. | recelilious's words: "14步是有之前的记录，但是测试期间没有记录" ("for step 14 there are earlier reports, but none from during the test"). So the list holds earlier reports, which shows that reports are kept, and none is dated from 16:44 to 20:44 UTC. The side chat asked recelilious to name any Paneport report whose name does not start with "Paneport.DeviceTest", and they named none. They confirmed on 2026-12-06 that the earlier reports are named with that prefix: "是" ("yes"). |
| 15 | Tap Copy summary and paste it into the record. | The build, the device, the counters, the criteria, "Peak memory footprint" and "Thermal state over time". | The summary is in Logs. The side chat checked it for private data before it reached Claude. |

**Thermal state.** The thermal state was fair at the start and serious from 0:17:09 to the end of the run. The phone was on its charger, and the loop ran about 46,000 managed exceptions and 31,000 guest faults a second for four hours. The thermal state is not a criterion of the gate. C-0011 section 1 asks the record to show it, and it does so here.

**An earlier attempt that recelilious voided.** recelilious started an earlier 4-hour attempt before the run of 16:44 UTC on 2026-12-05. They then said, relayed by the side chat at about 04:15 UTC on 2026-12-06: "并不是出错，就是单纯的作废测试。没有崩溃。" ("It was not an error, just a voided test. No crash.") When that attempt began and ended, and whether it ended with Stop or by leaving the app, are not known. It does not count toward the gate. This record rests on the run of 16:44 UTC alone.

## Metrics

| Metric | Value |
|---|---|
| Duration | 4:00:00 of 4:00:00, from 16:44:06 UTC to 20:44:07 UTC on 2026-12-05 |
| Null-reference exceptions | 662,965,440 thrown, 662,965,440 caught; about 46,000 a second |
| Reads through a null pointer | 662,965,440 made, 662,965,440 caught |
| Guest faults by mark | 222,512,564 raised, 222,512,564 handled |
| Guest faults by address | 222,511,513 raised, 222,511,513 handled |
| Faults passed to the runtime's handler | 662,965,440 |
| Unexpected faults | 0 |
| Garbage collections | 801,082 |
| Longest heartbeat gap | 0.146 s, below the 2 s threshold |
| Foreground | Never left |
| Crash chaining | Off: mono_set_crash_chaining(FALSE) resolved and returned |
| Dispatcher installed | For SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT |
| Crash reports in Analytics Data from the run window | None |
| Peak memory footprint | 233 MB |
| Memory limit | lowest 8,191 MB, highest 8,192 MB; Game Mode level reached: yes |
| Thermal state over time | fair at 0:00:00, serious at 0:17:09; highest serious |

## Logs

The text of "Copy build and device" (steps 1 and 2, on this package earlier on 2026-12-05):

```
Build
Commit: 4724145f49da6d6d55436960857031300499eda2
Version: 0.1.0 (1050), device test flavor
Configuration: Release
Runtime: Mono
Compilation: Full ahead-of-time
Interpreter: Off
Host import: Framework, the ios-device-test build
Crash chaining: Off: mono_set_crash_chaining(FALSE) resolved and returned
Device
Model identifier: iPhone18,1
iOS version: 27.3
iOS build: 24C5049f
Memory limit: 8,192 MB
Game Mode level: Reached
Entitlements
get-task-allow: true in the code signature; true in the profile
increased-memory-limit: true in the code signature; true in the profile
extended-virtual-addressing: absent in the code signature; absent in the profile
```

The run's record (step 15), from "Copy summary":

```
Paneport signal gate record, format 1
Status: Ended
Version: 0.1.0 (1050), device test flavor
Commit: 4724145f49da6d6d55436960857031300499eda2
Build: Release, Mono, Full ahead-of-time, interpreter: Off
Device: iPhone18,1, iOS 27.3 (24C5049f)
Started (UTC): 2026-12-05T16:44:06Z
Written (UTC): 2026-12-05T20:44:07Z
Target: 4:00:00
Elapsed: 4:00:00 of 4:00:00
Null-reference exceptions: 662,965,440 thrown, 662,965,440 caught
Reads through a null pointer: 662,965,440 made, 662,965,440 caught
Guest faults by mark: 222,512,564 raised, 222,512,564 handled
Guest faults by address: 222,511,513 raised, 222,511,513 handled
Faults passed to the runtime's handler: 662,965,440
Unexpected faults: 0
Garbage collections: 801,082
Longest heartbeat gap: 0.146 s
Foreground: never left
Verdict: PASS
Run of 4:00:00
met: Valid run: the app never left the foreground
met: Duration: 4:00:00 of at least 4:00:00
met: Managed null references: 662,965,440 thrown, 662,965,440 caught
met: Reads through a null pointer: 662,965,440 made, 662,965,440 caught
met: Faults passed to the runtime: 662,965,440 passed, 662,965,440 thrown, 662,965,440 reads made
met: Guest faults by mark: 222,512,564 raised, 222,512,564 handled by the guest path
met: Guest faults by address: 222,511,513 raised, 222,511,513 handled by the guest path
met: Unexpected faults: 0
met: Garbage collections: 801,082
met: Longest heartbeat gap: 0.146 s, below 2 s to pass
met: Dispatcher installed: for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT
Memory limit: lowest 8,191 MB, highest 8,192 MB
Game Mode level reached: yes
Peak memory footprint: 233 MB
Highest thermal state: serious
Thermal state over time: fair at 0:00:00, serious at 0:17:09
End of record
```

## Verdict

| Field | Value |
|---|---|
| Verdict | Pass. Every criterion is met as the record shows: 4:00:00 of continuous running with the app never leaving the foreground; every managed null-reference exception caught; every guest fault handled on the guest path; no unexpected fault, no native crash and no crash report in Analytics Data from the run window; the longest heartbeat gap 0.146 s against the 2 s threshold, so no garbage-collector hang; and the call that turns off Mono's crash chaining resolved and returned, with the dispatcher installed for all six signals. The thermal state, serious from 0:17:09, is stated in the metrics and is not a criterion. The voided earlier attempt does not count. The record is the evidence for recelilious's acceptance of the gate, which is theirs to give (C-0012 section 2). |
| Tester | recelilious |
| Date (UTC) | 2026-12-05 |

# SteamKit2 on the Device Waiver Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Waiver | Claude (Anthropic) for the Paneport project | 2026-12-06T04:10Z |

Back to the [evidence index](README.md).

recelilious waives one clause of the SteamKit2 on the device gate: the time for sign-in, for the sign-ins with Steam Guard and with a QR code, which the [run record of 2026-12-05](2026-12-05-l2-steamkit2.md) did not record. C-0012 section 3 says that only recelilious can waive a gate, and that the waiver is a new evidence record for that gate stating the reason. Nobody ran steps for this record. recelilious gave the decision in a chat, the coordinating session passed it on, and Claude wrote it down here in the L2 continuation session (C-0012 section 2).

The record and its attachments never hold what C-0012 section 4 forbids: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path.

## The gate

The gate (C-0012 section 3, which is authoritative): "A Release device build on Mono with full ahead-of-time compilation completes sign-in with Steam Guard and with a QR code, reads the license list and app information, gets depot keys and manifest request codes, and downloads a manifest and some chunks. The record states the interpreter setting it needed and the time for sign-in and for the manifest download."

## What is waived

Only the time for sign-in of the sign-ins with Steam Guard, by approval in the Steam mobile app and by a code, and with a QR code: the part of the gate's last sentence that the run record could not state. The run did not keep those three times (deviation 1 of the run record).

Everything else stands in the run record, which this waiver does not change:

- the sign-ins with Steam Guard (approval and code) and with a QR code completed, on recelilious's report;
- the time of the sign-in with the saved sign-in, 5.5 s, and the time of the manifest download, 3.4 s;
- the interpreter setting, Off, on a Release build on Mono with full ahead-of-time compilation;
- the license list, the app information, the depot key and the manifest request code, and the manifest and 10 verified chunks.

## The reason

recelilious's words of 13:32 UTC on 2026-12-05, when the missing times came up, as the run record quotes them: "我没法做三个登录，不用记用时了，因为我们之前已经确认过三种方式都正常运行。" ("I can't do the three sign-ins. There is no need to record the times, because we already confirmed earlier that all three methods work.")

## The waiver

At about 04:07 UTC on 2026-12-06 the coordinating session asked recelilious: "SteamKit2 门缺批准、验证码、二维码三种登录的用时，记为豁免还是算通过？" ("The SteamKit2 gate lacks the times of the approval, code and QR sign-ins: record it as waived, or count it as a pass?") recelilious answered: "记为豁免" ("Record it as waived"). So the gate does not count as a pass on the saved sign-in's time; recelilious waived the clause for the three sign-ins, with the reason above. The waiver is not the acceptance of the stage, which stays recelilious's (C-0012 section 2).

## Fields of C-0012 section 4

This record has no run of its own, so it has no steps, metrics, logs or tester. The gate or feature is the SteamKit2 on the device gate of phase 0. The build, the device, the signing route, the sideloading tool, the entitlements, the JIT enabler, Game Mode and the memory limit are those of the [run record](2026-12-05-l2-steamkit2.md).

## Verdict

| Field | Value |
|---|---|
| Verdict | Waived. recelilious waived the time for sign-in of the sign-ins with Steam Guard and with a QR code on 2026-12-06, for the reason above. The rest of the gate stands in the run record. |
| Waived by | recelilious |
| Date (UTC) | 2026-12-06 |

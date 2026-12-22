# Dock Host

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-21T17:30Z |

Back to the [design index](README.md).

This document is the design of M8.2's Dock host (see the [L8 brief](stages/L8-dock-alpha.md#m82-dock-host)), the headless host that lets games which need a running Steam client start while Valve's own code performs every ownership and DRM check (C-0007 sections 3, 5 and 6). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

It grows with the stages of M8.2. S8.2.5 wrote the first section that exists, on Valve's cached state. S8.2.1 adds the interface records and the reading statement of C-0007 section 6 later; no section here says anything about them yet.

## 1. Valve's cached state

C-0007 section 3 says that Valve's client may cache its own login state in its folder inside the prefix, and that Paneport deletes it at every app launch before any session starts, when a Dock session ends, and when the user signs out. That cache is a sign-in token outside the keychain, the bounded exception that C-0001 section 7 item 3 records. This section lists what is deleted and how.

### 1.1 The rule for the table

**The table holds login state only.** A file enters it only if a public source says that the file can hold a credential, a token or a secret derived from one, and each entry names its source. A file that is merely written by Valve's client, such as a log or a cache of web pages, does not enter. The files that Valve's client writes into the prefix in total are a different list, which the L8 device run records (L8 brief, step 8 of the acceptance steps); it is not the table.

**The whole list is unconfirmed until the L8 device run.** The sources are public articles about the client on Windows, and none was checked against the client that runs under Wine on the device. The device run confirms the list or changes it. The deletion code reads the table from one place, `ValveClientCache.Entries` in `Paneport.Steam`, so that a change is one change.

### 1.2 The table

The client folder is the folder of Valve's client inside the prefix. S8.2.1 and S8.2.3 choose it. Until then the placeholder is `drive_c/Program Files (x86)/Steam`, a parameter of `ValveClientCache` with that default. A Wine user folder is `drive_c/users/<name>/`, whatever the name.

| Entry | Root | What it may hold | Source |
|---|---|---|---|
| `ssfn*`: the files directly in the client folder whose names start with `ssfn`, not in a folder below it | Client folder | Steam Guard files, with which a logon skips Steam Guard | fumik0, "Predator The Thief: In-depth analysis (v2.3.5)", malware.news, 2018-10-15, <https://malware.news/t/predator-the-thief-in-depth-analysis-v2-3-5/23582>. Check Point Research, "Infostealer riding the AI Train", 2026-10-23, <https://research.checkpoint.com/2026/infostealer-riding-the-ai-train/>. Xavier Mertens, "Python Infostealer Targeting Gamers", SANS Internet Storm Center, 2023-03-01, <https://isc.sans.edu/diary/Python+Infostealer+Targeting+Gamers/29596> |
| `config/config.vdf` | Client folder | May hold a `ConnectCache` field, with which the account logs on without an authentication prompt | fumik0 2018 (above). Check Point Research 2026 (above) lists it as login-related |
| `config/loginusers.vdf` | Client folder | The remembered accounts, with the `RememberPassword` and `AllowAutoLogin` keys that offline-mode logon uses | k1nd0ne (ForensicXlab), "Video Games Forensics - Steam", 2023-07-05, <https://www.forensicxlab.com/blog/steam>. fumik0 2018. Check Point Research 2026 |
| `local.vdf` | Client folder | `ConnectCache` under `MachineUserConfigStore`: encrypted session data (DPAPI) | Steezus (Reverse Engineering Range), "Video Game Hacks as Malware: Reverse Engineering a Roblox Executor", 2026-06-21, <https://rerange.org/video-game-hacks-as-malware-reverse-engineering-a-roblox-executor/>. McKay Development forum (node-steam-user), topic "Is it possible to extract session data from local.vdf (ConnectCache), to use it on another machine?", 2024-01-02, <https://dev.doctormckay.com/topic/4668-is-it-possible-to-extract-session-data-from-localvdf-connectcache-to-use-it-on-another-machine/> |
| `AppData/Local/Steam/local.vdf` | Each Wine user folder | The same as the line above | The same sources |

**The Windows location of `local.vdf` is unconfirmed.** The sources agree on the file and its content, but they do not agree on its folder: the forensic article names it only in the data folder of the macOS client. So both places are in the table, and the device run says which one exists.

**Never deleted:** anything under `userdata/` or `steamapps/` (saves and game files), and any file that the table does not name, such as `config/DialogConfig.vdf`. A client folder that names `userdata` or `steamapps` is refused when the cleaner is created.

### 1.3 Open items

These stay out of the table, because no source says that they hold login state. The device run may move one into it.

- The registry values under `HKCU\Software\Valve\Steam` (`AutoLoginUser`, `RememberPassword`, `SteamPath`). No source says that any of them holds a credential or a token. So no registry value is deleted and no registry edit happens.
- `htmlcache/` under `AppData/Local/Steam/` holds web cookies and session storage, according to the forensic article of 2023. The Steam web helper writes it, and the Dock host never runs the web helper (C-0007 section 6), so it is not expected to exist.
- `config/remoteclients.vdf` (host names and public IP addresses, according to the same article), `appcache/` and `logs/`.

### 1.4 The three triggers

All three call the same `IValveClientCacheCleaner`, which `Paneport.Core` declares and `ValveClientCache` implements, so that Core never depends on Steam (C-0004 section 2). `NoValveClientCacheCleaner` stands in where a build has no prefixes. `AppServices.ValveCache` carries the cleaner for the head.

1. **App launch**, before any session can start. `AppStart.TryStart` cleans every prefix first, before it starts the memory timer and the shell, and nothing starts a session before the shell has loaded. The cleanup runs on the UI thread and is small: it lists a few folders for each prefix. This also covers a crash or an end of the app by the system, which leaves the state of an earlier session behind. A failure is logged by type and never stops the launch.
2. **End of a session.** `GameSessionController` cleans the prefix that the session used, after the host's stop call has returned and before the launch flow's phase becomes Ended. It runs after every session, also a Direct one, where Valve's client never ran and the cleanup finds nothing. It never runs while the session runs: if the stop call failed, the session may still run, and the next app launch cleans the prefix. A failure never changes how the session ends. Only that session's prefix is cleaned.
3. **Sign-out.** `ValveClientCache.RegisterSignOutStep` registers a step with `ISteamLibrary.AddSignOutStep`. The library runs it after the downloads have stopped and before it deletes the token ([library-and-downloads.md](library-and-downloads.md) section 15), and the step cleans every prefix. The iOS head registers it where it creates the library.

The desktop head has no prefixes and registers none.

### 1.5 Link safety and the log

The deleter walks from a prefix's folder down, one name at a time, and at every step it asks for the name's attributes before it enters or deletes it. A symbolic link, a junction or any other reparse point is skipped and left alone, never entered and never deleted through: a linked folder anywhere on the way, including the prefix folder itself, and a linked file. A name that is a folder is never deleted. Only a regular file is deleted. It follows the rule of the save export ([save-export.md](save-export.md)), which follows no link, and it applies that rule at every step, since this walk deletes.

Names match without regard to case, because Wine keeps the case that a program wrote. The prefixes under the prefixes folder are those whose names consist of letters, digits and hyphens, which leaves out a staging folder of a prefix install that is running or was cut short. A file that cannot be deleted is counted and logged by the exception's type, and the others go on. A cleanup returns three counts: deleted, skipped (a link or a folder where a file was listed) and failed.

The log holds counts and exception types only, never a path or a file name, because a Wine user folder's name can be a person's name (C-0010).

`CleanPrefix` trusts its argument no further than the listing of the prefixes folder: the folder's parent must be the prefixes folder and its name must be a prefix's, or it is counted as skipped, logged without a path, and left alone. An entry that vanishes between the listing of a folder and the read of its attributes counts as failed for itself, and the walk of the folder goes on.

**The sign-out trigger can overlap a running session.** S8.2.6 lets the user sign out during a Dock lease, and the sign-out step does not wait for the session. A file that Valve's client holds open then fails to delete and counts as failed, and the step skips nothing for it. The cleanups at the end of the session and at the next launch cover the gap. Between the check of a name and its deletion, Valve's client could also put a link in place in a prefix that it is running in; the cleanups after the session do not have that gap, and the sign-out one accepts it.

### 1.6 Why `src/native/host` is not touched

The brief for S8.2.5 names `src/native/host` next to `src/Paneport.Steam`. The coordinator agreed on 2026-12-21 that the deletion runs from .NET instead: the session-ended event already reaches the .NET launch flow, which holds the prefix's folder, and the app's start and the sign-out are .NET code. So no host ABI, bridge member or fork number is taken, and no contract changes. The decisive cases are the same either way: the end of a session and the next launch after a crash both reach the cleaner.

Nothing in this section comes from the code of any other product; the sources are public articles about the client's files (C-0001 section 6).

### 1.7 What is not verified

The tests run on fake prefixes of synthetic files. Whether Valve's client under Wine writes these files, in these places, whether it writes others that hold login state, and whether the cleanup leaves a state from which Valve's client signs in without the token are checked only on the device (L8 brief, step 8 of the acceptance steps).

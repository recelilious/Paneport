# C-0007 Steam Integration

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.9 |
| Date | 2026-12-31 |
| Owner | recelilious |

This contract defines how Paneport signs in to Steam, shows the user's library, downloads and updates games and launches them, and where the compliance boundary lies. The research behind it is in [steam_integration.md](../research/steam_integration.md) and [steam_launch_single_process.md](../research/steam_launch_single_process.md).

## 1. Principles

1. Valve's own code performs ownership checks and DRM checks. Paneport never bypasses, emulates or modifies any DRM (C-0001 section 7). Where Valve's client is not in a session, nothing of Paneport answers in its place.
2. The user's credentials go only to Valve's servers.
3. Valve's binaries come only from Valve's servers, on the user's device. They are never committed or bundled (C-0003 section 8).
4. Paneport writes game files only with content from Valve's depots, verified against the manifest, and never patches or alters them otherwise. The exception is what the user changes in the file manager, within the rules of C-0004 section 4.

## 2. Components

| Component | Location | Role |
|---|---|---|
| Steam service | `src/Paneport.Steam` | Sign-in, licenses, app information, depot downloads and updates, built on SteamKit2 (LGPL-2.1-only). |
| Library manager | `src/Paneport.Core` | Install state, updates, disk space, classification and launch decisions. |
| Platform glue | `src/Paneport.iOS` | The keychain token store and background download tasks, behind interfaces declared in Paneport.Core. |
| Dock host | `src/guest/dockhost` | A headless host that loads Valve's genuine `steamclient64.dll` inside the Wine session, so games that need a running Steam client can start. |

**How the download code is written.** It is written against SteamKit2's public API and documentation and our own design document. DepotDownloader is GPL-2.0: nobody writing Paneport.Steam opens its source, and none of its code is copied, translated or used as a template. The published research summarizes DepotDownloader's behavior; that summary may be used only for observable behavior, not as a code outline.

**Fallbacks.** If the "SteamKit2 on the device" gate fails (C-0012 section 3), the proposed fallback is a protocol client of our own. If the "signal dispatcher" gate fails, the proposed fallback changes how Steam runs in the app. In both cases recelilious decides, and this contract and C-0004 change first.

## 3. Sign-in

- **Default:** account name and password, confirmed by approving the sign-in in the Steam mobile app, which works on the same phone. Entering a Steam Guard code from the authenticator or from email is the fallback.
- **QR code** sign-in is offered for users whose Steam mobile app runs on another device, since a phone cannot scan its own screen.
- Sign-in requests a refresh token for the platform type that Valve's client accepts, so the Dock host can use the same token.
- The refresh token is the only secret kept, in the keychain (C-0004 section 4). Passwords are never stored. The keychain also keeps a random identity of the installation, from which the machine identity and the login ID that each logon sends to Steam are derived. It is no sign-in value and holds no personal data: it comes from a random number generator, never from the device. Signing out keeps it, so that Steam sees the same device at the next sign-in. Deleting the app does not necessarily remove it, since iOS may keep an app's keychain items after the app is deleted.
- The Dock host receives the token from the native host in memory, through `pp_steam_set_token` and the Wine bridge (C-0005). Paneport's own code, including the Dock host, never writes the token to the Wine prefix or any other file.
- Valve's client may cache its own login state in its folder inside the prefix. Paneport deletes that state at every app launch before any session starts, when a Dock session ends, and when the user signs out. The Dock host design document lists those files, and the phase 4 gate confirms the list (C-0012).
- That cache is a sign-in token outside the keychain. It is the bounded exception that C-0001 section 7 item 3 records.
- Signing out deletes the token from the keychain and the cached state above.
- Paneport itself sends no telemetry about the user's account or library anywhere. What SteamKit2 and Valve's client send to Valve while signing in and running games is outside Paneport's control.
- Paneport.Desktop never stores a Steam token on disk; a token obtained on Windows lives in memory for that run only.

## 4. Library, downloads and updates

- The library lists owned apps that have Windows depots, built from the user's licenses and Steam's app information.
- **Covers.** The app shows the cover of each Steam title in the library. The picture's file name comes from Steam's app information, and the file is loaded over https from Valve's public picture servers, with no account, token or cookie in the request. It is loaded when a row first shows it. The pictures lie in `Library/Caches/Paneport/covers/` (C-0004 section 4), 200 MB at most, where those that were not shown for the longest time go first; signing out of Steam deletes them all. They are shown only on the user's own device, and never enter the repository, a log, an export or a picture that CI keeps. A title without a cover, or one whose cover cannot be loaded, gets a plain one made from its name.
- Downloads fetch depot manifests and content chunks from Valve's content servers, and check every chunk against the hash in its manifest.
- Downloads resume after interruption. Before a download starts, the free space must cover the install size plus a safety margin.
- A download the user starts continues in the background through `BGContinuedProcessingTask` (iOS 26 and later) and reports its progress. iOS may queue or expire that task, and the user can cancel it from its Live Activity, which runs the expiration handler. Closing the app in the app switcher always cancels it without notifying the app. The download therefore saves its resume state continuously as chunks complete, and resumes from that state the next time the app runs. Downloads the user did not start, such as automatic updates, run only while the app is open.
- Updates come from the current depot manifests. A title with a pending update launches only after the update has finished. The Dock host never downloads game content.
- Installed games live in the library folder (C-0004 section 4), with Steam app manifests that Valve's client recognizes.
- Before the Dock host signs in, Paneport.Steam pauses its downloads and signs off, and it reconnects when the session ends. Whether both can stay signed in at once is settled by a device test (C-0012) and then by a change to this contract.

## 5. Classification and launch

Before the first launch, the library manager classifies the title by reading its files and, for a Steam title, what Steam says about it, never changing anything:

- **Steam API:** whether `steam_api.dll` or `steam_api64.dll` is present anywhere in the install folder, or is imported by any program file in it. Engines such as Unity and Unreal load it at run time, so the main program's import table alone is not enough. For a title not obtained through Steam only such a file counts, not an import and not what could not be ruled out.
- **SteamStub:** whether the main program carries a SteamStub wrapper. For a Steam title, another program file that has the wrapper's section counts too. The section's name comes from one public report, so a wrapper may be missed. The game then starts unchanged, with its protection in it.
- **`steam_appid.txt`:** whether the game ships one. It is recorded, never created.
- **CEG:** cannot be detected by reading the game's files. It is set by hand in the title's compatibility entry, and CEG support is verified title by title. For a Steam title without a reviewed value, the app takes it from what Steam says about the installed build: the file flag `CustomExecutable` in the depot manifests, and the keys `cegpublickey`, `checkguid` and `checkguids` in the app information. One of them is enough for `yes`. The file flag gives `yes` also where a reviewed entry says `no`, because the entry may come from an older build. The app records `no` only when it has read the manifest of every installed depot and the whole app information, also that of another app from which a depot comes, and has found none of them; any gap leaves `unknown`. Valve documents none of these signs, so one may be missing. The game then starts unchanged, with its protection in it. For a title not obtained through Steam it stays `unknown` on the device, which closes no start.

Rules for the classifier:

- It is written from public PE format documentation. The source code of DRM-removal tools such as Steamless is never read.
- Its tests use only synthetic files generated by our own code (C-0011 section 1). Real game or Valve files are checked only on the device, and the results go into evidence records, never into git.
- The result is stored in the device's compatibility layer (C-0008 section 1). What the app takes from Steam's data for the `ceg` value and for the program that Steam names (below) is kept beside the installed depot manifests instead. It counts only for exactly these manifests and is deleted with them. Except for the file flag of CEG named above, a value set in the reviewed repository entry wins over the computed one while the device runs the program that the entry was reviewed for (C-0008 section 1).

**Warn, do not refuse.** What the classification finds, or cannot rule out, is a reason to tell the user, not to refuse the start. On its account the app refuses a start only in the cases that this section names. When a start failed, or the program ended early, the app says what it knows of the cause, and calls only likely what is only likely.

| Path | Used for | How |
|---|---|---|
| Direct | Games with no Steam API, no SteamStub and no CEG, a Steam title that the user starts without Steam, and a title not obtained through Steam (both below) | The program named in the compatibility entry, or for a Steam title without an entry the program that Steam's own launch options name, or the one that the user chose (C-0008 section 5), starts directly in the Wine session. |
| Dock | Every other game, including any whose classification is uncertain | The Dock host starts first, loads Valve's `steamclient64.dll`, signs in with the refresh token and checks the license. For CEG titles it asks Valve's client to prepare the user's executables. It then calls Valve's own launch function, which starts the title's default launch option. The game's own `steam_api` connects to it as on a PC. |

**A start without Steam.** The user may choose, for one title at a time, to start a Steam title on the Direct path although its classification sends it to the Dock path, because of the Steam API, a SteamStub wrapper or CEG, each found or not ruled out. The program then runs as Steam installed it, with any protection in it, and Paneport gives it no Steam client to find, as on a PC on which Steam was never installed. Whether it goes on is for the game and its protection to decide. Before the user chooses, the app says what will be missing, and that a title with such a protection will most likely not open. The app allows the start only while all of these hold, and looks at them again before every such start:

- (a) The title is installed, its files could be read, and its program is known: a compatibility entry, Steam or the user names it (C-0008 section 5).
- (b) The library (section 4) lists the title among the apps that the account owns. Without a connection the last list counts. After signing out there is none. This is a condition of Paneport's own and answers no check of Steam's.
- (c) No update is pending, and the title's program files are the ones that Steam delivered. Every program file in the title's folder, and a `steam_appid.txt` if there is one, is named by an installed depot manifest and has exactly the content that the manifest gives, and no program file that a manifest names is missing. A link, or a file that cannot be read, refuses the start. The app does not look at drive `C:` and the registry, which the user and other programs can change.

The app puts nothing in Steam's place: no file, no library, no variable, no registry value, and no answer to what the game asks of Steam. It does not start the game again by itself in another way. The title's classification and its `launch` value stay as they are.

**A title not obtained through Steam.** It can use only the Direct path, and the app refuses it only when a file with the name of one of the Steam API's two libraries is in its folder. Such a file can be Valve's own or one that replaces it, and the app cannot tell them apart. A program that imports the library while no such file is there does not refuse the title; it starts and does not find the library. Neither does a SteamStub wrapper; the app then says before the start that the program will most likely not open. Nothing lists the files that such a title should have, so the app never refuses it because files may be missing.

Never allowed: placing a `steam_appid.txt` file or setting environment variables to skip a launch check, replacing any `steam_api` library, removing SteamStub or CEG, or patching any program file.

## 6. Dock host rules

- Valve's client packages are downloaded on the device from Valve's official client update servers.
- Every supported client build is pinned by its SHA-256 hash and size in `src/guest/dockhost/client-pins.json`, which ships in the app. The app never downloads pins. Adding a build is a reviewed change with an evidence record of a Dock launch on that build (C-0012).
- On an unknown build the Dock host refuses to run and says why. There is no fallback.
- The interface definitions the Dock host uses are written by us. The design document records, for each client build, every interface slot and signature and how it was established. It never contains disassembly or decompiled code (C-0003 section 5).
- Nobody who writes the Dock host or its design document reads the source code of madeira-dock, Madeira or their forks, SteamRE/open-steamworks or its forks, OpenSteamClient/OpenSteamworks, the Steam helper of Valve's Proton, or the Steamworks SDK headers. Only their READMEs and public documentation may be read (C-0001 section 6).
- **One source for interface facts.** Only one separate session, the reader, may open source files of OpenSteamClient/OpenSteamworks, at one commit that the design document names, in the folders `OpenSteamworks` and `OpenSteamworks.Data` only, which carry the MIT license. It writes an interface record, a file of its own beside the design document, that holds facts only: the names of functions, the place of a function in its interface, its parameters and results, and the numeric values that the client expects. It copies no code, no comment and no file structure. The record names for each fact the file that it comes from, and says openly what is doubtful about the project's own origin. The reader writes neither the Dock host nor its design document, and whoever writes them works from the record and never opens the project.
- **The record is a list of candidates.** A fact counts as established only when a test build on the iPhone has confirmed it on the pinned client build. The first round makes only the harmless calls: loading the library, getting a client object and shutting it down. In that round nobody signs in, and no token is in the process. A test that needs the user's account follows only after recelilious has agreed to it.
- No session runs `steam.exe` or the Steam web helper, `steamwebhelper.exe`, and the Dock host never loads them. In every session, whether it runs a game on either path of section 5 or a setup task (C-0004 section 1), the Wine fork refuses to create a process when the program file that the request resolves to has either name, compared without case, in whatever folder it lies. This covers the program that the session launches first and every program that another program starts. The caller gets a failed start, and no process is made. The rule is Paneport's own: it needs no entry in a title's `blockedExecutables`, and no field of a title's entry lifts it (C-0008 section 2). It is no way around a check: Steam and DRM checks run unchanged against the client library that the Dock host loads, or they fail. A title that cannot run without one of the two programs, such as one that starts its game through a `steam://` address or `steam.exe -applaunch`, is not supported.
- 32-bit titles that use the Steam API are not supported through the Dock host until a design document and a change to this contract cover them.

## 7. Later work

- On the Dock path, cloud saves, achievements and multiplayer are handled by Valve's client and are verified title by title. Whether Direct-path games get cloud saves through SteamKit2 is decided by a later change to this contract.
- The Steam overlay, Steam Workshop and family sharing are not supported at first.
- Games that need anti-cheat stay out of scope (C-0001 section 5).

## 8. Legal position

recelilious accepted the first two tiers below on 2026-10-28. This section records the project's decision; it is not legal advice.

| Tier | What | Status | Residual risk |
|---|---|---|---|
| 1 | Valve's genuine client code, driven by the Dock host | Accepted | Steam Subscriber Agreement section 2.G forbids reverse engineering and may cover working out the client's interface layout; whether it does is untested. Section 2.G(ii) on adding components and section 4.B on unauthorized third-party software may apply to the Dock host. Valve may terminate the account. Valve does not support the platform. |
| 2 | A protocol client (SteamKit2) for sign-in and downloads | Accepted | Steam Subscriber Agreement sections 2.G(ii), 4.B and 4.C on their face. The research found no legal action against such clients up to 2026-10-27. |
| 3 | steam_api emulation, SteamStub or CEG removal, program patching | Forbidden | Circumvention under DMCA section 1201. |

**A start without Steam** (section 5) belongs to none of these tiers: it drives, emulates and removes nothing of Valve's. What remains is this. Section 2.A of the Steam Subscriber Agreement says that running the Steam client may be required, without saying when, and the agreement, as read on 2026-12-31, nowhere speaks of a start without it. Section 4.B forbids unauthorized third-party software and tampering with how Steam or its content runs; whether it covers such a start is untested. A game may ask only Steam whether the user owns it, and may go on when no Steam answers. Whether Valve or a publisher would object is untested. recelilious accepted this on 2026-12-31.

**A program with protection in it.** Section 5 also lets the user start a program that carries a SteamStub wrapper or CEG, from Steam or not. It starts as it is: nothing of the protection is removed, answered or replaced, and the protection decides whether the program goes on. That belongs to none of the tiers either. Whether Valve or a publisher would object to it is untested. recelilious accepted this on 2026-12-31 as well.

## Change log

| Version | Date | Notes |
|---|---|---|
| 0.1 | 2026-10-28 | First draft |
| 1.0 | 2026-10-28 | Accepted by recelilious |
| 1.1 | 2026-11-01 | Accepted by recelilious. Section 5: a value set in the reviewed repository entry wins over the computed one only while the device runs the program that the entry was reviewed for, together with C-0008 1.1, from stage M6.4. |
| 1.2 | 2026-11-26 | Accepted by recelilious. Comes from stage M2.3 and from recelilious's decision of 2026-11-23. Section 3: the keychain also keeps a random identity of the installation, which is no sign-in value, holds no personal data and survives sign-out. |
| 1.3 | 2026-12-05 | Accepted by recelilious. Comes from stage M6.5 and from recelilious's decision of 2026-12-04. Section 5: for a title not obtained through Steam, the user may declare on the device that its main program has no CEG (C-0008 1.2). |
| 1.4 | 2026-12-22 | Accepted by recelilious. Follows the direction that recelilious chose on 2026-12-21. Comes from stage M8.1. Section 6: no session runs `steam.exe` or `steamwebhelper.exe`; the Wine fork refuses both by file name in every session, as the launched program and as a child, the Dock host still never loads them, and a title that cannot run without them is not supported. The refusal comes with stage S8.1.6. |
| 1.5 | 2026-12-22 | Accepted by recelilious. Comes from stage M8.2 and from recelilious's decision of 2026-12-22 on the sources of the Dock host's interface definitions. Section 6: one separate session may read OpenSteamClient/OpenSteamworks, at one commit and in its two MIT folders, and records facts only; whoever writes the Dock host or its design document works from that record and never opens the project; each fact counts only after the iPhone has confirmed it, first without a sign-in and without a token in the process. The list of sources that stay closed now also names that project, the forks of SteamRE/open-steamworks and the Steam helper of Valve's Proton. |
| 1.6 | 2026-12-26 | Accepted by recelilious. Comes from the design of the interface that recelilious approved on 2026-12-23. Section 4: the app loads the covers of the library's Steam titles from Valve's public picture servers, without the account, and keeps them only in its cache. |
| 1.7 | 2026-12-27 | Accepted by recelilious. Comes from the review of the pull request that brought the three changes of 2026-12-26 (#280): this sentence no longer agreed with them. Section 1: what the user changes in the file manager, within the rules of C-0004 section 4, is no change by Paneport. |
| 1.8 | 2026-12-31 | Accepted by recelilious, together with C-0008 1.9. Comes from recelilious's decision of 2026-12-31 that a game from Steam with the Steam API in its files may be tried on the phone without Steam. Section 1: where Valve's client is not in a session, nothing of Paneport answers for it. Section 5: for a Steam title without a reviewed value the app takes `ceg`, and without an entry the program, from what Steam says; the section of a SteamStub wrapper counts in every program file of a Steam title, and the file flag of CEG counts whatever an entry says; the start without Steam and its conditions. Section 8: the risk that remains with it. |
| 1.9 | 2026-12-31 | Accepted by recelilious, together with C-0008 1.11. Comes from recelilious's request of 2026-12-31 to let the player start a game and look at the error afterwards, instead of refusing the start. Section 5: the app warns and refuses only in the named cases; a Steam title with a SteamStub wrapper or CEG, found or not ruled out, may be started without Steam like one with the Steam API; the user may choose the program; a title not obtained through Steam is refused only when a file of the Steam API is in it, never because files may be missing, and the user declares nothing about CEG any more; the app names the likely cause of a start that failed. The conditions (b) and (c) and the paragraph on what is never allowed stay as they were. Section 8: the risk of starting a program with protection in it. |

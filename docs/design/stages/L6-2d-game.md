# L6 A 2D game

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-29T00:46Z |

Back to the [development plan](../development-plan.md).

## Stage status

| Stage | Title | Level | Status | Branch or PR | Last session |
|---|---|---|---|---|---|
| L6 | A 2D game | Large | Planned | | |
| S6.0.1 | L6 smoke program | Small | Done | [#100](https://github.com/recelilious/Paneport/pull/100) | 2026-12-15 |
| M6.1 | Input stack | Medium | Done | [#93](https://github.com/recelilious/Paneport/pull/93), [#92](https://github.com/recelilious/Paneport/pull/92) | 2026-12-13 |
| S6.1.1 | Input queue and API | Small | Done | [#93](https://github.com/recelilious/Paneport/pull/93), [#92](https://github.com/recelilious/Paneport/pull/92) | 2026-12-13 |
| S6.1.2 | GameController capture | Small | Done | [#93](https://github.com/recelilious/Paneport/pull/93) | 2026-12-13 |
| S6.1.3 | Gamepad path into Wine | Small | Done | [#92](https://github.com/recelilious/Paneport/pull/92) | 2026-12-13 |
| S6.1.4 | Keyboard and mouse in the driver | Small | Done | [#92](https://github.com/recelilious/Paneport/pull/92) | 2026-12-13 |
| S6.1.5 | Virtual gamepad overlay | Small | Done | [#93](https://github.com/recelilious/Paneport/pull/93) | 2026-12-13 |
| S6.1.6 | Touch-to-mouse mode | Small | Done | [#93](https://github.com/recelilious/Paneport/pull/93) | 2026-12-13 |
| S6.1.7 | XInput reader test program | Small | Done | [#93](https://github.com/recelilious/Paneport/pull/93), [#92](https://github.com/recelilious/Paneport/pull/92) | 2026-12-13 |
| M6.2 | Audio stack | Medium | Done | [#82](https://github.com/recelilious/Paneport/pull/82) | 2026-12-05 |
| S6.2.1 | RemoteIO output | Small | Done | [#82](https://github.com/recelilious/Paneport/pull/82) | 2026-12-05 |
| S6.2.2 | Audio session and interruptions | Small | Done | [#82](https://github.com/recelilious/Paneport/pull/82) | 2026-12-05 |
| S6.2.3 | Endpoints | Small | Done | [#82](https://github.com/recelilious/Paneport/pull/82) | 2026-12-05 |
| S6.2.4 | Tone test program | Small | Done | [#82](https://github.com/recelilious/Paneport/pull/82) | 2026-12-05 |
| S6.2.5 | XAudio2 path | Small | Done | [#82](https://github.com/recelilious/Paneport/pull/82) | 2026-12-05 |
| M6.3 | Memory governor and file-backed tier | Medium | Done | [#71](https://github.com/recelilious/Paneport/pull/71), [#78](https://github.com/recelilious/Paneport/pull/78) | 2026-12-04 |
| S6.3.1 | Limit sampler | Small | Done | [#71](https://github.com/recelilious/Paneport/pull/71) | 2026-12-04 |
| S6.3.2 | Reported physical memory | Small | Done | [#71](https://github.com/recelilious/Paneport/pull/71), [#78](https://github.com/recelilious/Paneport/pull/78) | 2026-12-04 |
| S6.3.3 | File-backed tier | Small | Done | [#71](https://github.com/recelilious/Paneport/pull/71), [#78](https://github.com/recelilious/Paneport/pull/78) | 2026-12-04 |
| S6.3.4 | Governor policy | Small | Done | [#71](https://github.com/recelilious/Paneport/pull/71) | 2026-12-04 |
| S6.3.5 | Pressure and thermal events | Small | Done | [#71](https://github.com/recelilious/Paneport/pull/71) | 2026-12-04 |
| M6.4 | Compatibility database core | Medium | Done | [#11](https://github.com/recelilious/Paneport/pull/11) | 2026-11-01 |
| S6.4.1 | Title schema | Small | Done | [#11](https://github.com/recelilious/Paneport/pull/11) | 2026-11-01 |
| S6.4.2 | Typed model and loader | Small | Done | [#11](https://github.com/recelilious/Paneport/pull/11) | 2026-11-01 |
| S6.4.3 | Precedence rules | Small | Done | [#11](https://github.com/recelilious/Paneport/pull/11) | 2026-11-01 |
| S6.4.4 | Device layer store | Small | Done | [#11](https://github.com/recelilious/Paneport/pull/11) | 2026-11-01 |
| S6.4.5 | Fixtures | Small | Done | [#11](https://github.com/recelilious/Paneport/pull/11) | 2026-11-01 |
| M6.5 | Game import and session flow | Medium | Done | [#77](https://github.com/recelilious/Paneport/pull/77), [#81](https://github.com/recelilious/Paneport/pull/81) | 2026-12-05 |
| S6.5.1 | Import pipeline | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77) | 2026-12-05 |
| S6.5.2 | PE classifier and synthetic PE generator | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77) | 2026-12-05 |
| S6.5.3 | Local title entries | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77) | 2026-12-05 |
| S6.5.4 | Launch flow | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77) | 2026-12-05 |
| S6.5.5 | Relaunch prompt | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77) | 2026-12-05 |
| S6.5.6 | In-game menu | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77) | 2026-12-05 |
| S6.5.7 | HUD and frame-time counters | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77), [#81](https://github.com/recelilious/Paneport/pull/81) | 2026-12-05 |
| S6.5.8 | Metrics export and summary tool | Small | Done | [#77](https://github.com/recelilious/Paneport/pull/77) | 2026-12-05 |
| M6.6 | Performance pass for the test game | Medium | In progress | [#134](https://github.com/recelilious/Paneport/pull/134), [#138](https://github.com/recelilious/Paneport/pull/138), [#141](https://github.com/recelilious/Paneport/pull/141) | 2026-12-17 |
| S6.6.1 | Case-insensitive file lookup cache | Small | Done | [#196](https://github.com/recelilious/Paneport/pull/196) | 2026-12-21 |
| S6.6.2 | Per-title translator options | Small | Done | [#138](https://github.com/recelilious/Paneport/pull/138) | 2026-12-17 |
| S6.6.3 | Graphics settings from the entry | Small | Done | [#138](https://github.com/recelilious/Paneport/pull/138), [#141](https://github.com/recelilious/Paneport/pull/141) | 2026-12-17 |
| S6.6.4 | Thread quality of service | Small | Done | [#138](https://github.com/recelilious/Paneport/pull/138), [#221](https://github.com/recelilious/Paneport/pull/221) | 2026-12-22 |
| S6.6.5 | Test title's compatibility entry | Small | Planned | | |
| S6.6.6 | On-screen layout field | Small | Done | [#134](https://github.com/recelilious/Paneport/pull/134) | 2026-12-17 |

## L6 A 2D game

| Field | Value |
|---|---|
| Level | Large |
| Depends on | L5 |
| C-0012 gate | Phase 2, "A 2D game" (C-0012 section 3) |
| Size | M, for the integration session's own work (plan section 2.5). Plan section 5.1 gives Large stages no size. |
| Branch | `feat/l6-2d-game` |
| Decisions needed | D6: the test title, which is Gunbrella since 2026-12-23. M6.6 needed the same decision. See also the question on `ceg` for local titles in M6.5. |

**Goal.** Show on the iPhone that Paneport runs a real game that the user brought in. An imported 2D or indie Direct3D 11 game plays for 10 minutes on an iPhone 17 Pro with a median of at least 55 fps and a 1% low of at least 45 fps, and the app is not killed for memory (C-0012 section 3). This is the roadmap's phase 2 milestone, a game "imported locally rather than through Steam" (roadmap, phase 2). It closes the loop of single-process Wine, the translator, graphics, input, audio and the memory governor.

The title comes from D6, and it is Gunbrella. It has to fit what the runtime can do at this point:

- It is a 64-bit (x86-64) Windows program. 32-bit guests come in M7.3.
- It renders with Direct3D 11, as the gate asks. DXMT covers Direct3D 10 and 11 (C-0004 section 2), and the Direct3D 9 path is still open (plan section 8).
- It was obtained outside Steam, for example as a DRM-free copy. It is then a `local-` title (C-0008 section 1) and uses the Direct path (C-0007 section 5).
- Its folder holds no Steam marker: no `steam_api.dll` or `steam_api64.dll` anywhere in it, and no SteamStub on its main program. The app refuses a local title that shows one (C-0008 section 5).
- It runs as one Windows process with no launcher. Several pseudo-processes come in M8.1.
- It needs neither Microsoft's redistributable runtimes nor .NET through Wine Mono. Both stay in the backlog (plan sections 7.5 and 10).
- It has no anti-cheat (C-0001 section 5).
- It can be played with a controller, and ideally with touch.
- It needs far less than the memory limit. The research cites about 3,200 MB for one well-known 2D title (process_and_memory_model.md Q6).

**The title: Gunbrella, the version from GOG.** recelilious chose it on 2026-12-23 (plan section 4.2, D6). Its installed folder and one run of about five minutes on Windows gave these facts. **Whether it starts in Paneport is not known yet.**

| What | Gunbrella |
|---|---|
| Program | `Gunbrella.exe`, x86-64, started without arguments. The engine is GameMaker, with the game compiled to native code |
| Graphics | Direct3D 11: the program imports `d3d11.dll` |
| Steam | No `steam_api.dll` or `steam_api64.dll`, and no other file of a copy protection was seen. The app looks for SteamStub itself, in step 6 |
| Processes | One. It has no launcher, and no second process appeared in the run |
| Other programs in the folder | One, the uninstaller. No anti-cheat was seen |
| Runtimes | All 20 DLLs that it imports belong to Windows. It imports Media Foundation, but no video file was found and no video decoder was loaded |
| Controller | It worked on Windows. The game loads XInput and DirectInput, and which of the two it reads is not known. Paneport passes controllers through XInput only ([input.md](../input.md) section 5) |
| Window | It opens in a window of 640 x 360 |
| Memory | At most 840 MB committed on Windows |

**What recelilious will see.**

- The game folder, imported through the Files app, in Paneport's library with its name and size.
- Its details: no Steam API, no SteamStub, no `steam_appid.txt`, CEG "no", and the Direct launch path.
- A clear refusal for a test folder that carries a Steam marker.
- The game full screen with sound, after the usual JIT setup with StikDebug.
- Play with a controller, and with the on-screen gamepad and touch-to-mouse when no controller is connected.
- A HUD with the frame rate (median and 1% low), memory (footprint, limit and Game Mode) and the thermal state.
- A 10-minute measurement whose result meets the gate.
- The relaunch prompt after the game ends.
- A diagnostics export that can be saved on Windows.

**Acceptance steps.**

You need:

- the iPhone 17 Pro with Developer Mode, StikDebug with its pairing file, and LocalDevVPN (plan section 4.1);
- the install route recorded for L1, for example AltServer on Windows with AltStore 2.2 or later (C-0009 section 5);
- the D6 game folder on Windows;
- a Bluetooth controller (an Xbox or PlayStation pad, or an MFi controller), and optionally a Bluetooth keyboard and mouse;
- Low Power Mode turned off, because it caps the display at 60 Hz (avalonia_ui_layer.md section 3.1).

**Two sittings.** The gate comes first: steps 1 to 7, 12, 13 and 15 to 18. The rest is for another day: steps 8 to 11, 14 and 19 to 21. Paneport runs one Windows session each time it is open, so each program and each start of the game needs Paneport to be closed and opened again.

**Heat can fail the gate.** At the thermal state "serious" the app limits every game to 30 frames per second, and at "critical" to 20. The limit is relaxed only after the phone has been cooler for 60 seconds ([memory.md](../memory.md) section 4). One minute at 30 fps and nine at 60 make about 5% of the frames slow, so the 1% low is then 30 fps while the median still reads 60. In [L5](../../evidence/2026-12-20-l5-one-triangle.md) a run began at "serious", and what had heated the phone was not recorded. For the gate, therefore:

- the phone is cool, unplugged and out of its case, and charged enough for the sitting;
- no other long program ran shortly before, and step 8 above all did not;
- the measurement starts only when the HUD says "thermal: nominal" or "thermal: fair", and no line of it says "because the phone is hot".

If the limit comes during the measurement, play on to the end and record the run as it is. The limiter has no switch, and players get it too. recelilious decided on 2026-12-24 how such a run counts: the limit stays on during the gate, and a measurement that misses the figures because the phone got hot counts as not passed. Then the cost of each frame is brought down, and the ten minutes are measured again.

Steps:

1. Install the device test app from the integration session's pull request through the L1 install route. It is the full app plus developer screens, and it replaces the main app because both share one bundle identifier (plan section 7.3). Expected: Paneport opens on the iPhone.
2. Open Diagnostics and note the values the evidence record needs, read the same way as for the L5 record: the model identifier, the iOS version and build, the build's commit hash and version, and the values of `get-task-allow`, `increased-memory-limit` and `extended-virtual-addressing` in the installed app. Expected: the model identifier is `iPhone18,1` (iPhone 17 Pro), and `get-task-allow` and `increased-memory-limit` are true. If the JIT setup page warns that JIT has not been verified on this iOS build (C-0006 section 6), note that too.
3. Copy the game folder from Windows into the Import folder inside Paneport's folder under On My iPhone in the Files app (`Documents/Import/`, C-0004 section 4). A USB drive works if it is formatted exFAT, APFS, FAT32 or macOS Extended. iOS cannot read NTFS. File Sharing from the computer is another route (precedents_and_ux_layer.md KQ5). Expected: the Files app shows the folder.
4. On Windows, generate the synthetic Steam-marked test folder with `dotnet run tools/SyntheticPe.cs -- steam-api-file <folder>`, where the folder is empty or does not exist yet (`tools/README.md`). Copy it to the iPhone the same way. It holds only our own synthetic files, never a Valve file (C-0011 section 1). Expected: the Files app shows it.
5. On Library, tap "Add a game". Tap the game's folder under "Waiting in the Import folder", and choose the "Program to start". The list has two programs: take `Gunbrella.exe`, not the uninstaller. Type "Gunbrella" as the "Name in the library", which gives the title ID `local-gunbrella`, and tap "Add to the library". Expected: the page shows the folder's size, then a progress bar, then "... is in the library." Library lists the game by its name, as "Installed". An imported game's row shows no size.
6. Tap "Open the game's page", or open the game from its row in Library. Unless the bundled entry sets `ceg`, the page says that `ceg` is unknown; tap "It has no Steam copy protection" if that is true of the game. Expected: "Launch path" then reads "Direct", and the page gives no reason for a refusal. It has no row for the Steam API, SteamStub, `steam_appid.txt`, CEG or the rating: a marker shows only as a reason for a refusal.
7. Import the synthetic folder and tap "Open the game's page". Expected: "Launch path" reads "Cannot start", "Play" cannot be used, and the page names the marker it found, such as "steamApi is true: ..." (C-0008 section 5). Tap "Remove from the library", then "Remove it". Expected: it leaves the library.
8. On another day than the gate, or after it, because ten minutes of drawing warm the phone: open Developer, Console, and tap `smoke.exe --seconds 600` under Programs, the 10-minute entry of the L6 smoke program (S6.0.1). Expected: the console offers "Open JIT setup", and the JIT setup runs and ends as in step 12. A rotating triangle then fills the screen and a steady tone plays. With the controller connected, the left stick changes the rotation and the bottom face button changes the color.
9. While the tone plays, start Siri and dismiss it. Expected: the tone stops while Siri is active and comes back afterwards.
10. Tap "End program" in the status line at the top; the console's game screen has no in-game menu. Then open the game's page. Expected: the Console page still shows the program's output, with the memory status it printed and any controller states it read. The game's page says that a game already ran since Paneport was opened, and nothing else can be started in this launch (C-0004 section 1). The relaunch prompt chosen in D9 belongs to a game's session, so step 16 checks it.
11. Close Paneport and open it again. Stay on Library for about 10 seconds, then open Developer, Memory (M6.3), and tap "Read the memory status". Expected: it shows the memory limit and whether the Game Mode level is reached. Another project saw the limit rise to about 8,192 MB a few seconds after the app came to the front, on a different model (process_and_memory_model.md Q6). Record what you see. A lower limit is not a failure in itself.
12. On the game's page, tap "Graphics settings" and choose "Full resolution", "Upscaling" off, and "60 frames per second" under "Frame rate limit". Go back and tap "Play". When the page says "Enable JIT, then start the game again.", tap "Set up JIT" and enable JIT. That does not start the game: go back to its page, hold the phone upright, tap "Play" a second time, and note how long the game takes to reach its menu. There, turn on full screen in the game's own options with the controller, and then let the game stand in its menu for a minute. The export of step 17 holds the resolution, the upscaling, the frame rate limit and the touch mode of the session. Expected: the JIT setup with StikDebug runs as in L3, and its State reads "Ready (ready)" (C-0006 section 5). After the second "Play" the app turns to landscape while it prepares the game, and stays in landscape however the phone is held. The game comes up with sound, and full screen after the change of its options. Until then it draws a small window, whose picture keeps its shape: it is as large as fits, in the middle, with black beside it ([display-driver.md](../display-driver.md) section 6). No Steam sign-in is involved.
13. Play with the controller until you reach gameplay. Tap "Menu", then "Show the performance HUD", which is off until then, and then "Resume", because the menu stays open. Play on and look at the frame rate first: "Now" must read about 60 fps. If it stays near 30 while no line says "because the phone is hot", do not measure yet, because the limit of step 12 can itself halve the rate (session log, 2026-12-23). End the game as in step 16, export the session as in step 17, set "Frame rate limit" to "No limit" in that same launch, start the game as in step 12 but without the limit, and look again. Record both readings. If "Now" stays near 30 without the limit too, the limit is not the cause: measure, and record the run as it is. To measure, tap "Menu", then "Start the 10-minute measurement", but only when the HUD says "thermal: nominal" or "thermal: fair" and names no limit "because the phone is hot". "Limit: 60 fps" alone is the setting of step 12, and with "No limit" the line is not there. From here until the measurement ends, do not leave Paneport: no app switcher, no Control Center, no call. Expected: the HUD shows the time measured so far with the median and 1% low fps, the footprint and the limit, the Game Mode flag and the thermal state.
14. In the session of step 21, not in the measurement, so that a stumble here cannot spoil the gate: turn the controller off for at least one minute and play with the on-screen gamepad, then turn the controller on again. If the game uses the mouse, use touches outside the gamepad as the mouse. Expected: the on-screen gamepad appears when the controller disconnects and controls the game. Touches outside it move and click as the chosen touch mode says. They land where the finger is, also while the game draws a smaller window, and a touch on the black beside its picture goes to the nearest edge of the picture. The gamepad hides again when the controller reconnects.
15. Play until the measurement ends after 600 seconds. Expected: the app stays open and the game keeps responding the whole time. The HUD's line "Measured over 10:00" shows a median of at least 55 fps and a 1% low of at least 45 fps. The peak footprint, which must stay below the memory limit, and the highest thermal state come from the export (step 18). When a line "Interrupted once" or "Interrupted ... times" stands below it, the app left the front meanwhile. That time is left out, but the ten minutes are not in one piece then, so measure again and record both. Note by eye whether the game looked smooth and ran at its usual speed: the app takes a frame's time when the game hands the frame over, not when the screen shows it.
16. Save in the game, then end it through its own menu. Expected: the game ends, and the relaunch prompt appears with one button, "Close Paneport". If the game's menu has no way out, tap "Menu", then "Quit game". That button asks the game to close and ends it after five seconds if it still runs. A game that is ended like that saves nothing, and the export may then lack the line of the code pool's counters, so the session of step 21 tries it.
17. Close Paneport, open it again and, before the game runs again, tap "Export the last session" on Library, as `docs/design/session-flow.md` describes, and save the file on Windows. Expected: the file holds the session's frames, memory readings and log lines of the host and the program; the app's own log is not in it. A spot check finds none of the items that C-0012 section 4 forbids, such as a device name, an Apple ID or a local path.
18. On Windows, run `dotnet run tools/SessionMetrics.cs -- <the exported file>`. Expected: its median and 1% low agree with step 15 within 0.5 fps. Its table gives the peak footprint and the highest thermal state. Its "Direct3D device lines" show that the game created a Direct3D 11 device through DXMT. The [template](../../evidence/2026-12-22-l6-2d-game.md#what-the-export-tells) lists further lines of the export and what each one means.
19. Optional: relaunch, connect a Bluetooth keyboard and mouse, start the game as in step 12, play with them for a few minutes, and quit as in step 16. Expected: keys and the mouse work in the game, and the mouse pointer stays locked to the game while it runs.
20. Optional, in any session: on Developer, Console, run `console.exe`, close Paneport, open it again and run `speed.exe`. Each needs a launch of its own. Keep both outputs. Expected: the line that starts with `cpu:` names `pclmulqdq`, `sse4.2` and `aes`. If one is missing, iOS does not tell the app about that feature of the processor, and the times of `speed.exe` show what that costs.
21. Start the game a second time, in a new launch and with the controller. Expected: it opens full screen, the save of step 16 is there, and it reaches its menu about as fast as in step 12. A much faster start means that files or shaders cost the time at first, and not the translation, which is done again at each start. Then do step 14, save, and tap "Menu", then "Quit game". Expected: the game ends, and the relaunch prompt appears as in step 16.

The phase 2 gate in C-0012 section 3 passes when "An imported 2D or indie DX11 game plays for 10 minutes on an iPhone 17 Pro with a median of at least 55 fps and a 1% low of at least 45 fps, and the app is not killed for memory."

How the steps check the gate:

| Gate criterion (C-0012 section 3) | Checked by |
|---|---|
| An imported game | Steps 3 and 5 |
| A 2D or indie Direct3D 11 game | The D6 choice, and step 18 for Direct3D 11 |
| Plays for 10 minutes | Steps 13 and 15 |
| On an iPhone 17 Pro | Step 2 |
| A median of at least 55 fps | Steps 15 and 18 |
| A 1% low of at least 45 fps | Steps 15 and 18 |
| The app is not killed for memory | Step 15: the app stays open, and the peak footprint stays below the limit |

The gate passes when the steps in the table meet their expected results. The other steps check L6 features: the classification and refusal rules (C-0007 section 5, C-0008 section 5), the relaunch prompt that C-0004 section 1 asks a device test to confirm, audio interruptions, the touch overlay and the export. A failure there is recorded and fixed, but does not fail the gate by itself. recelilious decides whether L6 is accepted.

- If the test device is an iPhone 17 Pro Max, 18 Pro or 18 Pro Max, the record states its model identifier, and the run does not meet the "on an iPhone 17 Pro" criterion. The gate table is authoritative, so the gate can then pass only through a waiver. Only recelilious can waive it, with a new evidence record that states the reason (C-0012 section 3).
- The record states whether the shader cache was warm. A first session compiles shaders and can show a lower 1% low (graphics_directx_to_metal.md KQ7). If a first session misses the gate only for that reason, a second run with a warm cache may follow. The record then reports both runs and says which one the verdict rests on, and recelilious gives the verdict.

**Evidence record.**

- File: `docs/evidence/YYYY-MM-DD-l6-2d-game.md`, dated in UTC on the day of the gate run (C-0012 section 4). The [template](../../evidence/2026-12-22-l6-2d-game.md) says where each field is read. recelilious fills in the results, or hands over notes and the export.
- Fields that C-0012 section 4 requires:
  - the gate (phase 2, "A 2D game") and the build: commit hash and version, and the note that it is the device test app;
  - the device model identifier, and the iOS version and build;
  - the signing route (free or paid team), the sideloading tool and its version, and the values of `get-task-allow`, `increased-memory-limit` and `extended-virtual-addressing` in the installed app;
  - the JIT enabler and its version, whether Game Mode was active, and the memory limit read during the run (at launch, lowest and highest);
  - the steps with their expected and observed results, the metrics, and scrubbed log excerpts;
  - the verdict (Pass, Fail or Waived), the tester as `recelilious` or `Claude`, and the date.
- Metrics (C-0011 section 1): the measurement window; the number of frames; the median and 1% low fps with the definition used; the average of the slowest 1% of frames; the peak footprint; the footprint just before the game's first process started, which gives `memoryEstimateMiB` (C-0008 section 2); the JIT pool size; the thermal state over time and the highest state; whether the shader cache was warm; the input used (controller type, minutes on the on-screen gamepad).
- The title: `local-<slug>`, its name, its `gameBuild` (the SHA-256 of the program file, C-0008 section 4), the graphics API seen in the log, and the compatibility settings in effect.
- The before and after table from M6.6.
- Never in the record or its attachments: UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path (C-0012 section 4). Also no game files and no screenshots of the game, so no game artwork enters the repository. Claude runs the personal-data check of C-0011 section 2 on the record before pushing it.

**Integration session.**

1. Check that M6.1 to M6.6 are Done and that D6 is recorded. Update `main` and create `feat/l6-2d-game`.
2. Complete and check the wiring of the Medium stages in the app (plan section 3.1): the input sink and the in-game menu, the audio session, the memory launch check and the HUD data, and the title's reviewed entry with M6.6's settings in the bundled snapshot.
3. Run S6.0.1's case `smoke` on the harness together with every harness case of M6.1 to M6.6. S6.0.1 was built ahead of this session, because the program needs neither M6.6 nor D6. The coordinating session proposed this plan edit on 2026-12-15, and recelilious sees it in [#100](https://github.com/recelilious/Paneport/pull/100) (session log below). It ships in the device test app next to the test programs that the in-app console of L4 runs, and its case plays a script of its own, `"input": "smoke"`, beside `sequence` and `pads` (`tests/runtime/README.md`).
4. Run the `dotnet`, `native`, `ios`, `runtime` and `checks` jobs on the branch. The `runtime` job is the one M4.2 adds (plan section 8).
5. Check the evidence record template and the names in the acceptance steps against the build; both were written on 2026-12-22 from the code, before the package existed.
6. Open the pull request with the device test app build for recelilious, from the `ios` job or from a Mac (D1), and mark device behavior "not yet verified on device" (C-0012 section 1 item 9). recelilious installs it through the L1 install route.
7. After recelilious's run, fill in the record from recelilious's notes and the export, and recompute the numbers with `tools/SessionMetrics.cs`. Add the test report to `compat/titles/local-<slug>.json` with the fields C-0008 section 4 requires (`date`, `device`, `iosVersion`, `paneportVersion`, `gameBuild`, the `rating` this test observed and the `evidence` path) and with `fpsMedian`, `fpsLow1`, `peakMemoryMiB` and `thermalState`. Its `paneportVersion` is a commit hash, so the title's own `rating` stays `untested` (C-0008 section 3). Update the phase 2 row in `docs/evidence/README.md` (C-0012 section 3), and create that file with its gate table first if no earlier record has (plan section 7.7).
8. Set L6 to Accepted once recelilious accepts it and the record is merged. If the gate fails, record Fail, and recelilious decides the next step. Only recelilious can waive a gate.
9. Remind recelilious that plan section 8 expects the Direct3D 9 and Direct3D 12 decision (D11) after L6.

**Small stages directly under this stage.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S6.0.1 | L6 smoke program: one Windows program that renders the rotating Direct3D 11 triangle, plays a 440 Hz tone through WASAPI, reads XInput (the left stick changes the rotation, the bottom face button changes the color) and prints its memory status. It exercises graphics, audio, input and the memory report in one session. | `tests/win32/` (program), `tests/runtime/` (harness case) | Builds with llvm-mingw for x86-64. On the harness, with scripted input through `pp_input_submit` and the audio capture back end of M6.2: the printed input transcript matches the script, the pixel at the triangle's center has the new color after the scripted button press, the captured tone is 440 Hz within 1%, the physical memory it prints equals the value the host derived from the harness's fake limit (M6.3), and the program exits with code 0. |

**Session log.**

- **2026-12-23 (UTC), branch `ci/joined-2026-12-23`: the order of the graphics APIs, and two wishes in the backlog.** Plan edits only. recelilious set the order Vulkan, Direct3D 9, OpenGL, Direct3D 12, to begin when Direct3D 11 is finished, and asked for an input check page and a check program inside Windows. The plan holds them in its row of D11, its table of contract changes and its section 10.
- **2026-12-23 (UTC), branch `docs/l6-first-game-steps`: D6's title for L6, and the acceptance steps for it.** recelilious chose Gunbrella on this day; the plan's row of D6 and the table above record it. Only documents changed, and the criteria of the gate are the same.
  - **Plan edit.** The steps are split into two sittings, and heat has rules of its own. The numbers 1 to 20 stay, because other documents name them, and step 21, a second start of the game, is new. Step 14, the controller turned off, moves out of the measurement into the session of step 21.
  - **Corrected.** Steps 4 and 18 lacked the arguments of their commands. Step 5 did not say which of two programs to choose. Step 12 read as if the JIT setup started the game, while "Play" has to be tapped again. Step 20 put two programs into one launch, which runs one. "Quit game" ends the program at once, so step 16 ends the game through its own menu, and step 21 tries the button.
  - **New in the steps.** The graphics settings and the game's full screen before the measurement, and the thermal state at which it may start. The template lists the lines of the HUD and the export that say what happened.
  - **Decided under the delegation of 2026-12-22.** The limit of 60 frames per second in step 12: the screen runs at up to 120 Hz, whether the game paces itself there is not known, and fewer frames heat the phone less. **Its risk:** with a limit set, the pinned DXMT (`d0158f24`, `Present1` in `src/d3d11/d3d11_swapchain.cpp`) takes the least time of a frame from the game's sync interval divided by the limit, and without one from the interval divided by the screen's rate. A game that runs at 60 fps on a 120 Hz screen by presenting with an interval of 2 would then be held to 30 fps by the limit. Whether Gunbrella does that is not known, so step 13 looks at the frame rate before the measurement and says what to do.
  - **Checked.** The game imports 320 functions from 20 modules and asks for 70 more by name while it runs. The Wine fork at `5153ca7d` has all of them, none as a stub in its `.spec` files. Seven have a body that does next to nothing, and none of these matters to a game.
  - **Left.** What the steps say about the small window and its touches is read in the code and not verified on a device.
- **2026-12-23 (UTC), branch `feat/session-trips-and-cut-off`: trips out of the app, a session that was cut off, and the removal question.** [session-flow.md](../session-flow.md) sections 3.3, 7, 8 and 9 have the details. No row of the status table changes.
  - **Found.** Every time between two presents counted as a frame, also one across a call or the background, which would have spoiled the 1% low of the gate's measurement without a mark; the [L5 record](../../evidence/2026-12-20-l5-one-triangle.md), deviation 5, shows such a number. After iOS ended the app for its memory, the next start said nothing. The page of an imported game said that saved games stay, while the removal deletes the saves inside the game's folder.
  - **Done.** The record notes when the app leaves the front and returns, and a measurement leaves that time out and is marked. The Library says once that the last session stopped without an end. The removal question has the Steam page's words.
  - **Decided under the delegation of 2026-12-22.** The notice shows only when the record stops with the app in front. A swipe goes through the app switcher, so it never gives the notice; a kill in the background looks the same and gives none either.
  - **Left.** Nothing of it has run on a device.
- **2026-12-23 (UTC), branch `feat/record-gaps`: what the template found missing.** The title's page brings "Launch path" up to date after an import, a declaration, a change of the program and a refused launch. The console's game screen starts the app's controller input (`DeviceGameInput`) with each program and stops it when the program ends, so step 8's controller check can be made. The export holds the resolution, the upscaling, the frame rate limit and the touch mode of the session, and `tools/SessionMetrics.cs` prints them. The template and steps 6 to 8 and 12 say so. **Left:** the controller on the console's game screen has not run on a device.
- **2026-12-22 (UTC), branch `docs/evidence-templates`: the record's template and the names in the acceptance steps.** The [template](../../evidence/2026-12-22-l6-2d-game.md) says where each field is read, and lists the values that the app does not show. The acceptance steps name the pages and buttons of that day's code. Four expectations were wrong and are corrected: an imported game's page shows no marker values and no rating (step 6), the console's game screen has "End program" and no in-game menu, and no relaunch prompt follows it (step 10), the HUD shows neither the peak footprint nor the highest thermal state (step 15), and the relaunch prompt offers no export (step 17). The footprint before the first process comes from the runtime's "memory report" line, because the app writes its first `memory` line only after the session has started. **Left:** the console's game screen passes no controller to the smoke program, so step 8's controller check needs a change of the device test app, or goes. An imported title's open page never brings "Launch path" up to date: `ImportViewModel` opens it as "Not classified yet", and `TitleDetailsViewModel` reads the title again after a declaration or a change of the program without changing its `Title`. Steps 6 and 7 go through Library until that is fixed.
- **2026-12-15 (UTC), branch `feat/s6-0-1-smoke-program`, based on `main`: S6.0.1, the L6 smoke program ([#100](https://github.com/recelilious/Paneport/pull/100)).**
  - **Plan edit.** This brief built S6.0.1 in the integration session, after M6.6 and D6. The program needs neither, so it was built ahead, on its own, and step 3 of the integration session now runs its case. The coordinating session proposed the edit on 2026-12-15, and recelilious sees it in [#100](https://github.com/recelilious/Paneport/pull/100).
  - **Done.** `smoke.exe` (`tests/win32/programs/smoke.c`) prints the physical memory that Windows reports. It then turns a Direct3D 11 triangle in a borderless window over the monitor, plays a 440 Hz tone through WASAPI and reads XInput's slot 0: the left stick sets the speed and direction of the turn in five steps, and the A button changes the triangle's color among four. Each state of the pad and each change of the turn or the color is a line. The harness's case `smoke` plays a script of its own, `"input": "smoke"`: 13 states, each submitted once the lines of the one before have arrived. In the same session it reads the held image, checks the captured tone and compares the printed memory lines with the expected file, which holds those of `memory_report` because the case plants the same stub. Like the two Direct3D cases, it runs from the app's shape of the runtime. With `--hold` the program reads its last frame back before the Present and checks it. The device test app lists the program twice for its in-app console, for 60 seconds and for the 10 minutes of acceptance steps 8 to 10, and the bundle layout requires it.
  - **Finding.** In the first CI run the held frame showed only the clear color, with no triangle at the center, while the case's transcript, tone, memory lines and exit code passed in single and pool mode. That version's pixel shader read the color from the constant buffer, which no harness case had done before. The pixel shader of `d3d11_triangle.exe` binds nothing, and its `--self-check` reads the last frame back before the Present. `smoke.exe` now does both: the vertex shader passes the color on. Eleven temporary experiments ([#101](https://github.com/recelilious/Paneport/pull/101), [#104](https://github.com/recelilious/Paneport/pull/104), [#105](https://github.com/recelilious/Paneport/pull/105), [#108](https://github.com/recelilious/Paneport/pull/108), [#110](https://github.com/recelilious/Paneport/pull/110), [#112](https://github.com/recelilious/Paneport/pull/112), [#113](https://github.com/recelilious/Paneport/pull/113), [#114](https://github.com/recelilious/Paneport/pull/114), [#116](https://github.com/recelilious/Paneport/pull/116), [#118](https://github.com/recelilious/Paneport/pull/118) and [#122](https://github.com/recelilious/Paneport/pull/122), closed unmerged) on 2026-12-15 and 2026-12-16 showed that on the harness's Metal device the vertex stage read its argument tables 64 bytes before where DXMT wrote them, and that a frame presented without a sync is fine. It needed Metal's API validation layer, which the harness sets: without it a two-draw case that showed the shift drew correctly, and a native Metal program shows the same shift under the layer in a buffer wrapped without a copy past a page boundary, as DXMT's ring was by inference. Since 2026-12-17 the DXMT fork page-aligns the ring, and the case `smoke_pixel_constants`, whose pixel shader reads its constant buffer, draws correctly under the layer, so the image cases may use pixel resources again. On an iPhone that draw is not yet verified on device. [graphics-dxmt.md](../graphics-dxmt.md) section 8 has the details.
  - **Verification.** Locally:
    - the harness's unit tests of the case reader and of the two scripts, 36 cases, built in WSL with clang 22 under AddressSanitizer and UndefinedBehaviorSanitizer, and clang-tidy 22 on those files;
    - the tests of the device test app's list of programs, and the bundle check's self-test;
    - clang-format, the personal-data scan and the check for non-ASCII text.

    `smoke.exe` builds only with the pinned llvm-mingw, and the harness's child only on macOS. CI's first run built the program. It failed on clang-tidy 23 (three logical results stored as bool in the program, and three findings in the harness), on the bundle check's self-test, and on the case's image (the finding above). The second round fixes all of them, and the merge follows a green run.
  - **Left.**
    - The run on the phone, in acceptance steps 8 to 10.
    - The cause of the finding above, inside the graphics stack, and whether the phone shares it.
    - Unit tests that tie the case's `--tone-seconds` and `--hold` to its checks, and the memory lines of `smoke.txt` to those of `memory_report.txt`.
    - What a pass does not show: the center is the same at every angle, so only the printed spin lines show the turn; and the tone of 2 seconds overlaps only part of the drawing.

## M6.1 Input stack

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L6 |
| Depends on | M5.1, M2.1 |
| Decisions needed | None from plan section 4.2. The stage chooses the gamepad path into Wine (S6.1.3) and records the choice in `docs/design/input.md`. |
| Size | L |
| Branch | `feat/m6-1-input-stack` |
| Design documents | Writes `docs/design/input.md`. Reads the design documents of M2.1 (overlay) and M5.1 (display driver). |

**Goal.** Bring controller, keyboard, mouse and touch input from iOS to Windows programs. Input enters the native host through `pp_input_submit` (C-0005 section 2) and crosses to the Wine fork through the bridge (C-0005 section 3). Games receive it as XInput controller state and as keyboard and mouse input. Players without a controller get an on-screen gamepad and a touch-to-mouse mode.

**Scope.**

In:

- The host's input queue. It is lock-free and owned by the native host (C-0004 section 1). It takes batches of fixed-size events for gamepad state, keys, mouse movement and buttons, and touches (C-0005 section 2). Each event struct starts with `struct_size` (C-0005 section 1). New functions and members raise the minor ABI version, and the conformance table covers the new structs (C-0005 sections 1 and 5).
- Bridge members through which the fork drains the queue, and a way to wake the driver's event loop when input arrives. The research describes the usual Wine way, which wakes the GUI thread through its queue file descriptor (wine_on_ios.md KQ3). The design document picks the mechanism.
- Capture in Paneport.iOS, which owns GameController input (C-0004 section 2):
  - `GCController` for Xbox and PlayStation pads and MFi controllers. Controllers that attach to the phone, such as a Backbone, are expected to appear as MFi controllers; to be confirmed in this stage.
  - `GCKeyboard`. All keyboards arrive merged through `GCKeyboard.coalesced` (precedents_and_ux_layer.md KQ4).
  - `GCMouse`, which delivers only relative deltas (precedents_and_ux_layer.md KQ4).
- Pointer lock. While a game runs and a mouse is connected, the game's view controller asks for it with `prefersPointerLocked`. iOS honors it only when the scene is full screen and in the foreground, so the stage observes the lock state and asks again when it changes (precedents_and_ux_layer.md KQ4). The driver keeps the Windows cursor position from the deltas.
- The gamepad path into Wine (S6.1.3), chosen between two options:
  - Option A, preferred: a `winebus.sys` backend in the Wine fork, fed by the host's gamepad state. If Wine's XInput, DirectInput and RawInput paths all read HID devices from `winebus.sys`, as the stage expects to confirm, Option A serves all of them at once. Upstream Wine hosts such drivers in `winedevice.exe` processes, and an iOS precedent runs no `winedevice.exe` and replaces the driver host with in-process code (process_and_memory_model.md Q1). Option A is taken only if the single-process session of M4.3 can host the driver stack without several pseudo-processes.
  - Option B, fallback: the fork's XInput modules read the gamepad state from the bridge directly. The research infers from the iOS precedents' "via XInput" statements that they use a provider of this kind, and found no evidence of a HID backend there (precedents_and_ux_layer.md KQ4). DirectInput and RawInput for gamepads then wait for a follow-up after M8.1.
- Keyboard and mouse in the iOS display driver from M5.1 (named `wineios.drv` in the roadmap):
  - HID usage codes from `GCKeyboard` mapped to Windows scan codes and virtual keys, for a US layout first. Which keyboard entry points of `user_driver_funcs` version 110 (wine_on_ios.md KQ3) the driver must implement, and which defaults are enough, is to be confirmed in this stage.
  - Mouse buttons, the wheel, relative motion and raw mouse input for games that capture the mouse, and absolute positions otherwise.
  - The Windows cursor: the driver receives the cursor image and position. How the cursor is drawn above the game image on iOS is decided in the design document.
- The on-screen gamepad:
  - A layout model in Paneport.Core with fractional screen coordinates and element kinds for buttons, sticks and the d-pad, each with its own hit area and dead zone.
  - Controls in Paneport.UI, which holds the in-game overlay controls (C-0004 section 2), drawn in the transparent overlay of M2.1. They produce gamepad state.
  - The overlay acts as one controller. It hides when a physical controller connects and shows again when the last one disconnects. The in-game menu of M6.5 can also show or hide it.
  - The design of the per-title controller or touch layout field, which C-0008 section 2 adds together with the design document for on-screen controls: its name, its values and its default, which selects the one default layout this stage ships. M6.6 adds the field to the schema (S6.6.6).
- A touch-to-mouse mode. Touches that start outside the overlay's controls fall through to the game view (M2.1), which turns them into mouse events. In direct mode a touch moves the pointer to that position and clicks. In trackpad mode a finger moves the pointer by its motion. A setting chooses direct, trackpad or off. Positions are normalized to the game view, and the driver maps them to the virtual monitor.
- An input sink interface in Paneport.Core. Paneport.iOS implements it through Paneport.Interop, and the fake host of Paneport.Desktop implements it too, so the overlay can be tried on Windows.
- The XInput reader in `tests/win32/` and an input case in `tests/runtime/`.
- An input developer screen in `tests/device/` that shows the events the host receives.

Out:

- Controller haptics and rumble, and an editor for on-screen controls (plan section 10).
- Changing the title schema. This stage's design document defines the layout field, but M6.4, which owns the schema, is not among this stage's dependencies. M6.6 adds the field as an optional schema field under C-0008 section 5.
- Text input methods and keyboard layouts other than US.
- Windows touch and pointer messages. Touches reach games only as the mouse.
- Steering the app's own screens with a controller.
- DirectInput and RawInput for gamepads, if Option B is chosen.

**Read first.**

- C-0004 sections 1 and 2; C-0005 sections 1, 2, 3 and 5; C-0008 sections 2 and 5 (the layout field); C-0010 sections 2, 3 and 4; C-0011 sections 1 and 4; C-0001 section 6 (other products' documentation may be read only to learn what is feasible).
- precedents_and_ux_layer.md KQ4; avalonia_ui_layer.md section 3.1 (rules 4, 5 and 8) and section 4 (E9); wine_on_ios.md KQ3; process_and_memory_model.md Q1; roadmap-2026-10.md, its paragraph on audio and the UI shell.
- The design documents of M2.1 (overlay) and M5.1 (display driver).

**Deliverables.**

- `src/native/include/paneport/`: the input event structs, `pp_input_submit`, and the new members of `paneport/wine_bridge.h`.
- `src/native/host/`: the queue and the input bridging. `tests/native/`: the queue tests.
- `src/Paneport.Interop/` and `tests/Paneport.Interop.Tests/`: the binding and the conformance entries.
- `src/Paneport.Core/` and `tests/Paneport.Core.Tests/`: the layout model, the hit mapping, the touch-to-mouse mapping and the input sink.
- `src/Paneport.UI/` and `tests/Paneport.UI.Tests/`: the overlay controls.
- `src/Paneport.iOS/`: GameController capture, pointer lock and the game view's touch handling.
- `src/Paneport.Desktop/`: the fake host's input sink.
- `external/Paneport-wine`: the gamepad path and keyboard and mouse input, on the fork's `paneport/<stage ID>` branch (plan section 3.3). This repository moves the submodule pointer.
- `tests/win32/`: the XInput reader. `tests/runtime/`: the input case. `tests/device/`: the input developer screen.
- `docs/design/input.md`, with a row in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S6.1.1 | Input queue and API: `pp_input_submit` [any], the multi-producer queue, the bridge drain and the wake-up. | `src/native/host/`, `src/native/include/paneport/`, `src/Paneport.Interop/` | CTest under the `asan-ubsan` and `tsan` presets: several producer threads and one consumer; every event arrives once, intact and in order per producer; overflow is counted and reported; no sanitizer report. The conformance test matches the C# structs. |
| S6.1.2 | GameController capture: controllers, keyboards and mice, connection changes, player slots and pointer lock. | `src/Paneport.iOS/` (framework calls), `src/Paneport.Core/` (mapping from element values to event fields) | xUnit tests of the mapping with fake readings: every button, trigger and stick value lands in the right field with the documented scaling. The iOS code builds in the `ios` job. |
| S6.1.3 | Gamepad path into Wine, Option A or Option B. | `external/Paneport-wine` | Harness: scripted gamepad states submitted through `pp_input_submit` are printed by the XInput reader with exact button masks, and trigger and stick values within 1 unit of the documented conversion. |
| S6.1.4 | Keyboard and mouse in the iOS display driver, including the cursor image. | `external/Paneport-wine` | Harness: scripted key presses and mouse events produce the expected key, character and mouse messages and raw mouse input, as printed by the reader. |
| S6.1.5 | Virtual gamepad overlay: layout model, hit mapping and overlay controls. | `src/Paneport.Core/`, `src/Paneport.UI/` | xUnit tests of the hit mapping: a point maps to the right element; stick deflection and the dead zone; two fingers on two elements at once; a touch that starts outside every element passes through. Headless UI tests: taps and drags on the rendered overlay produce the expected gamepad states through a fake sink. |
| S6.1.6 | Touch-to-mouse mode: the direct and trackpad mappings. | `src/Paneport.Core/` (mapping), `src/Paneport.iOS/` (game view touches) | xUnit tests: normalized positions, motion scaling, clamping at the edges, a tap as a click, and the documented gesture for the right button. |
| S6.1.7 | XInput reader test program: a Windows window program that prints one line per change of controller state, key, character, mouse message and raw input, in a fixed format that the harness parses. | `tests/win32/` | Builds with llvm-mingw for x86-64. On Windows with a real controller it prints the documented lines (an optional manual check). |

**Verification.**

- `dotnet` job: `dotnet test` of `eng/ci.slnf` passes, including the new Core and UI tests, and `dotnet format --verify-no-changes` passes.
- `native` job: CTest passes under `asan-ubsan` and `tsan` with no sanitizer report. `tests/Paneport.Interop.Tests` passes against the host's test build with the new structs.
- `ios` job: Paneport.iOS builds with the capture code.
- `runtime` job (added by M4.2, plan section 8): the input case starts a session, runs the XInput reader, submits a scripted sequence of at least 50 gamepad states and 30 key and mouse events, and compares the reader's output with the expected transcript. Pass: every scripted change appears once and in order, with no extra lines, within 60 seconds. The case also records the delay from submit to print for the design document. That delay is not a pass criterion.
- `checks` job passes.
- Scripts this stage creates: the input harness case and the XInput reader.
- Device check (recelilious, optional before L6): on the input developer screen, every button, trigger and stick of a connected controller shows up, and so do keys and mouse motion. The XInput reader, run from the in-app console, lists the same changes.

**Done when.** Every automated check above passes on the last commit of the branch. `docs/design/input.md` records the gamepad path with the harness evidence, the wake-up mechanism, how the cursor is drawn, the default layout and the layout field. The pull request marks device behavior as "not yet verified on device" unless the device check ran (C-0012 section 1 item 9).

**Risks and fallbacks.**

- Option A may need `winedevice.exe` as a separate pseudo-process. Then Option B ships, and Option A becomes a proposed follow-up after M8.1.
- The on-screen gamepad and the touch pass-through build on the transparent overlay of M2.1. If the overlay gate failed and recelilious adopted its fallback, drawing the gamepad inside the game's Metal pass (C-0012 section 3), the overlay controls move there and the design document records it.
- Through Avalonia 12.1.4, touch drags arrive at about 60 Hz on ProMotion (avalonia_ui_layer.md section 3.1 rule 5). If the stick feels late, the game view handles the stick's touches natively with the same layout model, and the overlay only draws. The last fallback is `GCVirtualController`, which the same rule names.
- Hardware keyboard events may not reach `GCKeyboard` while an Avalonia text box has focus (avalonia_ui_layer.md section 4, E9). The overlay keeps focus away from text boxes while a game runs.
- One report describes mouse deltas that lag at times while the pointer is locked, and the research found no source on pointer lock with a mouse on iPhone, as opposed to iPad (precedents_and_ux_layer.md KQ4). Mouse play is optional in L6 (step 19), and the device check watches for both problems.
- If the US layout misses keys a game needs, the missing keys are listed for a follow-up.

**Hands over to.** M6.6 (input settings for the test title, the layout field it adds to the schema, and the input sink that M6.5's in-game menu holds back while it is open), L6 (play with a controller and the on-screen gamepad, and S6.0.1), L7 and L8 (games started from Steam use the same input). Haptics and the layout editor stay in the backlog.

**Notes from earlier stages.**

- M2.1 ([L2 brief](L2-phase-0-gates.md), session log of 2026-12-03): `RootViewController.TouchReporter` reports the touches of the game view and the overlay to one observer, in points of the root view; touch-to-mouse takes the game view's touches from there. On-screen controls are the content of `RootViewController.ShowOverlay`; `TouchPassThrough` gives every touch outside a hit-testable control to the game view. The gate page measures the drag rate of both owners and of Avalonia's pointer moves, for the choice of the stick's path.
- M6.5 ([M6.5 brief](#m65-game-import-and-session-flow), session log of 2026-12-04): the in-game menu holds back input through `IGameInput` in Paneport.Core, and the iOS head uses `NoGameInput` until this stage implements it. `MenuChord` is the controller combination that opens the menu (View and Menu held for half a second); the input layer feeds it the two buttons (`docs/design/session-flow.md` section 5).

**Session log.**

- **2026-12-13 (UTC), branch `feat/m6-1-input-stack`, based on `main`: the part that needs no change to the Wine fork ([#93](https://github.com/recelilious/Paneport/pull/93)).**
  - **Decisions.** Option B: XInput reads the host's gamepad slots through the bridge. Option A, a HID bus backend, stays the follow-up after M8.1, and a second joystick source inside `dinput` is a cheaper one for DirectInput alone (`docs/design/input.md` section 5). A gamepad is a state for each slot and keys, mouse and touches are a bounded queue. recelilious decides the look and the layout of the on-screen gamepad and the default touch mode; the questions are out.
  - **Done.** The design document; `pp_input_submit` with its queue, slots, binding and test exports (S6.1.1); the capture of controllers, keyboard, mice and touches, the player slots and the pointer lock (S6.1.2); the on-screen gamepad (S6.1.5); touch-to-mouse with its setting (S6.1.6); the reader `tests/win32/programs/input.c` (S6.1.7); the Input page of the device test flavor; `GameInputRouter` behind `IGameInput` in place of `NoGameInput`, which also feeds `MenuChord`.
  - **Verification.** On Windows: `eng/ci.slnf` builds with no warning, the Core and UI tests pass, and the format checks, the trimmed publish, the license check and the personal-data scan pass. In WSL the native input tests pass under AddressSanitizer with UndefinedBehaviorSanitizer and under ThreadSanitizer. CI run 49064208036 passed all six jobs at `cc7d23e1`, before the review's fixes and the rebase on [#91](https://github.com/recelilious/Paneport/pull/91); the log of part 2 says what CI verified at the merged head. Not yet verified on device.
  - **The review.** A loss is reported only after what was queued before it, and motion is summed instead of dropped; a keyboard or mouse that goes away releases only its own kind; every handler of the capture is guarded. The interface version is 1.16, because L5 took 1.15.
  - **Notes left** in the briefs of M6.6 and M8.1.
  - **Left.** S6.1.3 and S6.1.4 with the runtime case, on `feat/m6-1-wine-input` ([#92](https://github.com/recelilious/Paneport/pull/92)).

- **2026-12-13 (UTC), branch `feat/m6-1-wine-input`, on top of [#93](https://github.com/recelilious/Paneport/pull/93): the Wine fork's side ([#92](https://github.com/recelilious/Paneport/pull/92); fork branch `paneport/M6.1`).**
  - **Done.** Bridge version 8 with `set_input_handler`, `drain_input` and `get_gamepad`; XInput on the host's slots (S6.1.3); keys, mouse and the cursor's layer in `wineios.drv` (S6.1.4); the harness's scripted input with the cases `input` and `input_xinput1_3` and the planted case `input_wrong_line`; Wine's own XInput for every game's session, also where the game brings another (`docs/design/input.md` section 5).
  - **Verification.** CI run 49067267881 passed all six jobs at `f4839576`, before the review's fixes. Run 49088071427 at `67bc3c91`, after them, passed `native`, `checks` and both `dotnet` jobs and every runtime case but one; the delays of section 5 are from it. The one was the new case `input_xinput1_3`: its program printed every state, and the harness then wanted a display driver that a program without a window does not load, so the case now has no display. The harness's unit tests pass in WSL, and the Core tests on Windows. Part 1 at its reviewed head `b6493340` passed all six jobs, `ios` with the capture included (run 49085850525). The pull request names the run at this branch's last commit. Not yet verified on device.
  - **The review.** The thread that drains looks for further input before thread control's signals are allowed again; the cursor's layer follows outside the drain's lock and costs nothing while it stays hidden; after a change of the mode it goes where the server has the cursor.
  - **Open.** The look and the layout of the on-screen gamepad and the default touch mode wait for recelilious. What no check covers, and the known limits of the driver, are in `docs/design/input.md` section 12.
  - **Notes left** in L6's integration session and the brief of M6.6.

## M6.2 Audio stack

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L6 |
| Depends on | M4.4 |
| Decisions needed | None. |
| Size | M |
| Branch | `feat/m6-2-audio-stack` |
| Design documents | Writes `docs/design/audio.md`. Reads the design documents of M4.3 and M4.4 (single-process Wine and the runtime on iOS). |

**Goal.** Windows programs play sound on the iPhone. Wine's audio driver outputs through the iOS RemoteIO unit under an `AVAudioSession`. Games see ordinary mmdevapi (WASAPI) endpoints, and XAudio2 games work through Wine's FAudio-based modules. iOS interruptions pause and resume the sound through `pp_audio_set_active` (C-0005 section 2).

**Scope.**

In:

- `winecoreaudio.drv` in the Wine fork, ported as the research describes (graphics_directx_to_metal.md KQ10):
  - HAL device enumeration replaced by one virtual default output device;
  - `kAudioUnitSubType_HALOutput`, which is macOS-only, replaced by `kAudioUnitSubType_RemoteIO`, which macOS does not have;
  - the AudioUnit render callback and the AudioConverter resampling kept.
  iOS-specific code goes into separate files such as `_ios.c` where upstream's structure allows it (C-0010 section 4).
- An output layer inside the driver with three back ends: RemoteIO on iOS; upstream's HAL path on macOS, for local runs on a Mac; and a capture back end, built only into test builds and selected only by the harness, that writes the rendered samples to a file. Whether GitHub's macOS runners have an audio output device is to be confirmed in this stage. The capture back end makes the harness independent of the answer.
- The render callback runs on the system's audio thread. It only copies samples from a lock-free buffer. It runs no guest code and never calls into .NET (C-0004 section 1).
- The audio session in Paneport.iOS: the playback category, activated when a session starts. Interruption notifications are mapped to `pp_audio_set_active` on the main thread, since C-0005 section 2 marks that function [main]. The host passes the state to the driver through a bridge member or through the fork's entry header (C-0005 section 3). The design document picks one.
- mmdevapi endpoints: one default render endpoint with a documented mix format, and no capture endpoint.
- XAudio2 through Wine's built-in FAudio-based modules. The research says FAudio depends on SDL 3.2 or later (graphics_directx_to_metal.md KQ10). Whether Wine's built-in copy needs SDL on iOS is to be confirmed in this stage. FAudio and SDL are both registered as Allowed (C-0003 section 6).
- Buffer sizes. The research expects larger buffers than Wine's defaults while translation loads the CPU (graphics_directx_to_metal.md KQ10). The design document sets them and says how to change them.
- The tone program in `tests/win32/` and the audio cases in `tests/runtime/`.

Out:

- Audio capture and the microphone.
- Video and media decoding. FFmpeg is not registered under C-0003, and GStreamer's GPL plugins are excluded (C-0003 section 6).
- MIDI, layouts beyond stereo, and spatial audio.
- Audio while the app is in the background.

**Read first.**

- C-0004 sections 1 and 2 (the Wine fork owns "RemoteIO audio"); C-0005 sections 1, 2 and 3; C-0003 sections 5 and 6; C-0010 section 4; C-0011 sections 1 and 4.
- graphics_directx_to_metal.md KQ10; wine_on_ios.md KQ7 and KQ9; roadmap-2026-10.md, its paragraph on audio and the UI shell.
- The design documents of M4.3 and M4.4.

**Deliverables.**

- `external/Paneport-wine`: the driver port, the output layer and the build of the XAudio2 modules, on the fork's `paneport/<stage ID>` branch. This repository moves the submodule pointer.
- `src/native/host/` and `src/native/include/paneport/`: `pp_audio_set_active` and its path to the driver. `tests/native/`: its tests.
- `src/Paneport.iOS/`: the audio session and the interruption observer.
- `tests/win32/`: the tone program. `tests/runtime/`: the audio cases.
- `docs/design/audio.md`, with a row in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S6.2.1 | RemoteIO output: the output layer with its RemoteIO, HAL and capture back ends. | `external/Paneport-wine` | The `ios` job builds the RemoteIO back end. On the harness, a known buffer that needs no conversion reaches the capture back end unchanged. |
| S6.2.2 | Audio session and interruptions: category, activation, interruption observer and `pp_audio_set_active`. | `src/Paneport.iOS/`, `src/native/host/` | CTest with a fake output: inactive stops the output, active restarts it, and repeated calls change nothing. The iOS side builds in the `ios` job. |
| S6.2.3 | Endpoints: one default render endpoint and its mix format. | `external/Paneport-wine` | Harness: the tone program's endpoint listing shows exactly one default render endpoint, with the documented format. |
| S6.2.4 | Tone test program: lists the endpoints, then plays a 440 Hz sine tone for 2 seconds through WASAPI shared mode, or through XAudio2 when started with a switch. | `tests/win32/` | Builds with llvm-mingw for x86-64. On Windows it plays an audible tone (an optional manual check). |
| S6.2.5 | XAudio2 path: Wine's FAudio-based modules, built and loaded in the session. | `external/Paneport-wine` | Harness: the tone program in XAudio2 mode passes the same capture check as in WASAPI mode. |

**Verification.**

- `runtime` job: the audio cases run the tone program in WASAPI mode and in XAudio2 mode with the capture back end. Pass for each mode: exit code 0; captured length within 50 ms of 2 seconds; dominant frequency within 1% of 440 Hz, computed by the harness; no silence longer than 50 ms between the first and the last sample.
- `native` job: CTest passes under `asan-ubsan` and `tsan`. The conformance test passes if any struct changed.
- `ios` job: the fork and Paneport.iOS build for iOS.
- `dotnet` and `checks` jobs pass.
- Scripts this stage creates: the tone program and the audio harness cases.
- Device check (recelilious, optional before L6 and part of L6 steps 8 and 9): the tone program, run from the in-app console, is audible and steady, and an interruption pauses and resumes it.

**Done when.** The automated checks pass on the last commit. `docs/design/audio.md` records the back ends, the buffer sizes, the session category, the interruption path, route changes such as headphones, and the answer to the SDL question. Device behavior is marked "not yet verified on device" until the device check runs (C-0012 section 1 item 9).

**Risks and fallbacks.**

- If Wine's built-in FAudio needs SDL on iOS, SDL's iOS audio back end is built and bundled. SDL is already registered (C-0003 section 6).
- If the sound crackles under load, the buffers grow, as the research expects.
- If a route change, such as plugging in headphones, stops the output, the driver restarts the unit.
- If the RemoteIO unit cannot restart after an interruption, the session goes on without sound and logs the reason, rather than ending the game.

**Hands over to.** M6.6 (buffer tuning for the test title), L6 (game audio, the interruption check and S6.0.1), L7 and L8 (games started from Steam use the same audio).

**Notes from earlier stages.**

- S9.1.1 ([L9 brief](L9-first-release.md), M9.1 session log of 2026-11-19): every file that this stage adds to the bundle needs a rule in `eng/release/bundle-components.json`, or the `ios` job warns, and a rule for a new component needs its texts there, such as a fork's license files as `{ "repository": "external/..." }`, or the job fails; a new NuGet package of the app needs a row of `eng/license-map.json` and texts too. `licenses/` at the root of the bundle belongs to the notices generator (`docs/design/release-engineering.md` sections 1 and 5).
- M9.1 ([L9 brief](L9-first-release.md), session log of 2026-11-23): the `release` job of `.github/workflows/release.yml` builds the main app with the steps of the `ios` job, the Wine runtime of M4.4 included since 2026-12-03. A stage that puts into the bundle files that a build step makes, such as the libraries of a fork or the Dock host, adds that step to both jobs in the same change. Both jobs run the full package scan on what ships: no debug symbols, no path of the job's checkout, no file of a kind that C-0009 section 4 excludes, and a reviewed entry in `eng/release/scan-allowlist.json` for every other hit (`docs/design/release-engineering.md` section 9).
- M6.3 ([M6.3 brief](#m63-memory-governor-and-file-backed-tier), session log of 2026-12-04): C-0005 1.3, accepted on 2026-12-04, adds to section 3 both what this stage needs (the fork reads whether audio is active and hears of its changes) and what M6.3 needs, so that this stage drafts no second version. The interface's minor version 10 is M6.3's.

**Session log.**

- **2026-12-05 (UTC), branch `feat/m6-2-audio-stack`, based on `main` at `32ad171`**, and the Wine fork's branch `paneport/M6.2` from `paneport/integration` at `3739c6c` ([fork pull request #3](https://github.com/recelilious/Paneport-wine/pull/3), head `305bacb`).
  - **Decisions.** recelilious decided at 11:30 that the game's sound mixes with other apps' audio ("与其混音"), and at 11:50 that the Ring/Silent switch does not mute the game ("不跟着静音"). They approved one depth-1 fork clone at 11:45; it is deleted.
  - **Done.** `docs/design/audio.md`; the port of `winecoreaudio.drv` with one virtual device and an output layer, its RemoteIO and capture back ends beside upstream's HAL path, and a render callback that takes no lock (S6.2.1, S6.2.3); `pp_audio_set_active` as version 1.13 of the host interface, version 6 of `wine_bridge.h`, and the app's audio session with its interruption observer (S6.2.2); `tone.exe` (S6.2.4) and the harness's audio cases. XAudio2 runs through Wine's built-in FAudio over WASAPI and needs no SDL (S6.2.5). GitHub's macOS runners have an output device, on which the cases do not depend.
  - **Found on the way.** The XAudio2 tone came out too long, then too short, in CI. The capture back end no longer pulls faster after a stall, `tone.exe` waits before it releases XAudio2, and an event-driven shared stream has at least 100 ms of buffer. The last of these is margin that no run has proven necessary (`audio.md` section 3).
- **2026-12-05 (UTC), the review of [#82](https://github.com/recelilious/Paneport/pull/82).** The coordinating session's review found three medium and four low points, and a further check added one: an output that failed to start was not tried again, or failed the stream; a failed activation of the audio session was not recorded; the documents said that a title could set the period; and a program that ends without releasing its audio left its unit running while the app ended the audio session. All are fixed, with the cases `audio_late` and `audio_left`, and so is the one low point that the check of the fixes found.
- **2026-12-05 (UTC), the statuses before the merge of [#82](https://github.com/recelilious/Paneport/pull/82).**
  - **Verification.** CI run 47539019387, on `d43cd83` with the fork at `305bacb`, passed all six jobs. In its `runtime` job the six audio cases passed in single and in pool mode, and the `ios` job built the fork and the app for iOS. The iOS back end and the app's audio session have not run. Not yet verified on device.
  - **Statuses.** S6.2.1 to S6.2.5 and M6.2 are Done with this merge.
  - **Open for later stages.** The device check (`audio.md` section 9, and L6 steps 8 and 9), which also judges the 100 ms buffer floor; the buffer sizes for the test title (M6.6); a title cannot set `PANEPORT_AUDIO_PERIOD_MS` until the allow-list of its `environment` holds it (M6.6, or whoever first needs it); a process's streams are not released at its end, so their units run until audio is inactive (`audio.md` section 4); no check runs the order of the app's audio session calls. After the merge `paneport/integration` of the Wine fork moves to `305bacb`.

## M6.3 Memory governor and file-backed tier

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L6 |
| Depends on | M4.4 |
| Decisions needed | None from plan section 4.2. The tier's backing file is a kind of file that C-0004 section 4 does not list. If its place needs a new row there, recelilious approves that contract change first (C-0012 section 2). |
| Size | L |
| Branch | `feat/m6-3-memory-governor` |
| Design documents | Writes `docs/design/memory.md`. Reads `docs/design/signals.md` (M2.2), `docs/design/jit.md` (M3.1) and the design document of M4.4. |

**Goal.** Keep a session inside the iOS memory limit. The host measures the limit and the footprint all the time, reports a physical memory size to Windows that fits the limit, refuses titles that cannot fit, and raises pressure and thermal events. It also offers a file-backed tier for large guest allocations, whose pages do not count against the limit by Apple's public kernel source ([memory.md](../memory.md) section 9).

**Scope.**

In:

- The limit sampler. The memory limit is `os_proc_available_memory()` plus the current `phys_footprint`, sampled again over time, and Game Mode is reported when the limit reaches about 8,192 MB. Private calls such as `memorystatus_control` are not used (C-0005 section 2).
  - It samples every few seconds normally, and faster near the limit. [memory.md](../memory.md) section 2 has the two intervals, the headroom at which they switch and the basis of each.
  - It keeps the peak footprint and a timeline for the HUD and the evidence.
  - It backs `pp_memory_get_budget` (C-0005 section 2), and replaces any single reading that an earlier stage put behind that function.
  - On the macOS harness the reading comes from a fake source set by the harness. Apple documents that `os_proc_available_memory()` returns 0 for a process that is not an app (process_and_memory_model.md Q5), and the harness needs repeatable values anyway.
- The JIT pool counts against the limit once it is authorized (C-0006 section 4). The sampler sees it in the footprint, and the readout shows its size separately.
- The physical memory size reported to Windows. The host derives it from the memory limit when the session starts (C-0005 section 2), and the Wine fork reads it through the bridge (C-0005 section 3). The fork reports it through every Windows call that reports physical memory. It never reports the device's installed RAM (`hw.memsize`). [memory.md](../memory.md) section 3 lists the calls and gives the basis of that rule and the formula. The design document also decides whether the host waits a few seconds for Game Mode before it fixes the value.
- The file-backed tier:
  - Large writable, non-executable guest commits are backed by a shared mapping of a file. By XNU's public source, such pages do not count towards `phys_footprint` ([memory.md](../memory.md) section 9). This is to be confirmed on the device in this stage.
  - The host owns the backing file and its accounting. The Wine fork's virtual memory code calls the tier through the bridge for eligible commits, aligned to the 16 KB host page.
  - Releasing memory frees the file's blocks. The `fcntl(2)` manual page documents `F_PUNCHHOLE` for this ([memory.md](../memory.md) section 12). Whether it frees the blocks on the iPhone is not yet verified on device.
  - Tier mappings that hold guest memory are registered as guest reservations, so the dispatcher routes their faults to the guest path (C-0005 sections 3 and 4).
  - The tier stays off by default until the device check confirms the accounting. The design document says when the governor turns it on.
- The backing file's place in the container. The design document proposes it, for example an unlinked file in `Library/Caches/Paneport/`. If that needs a change to C-0004 section 4, the change goes through the contract process before this code merges.
- Governor policy:
  - The launch check in Paneport.Core. A title is refused when its `memoryEstimateMiB` (C-0008 section 2), plus the footprint the session will have just before the game's first process starts, plus a safety margin, exceeds the memory limit. The check runs before JIT is set up (M6.5), so it adds the JIT pool that the launch will request (C-0006 section 4) and the session's own start-up cost, which the design document measures, to the current footprint. The message gives the numbers. The margin is a choice without a basis yet ([memory.md](../memory.md) sections 6 and 11). If the estimate fits only at the Game Mode level, the check waits briefly for Game Mode, as the design document says. Titles with no estimate start, and the governor watches them.
  - Pressure levels derived from the headroom between the footprint and the limit, delivered as memory pressure events with a level (C-0005 section 2). Whether iOS's own memory warnings are used as well is to be confirmed in this stage.
- Thermal state. The host reads `thermalState` of `ProcessInfo` (ios_platform_constraints.md section 8) and delivers thermal state change events (C-0005 section 2). The host is the memory and thermal governor (C-0004 section 2).
- The shell's reaction. Paneport.Core receives pressure events through Paneport.Interop and releases the caches it owns. The target for the shell while a game runs is 150 MB or less, a choice without a basis yet ([memory.md](../memory.md) sections 7 and 11). M6.6 measures it.
- A memory developer screen in `tests/device/` with the limit, footprint, peak, Game Mode flag, thermal state and the tier canary.
- New functions or appended struct members raise the minor ABI version (C-0005 section 1).

Out:

- RAM donors in app-extension processes. Any extension process needs a change to C-0004 section 1, and the research lists donors as a research item.
- Private calls such as `memorystatus_control` (C-0005 section 2).
- Moving PE image sections into the tier.
- 32-bit guest windows (M7.3).
- A per-title tier switch in the compatibility schema, unless the device check shows that one is needed. It would be an optional field under C-0008 section 5.

**Read first.**

- C-0005 sections 1 to 5; C-0006 section 4; C-0008 section 2; C-0004 sections 1, 2 and 4; C-0009 section 4 (the memory entitlement and the Game Mode keys); C-0011 section 1 (device metrics); C-0012 section 3 (the phase 4 gate needs the peak footprint, the limit and the Game Mode state).
- process_and_memory_model.md Q5, Q6 and Q7; ios_platform_constraints.md sections 4 and 8; roadmap-2026-10.md, its section on the three physical ceilings and its risk 4. Since 2026-12-22 parts of Q6, of Q7 and of both places in the roadmap carry the tag [product source]. Those parts are no basis for code or for a design (C-0001 section 6); [memory.md](../memory.md) has the basis that replaces them, or says that there is none yet.
- `docs/design/signals.md` (guest reservations and fault routing), `docs/design/jit.md` (the pool) and the design document of M4.4.

**Deliverables.**

- `src/native/host/` and `src/native/include/paneport/`: the sampler, the derivation, the tier service, the policy and the events. `tests/native/`: their tests.
- `external/Paneport-wine`: the physical memory report and the tier hook, on the fork's `paneport/<stage ID>` branch. This repository moves the submodule pointer.
- `src/Paneport.Interop/` and `tests/Paneport.Interop.Tests/`: bindings and conformance entries.
- `src/Paneport.Core/` and `tests/Paneport.Core.Tests/`: the launch check and the event handling.
- `tests/win32/`: a memory report program and a tier allocation program. `tests/runtime/`: their cases.
- `tests/device/`: the memory developer screen with the tier canary.
- `docs/design/memory.md`, with a row in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S6.3.1 | Limit sampler: limit, footprint, peak, Game Mode flag, cadence and timeline. | `src/native/host/` | CTest with a fake clock and fake readings: the cadence switches to 250 ms when the headroom falls below the threshold, and back when it recovers; Game Mode is reported only at the documented level; the peak is the largest value seen. |
| S6.3.2 | Reported physical memory: the derivation in the host and the report in the fork. | `src/native/host/`, `external/Paneport-wine` | CTest of the formula. Harness: with a fake limit set by the harness, the memory report program prints exactly the value the host derived, from every call it uses. |
| S6.3.3 | File-backed tier: backing file, mapping, release, accounting and the fork's hook. | `src/native/host/`, `external/Paneport-wine` | Harness: the tier allocation program commits, fills, reads back, decommits and frees 256 MiB in blocks. Every byte reads back as written, and the tier's counters return to zero after the frees. |
| S6.3.4 | Governor policy: pressure levels in the host, the launch check in Paneport.Core. | `src/native/host/`, `src/Paneport.Core/` | CTest with synthetic footprint series: each level is entered and left at the documented thresholds, with hysteresis. xUnit tests of the launch check with fake budgets and estimates, including titles with no estimate. |
| S6.3.5 | Pressure and thermal events, and the data the HUD shows. | `src/native/host/`, `src/Paneport.Interop/`, `src/Paneport.Core/` | CTest under `tsan`: events raised on any thread reach the callback only on the host event thread (C-0005 section 1). xUnit tests: events become the HUD's memory and thermal readouts. |

**Verification.**

- `native` job: CTest passes under `asan-ubsan` and `tsan` with no sanitizer report, and the conformance test passes.
- `dotnet` job: the launch check and event tests pass.
- `runtime` job: the memory report case (exact match) and the tier case (data intact, counters back to zero, no fault) pass.
- `ios` and `checks` jobs pass.
- Scripts this stage creates: the memory report program, the tier allocation program and their harness cases.
- Device check (recelilious; required before the tier is turned on by default): on the memory developer screen, the canary writes 512 MiB through the tier. Pass: the footprint grows by less than 64 MiB. [memory.md](../memory.md) section 9 says what growth to expect and why the bound is 64 MiB. The same screen shows whether Game Mode raises the limit a few seconds after the app comes to the front.

**Done when.** The automated checks pass. `docs/design/memory.md` records the derivation, the thresholds, the pressure levels, the rule for which commits use the tier, the backing file's place (with any contract change already accepted), and the canary result or "not yet verified on device".

**Risks and fallbacks.**

- The accounting that the tier relies on is in XNU's public source but not in Apple's documentation, and Apple could change it ([memory.md](../memory.md) section 9). If the canary fails, the tier stays off. L6 does not depend on it, because the 2D test title should fit without it.
- The tier trades memory for writes to the storage ([memory.md](../memory.md) section 9), and reading pages back may stutter, which is not measured. The governor uses it only for eligible large commits.
- If Game Mode does not engage, the limit stays near 6,144 MB (C-0009 section 4). The launch check and the reported memory follow the lower value.
- A reported size that is too high makes games allocate too much. One that is too low makes some games refuse to run or lower their settings. M6.6 tunes the formula with the test title.

**Hands over to.** M6.6 (connecting the launch check and the HUD data to M6.5's flow, `memoryEstimateMiB` for the test title, and tier tuning), L6 (the memory metrics and S6.0.1), L7 and L8 (larger games, and the phase 4 gate needs the peak footprint, the limit and the Game Mode state).

**Notes from earlier stages.**

- M1.2 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-10): `pp_memory_get_budget` reads both values on every call and samples nothing. Its Game Mode flag is set from 7,936 MiB (`PP_MEMORY_GAME_MODE_LEVEL_BYTES`), and the macOS test builds report a stub that `pp_test_set_memory_stub` sets (`docs/design/native-host.md` section 7). Pressure events become event kinds of `pp_event_t`, posted through the event queue of `src/native/host/event_thread.c`.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-15): `MemoryMonitor` in Paneport.Core samples `pp_memory_get_budget` and the thermal state once a second on the UI thread, from the shell's first appearance, for Diagnostics; it is not the governor's sampling. Diagnostics warns below 5,632 MB (`MemoryLimitCheck`), and the timeline keeps 600 samples (`docs/design/ios-app-head.md` section 8).
- M2.2 ([L2 brief](L2-phase-0-gates.md), session log of 2026-11-17): the file-backed tier registers its guest reservations with `pp_signals_add_reservation`. A fault in one takes the first route that fits (signals.md section 4): while the probe mode is on and its program counter lies in a JIT pool range, the probe handler gets it with `PP_FAULT_ROUTE_JIT_PROBE`; otherwise the guest fault handler gets it, with `PP_FAULT_ROUTE_THREAD_MARK` on a marked thread, `PP_FAULT_ROUTE_JIT_POOL` when its program counter lies in a pool range, and `PP_FAULT_ROUTE_RESERVATION` otherwise, also on a thread that carries no mark. The handler therefore tells a tier fault by `fault_address`, not by the route. The table holds 256 (`PP_SIGNAL_RESERVATIONS` in `src/native/host/signals/signals.h`); a tier that needs more raises it there and in [signals.md](../signals.md) section 4.

**Session log.**

- **2026-12-04 (UTC), first session.** Branch `feat/m6-3-memory-governor`, pull request [#71](https://github.com/recelilious/Paneport/pull/71). M4.4, the dependency, was Done. The coordinating session limited this session to the host-only work, because M5.2 (#66) holds the one Wine-fork slot.
  - **Done.** S6.3.1, S6.3.4 and S6.3.5, and the host side of S6.3.2 (the formula, fixed at `pp_session_start`, with its CTest), with the design in `docs/design/memory.md`. Interface version 1.10; M5.2 takes 9.
  - The brief's open questions: the host does not wait for Game Mode before it fixes the physical memory size, and the launch check does instead (`memory.md` sections 3 and 6). iOS's memory pressure is used too, through a libdispatch memory pressure source (section 4); not yet verified on device.
  - **Contract changes, drafted and not pushed**, for recelilious's review: C-0005 1.3 (section 3: the fork reads the derived memory size and the memory available, obtains file-backed memory for large commits and gives it back, and reads whether audio is active and hears of its changes) and C-0004 1.4 (the tier's unlinked backing file in `Library/Caches/Paneport/`). They are on the local branches `contract/c-0005-memory-and-audio` and `contract/c-0004-tier-backing-file`. *Superseded: recelilious accepted both on 2026-12-04, and they are in `main` with [#72](https://github.com/recelilious/Paneport/pull/72).*
  - **Left, waiting for the Wine fork** (a clone needs recelilious's approval) **and for C-0005 1.3:** the report of S6.3.2 in the fork with its harness case and memory report program, and S6.3.3's hook in `dlls/ntdll/unix/virtual.c`. *Superseded for the contract: C-0005 1.3 was accepted on 2026-12-04; only the Wine fork is still waited for.*
  - **Left otherwise:** the host side of the file-backed tier (S6.3.3), which also waits for C-0004 1.4 (*superseded: accepted the same day, and the host side was built, as the next entry says*); the memory developer screen with the tier canary in `tests/device/`; the tier allocation program. Nothing is verified on a device.
  - Paneport.Core owns no cache worth releasing yet; `MemoryWatch.ReleaseRequested` is where one subscribes.
- **2026-12-04 (UTC), first session, after recelilious approved C-0005 1.3 and C-0004 1.4** (pull request [#72](https://github.com/recelilious/Paneport/pull/72)). The coordinating session let the host side of S6.3.3 go ahead.
  - **Done.** The host's file-backed tier in `src/native/host/tier/` with `test_memory_tier` (`docs/design/memory.md` section 9). Nothing opens it: it stays off until the device check confirms its accounting. The signal dispatcher's reservation table grew from 256 to 768 for it.
  - **Left of S6.3.3:** the bridge members and the fork's hook, which wait for the Wine fork, the tier allocation program and its harness case, and the canary on the memory developer screen. This replaces the entry above where it lists the host side of the tier as left.
  - **Review and merge.** The review of #71 found nothing high or medium; its six lows are fixed. `main` with #66 is merged in, so interface 1.9 is M5.2's and 1.10 this stage's. The Wine fork parts still wait.
- **2026-12-04 (UTC), second session: the Wine fork's part.** Branch `feat/m6-3-wine-report-and-tier`, pull request [#78](https://github.com/recelilious/Paneport/pull/78), and the fork's branch `paneport/M6.3` with its pull request [recelilious/Paneport-wine#1](https://github.com/recelilious/Paneport-wine/pull/1). recelilious allowed the clone of the Wine fork for this work on 2026-12-04.
  - **Done.** The rest of S6.3.2 and S6.3.3 and the memory developer screen, which completes the stage's automated part (`docs/design/memory.md` sections 3, 8 and 9):
    - Bridge version 4 appends `get_memory`, `tier_map` and `tier_unmap`. The fork reads the physical memory size once at the session's start and its available part at each query, and reports both through the basic and performance classes of `NtQuerySystemInformation`, and so through `GlobalMemoryStatusEx`, `GlobalMemoryStatus`, `GetPhysicallyInstalledSystemMemory` and `GetPerformanceInfo`, with no swap. The shared user data's `NumberOfPhysicalPages` holds the size too.
    - The fork's hook in `dlls/ntdll/unix/virtual.c` offers the tier fresh, private, readable and writable commits of at least 1 MiB of whole host pages, in single-process mode with the JIT code pool only, and gives the pages back before it decommits, frees or unmaps them. A commit that the tier does not take stays ordinary memory.
    - `memory.exe` and `tier.exe` in `tests/win32/`, with the harness cases `memory_report` (exact values from a planted reading), `tier_on`, `tier_refused` and `tier_off`, and the case members `memory` and `memory_tier`.
    - Interface version 1.11 adds the test exports of the tier and its canary (`docs/design/native-host.md` section 9). M6.5's pull request [#77](https://github.com/recelilious/Paneport/pull/77) also raises `PP_ABI_VERSION_MINOR` and `HostAbi.Minor` from 10 to 11, so git merges the second of #77 and #78 without a conflict in those lines, and only the documents conflict. Whichever of the two merges second moves its own additions to 1.12 by hand: the constant, `HostAbi.Minor`, its entry in `native-host.md` and the version that its exports, tests and documents name.
    - The developer page Memory in `tests/device/` shows the governor's status and runs the canary with 512 MiB.
  - **The executable question of the first session's notes.** In single-process mode with the pool nothing outside the pool is executable, so a tier page that is later given an executable protection stays in the file's mapping, readable and writable for the translator; the hook never runs without the pool.
  - **Review of #78.** The coordinating session reviewed it once, at `417dbbc` with the fork at `c45c74d`, and found one high, one medium and six lows.
    - **High, fixed.** The memory page's status text had line feeds inside a regular interpolated string, which does not compile (CS1010). Only the ios job builds the device test flavor, so no local check had seen it.
    - **Medium, fixed.** The first version of `memory.md` section 3 said that the shared user data's `NumberOfPhysicalPages` stays 0. It does not: `paneport_boot` fills the shared user data after the session's start has read the size, so it holds the size in pages (1,441,792 in `memory_report`). The section's table now lists it. The message of fork commit `c45c74d` makes the same wrong claim. The fork is not rewritten for it, because a new fork commit means another cold Wine build; the next fork commit that touches this area corrects it in its message.
    - **Lows fixed.** The minor version in `native-host.md` section 2. The canary's verdict, which now fails when the system did not report the footprint. The numbering note above, which now covers either merge order. A check that the tier gives the reservation's 128 MiB back when `tier.exe` decommits them, at a new line of the program; the program now waits for the harness at each of its three lines, so the harness also reads the counters at the last line while the process still runs. And `memory.md`'s claim that `memory.exe` reads every call of section 3.
    - **Low left for the next fork pull request.** When the bridge's `get_memory` fails, `paneport_available_memory` reports no available memory; the last value that it read would be better.
  - **Left.** The device check of the brief's verification: the canary on the memory developer screen, and Game Mode's limit a few seconds after the app comes to the front. The tier stays off until the canary passes and recelilious switches the default; nothing in the app opens it before that. Nothing is verified on a device.

## M6.4 Compatibility database core

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L6 |
| Depends on | M0.3 |
| Decisions needed | None. The CI validator waits for D8 in M8.3. |
| Size | M |
| Branch | `feat/m6-4-compat-db-core` |
| Design documents | Writes `docs/design/compat-db.md`. Reads `docs/design/app-shell.md` (M0.3). |

**Goal.** Define the title schema. Give the app typed models, a loader that merges the schema defaults, the bundled snapshot and the device layer under the precedence rules of C-0008 section 1, and a writer for the device layer.

**Scope.**

In:

- `compat/schema/title.schema.json`, in JSON Schema draft 2020-12. It implements C-0008 section 2 and never contradicts it (C-0008 section 1):
  - every field, with sizes in MiB and `schemaVersion` 1;
  - the slug pattern; `jitPoolMiB` from 256 to 896; `renderScale` greater than 0 and at most 1; `metalFx` `off` or `spatial`; the fixed list of runtime identifiers. That `frameRateCap` divides the display's refresh rate is checked at run time, since the schema cannot know the display;
  - `targetDevices`, with the model identifiers of the devices in C-0001 section 2 (C-0008 section 3). The research gives `iPhone18,1` for the iPhone 17 Pro and `iPhone18,2` for the 17 Pro Max. The identifiers of the iPhone 18 Pro and 18 Pro Max are to be confirmed in this stage.
- Allow-lists for `translator` and `environment` keys. They start empty or nearly so, and later stages add entries under C-0008 section 5. The environment allow-list never contains `SteamAppId`, `SteamGameId`, `SteamAppPath` or any other variable that `steam_api` or a DRM wrapper reads (C-0008 section 5).
- `drm` has no default that would allow a launch. Absent means not yet classified (C-0008 section 2).
- Typed models in Paneport.Core, read and written with `System.Text.Json` source generators (C-0010 section 2).
- The loader for the bundled snapshot (C-0009 section 4) and for the device layer in `Library/Application Support/Paneport/compat/` (C-0004 section 4). The app checks in code the rules it relies on: types, ranges, allow-lists and the launch rule. It needs no schema library. Full schema validation in CI comes in M8.3, after D8 (C-0011 section 5).
- Precedence. The effective settings are the schema defaults, then the bundled entry, then the device layer. A `drm` value set in the bundled entry wins over a computed one while the device runs the reviewed program, and the device layer can never turn `launch` into `direct` when `drm` requires the Dock path (C-0008 section 1). Each `drm` member counts as a value of its own, so a reviewed entry can set `ceg` by hand, as C-0007 section 5 says, while the classifier computes the other three. `launch` is derived from `drm` as C-0008 section 5 says. A title with no entry runs with the defaults and shows as `untested`.
- The device layer store: one JSON file per title, named like the repository files (C-0008 section 1), written atomically. It holds the computed classification and the user's overrides. The folder is backed up (C-0004 section 4).
- Synthetic fixtures, valid and invalid, in the test project. They hold no game data and no personal data (C-0008 section 5), and they stay out of `compat/titles/`.
- A test that loads every file in `compat/titles/` through the loader's checks. Entries added before M8.3 are then checked in the `dotnet` job.
- READMEs for `compat/`, `compat/schema/` and `compat/titles/`, where they do not exist yet (C-0004 section 3).

Out:

- The CI compatibility check, with its file-name and rating checks (M8.3, after D8).
- Computing `rating`. The app shows the stored value, and `untested` for a title with no entry.
- Classification itself: M6.5 for local titles, M7.2 for Steam titles.
- The iOS side: the build step that copies `compat/` into the app bundle (C-0009 section 4) and the container paths of the snapshot and the device layer. Paneport.iOS comes with M1.1 and M1.3, which are not among this stage's dependencies, so M6.5 adds them.
- `compat/ios-builds.json` and its schema (C-0006 section 6), which M3.1 creates.
- Any data from other projects' compatibility lists (C-0008 section 5).

**Read first.**

- C-0008 sections 1 to 6; C-0007 section 5; C-0004 sections 2, 3 and 4; C-0009 section 4; C-0010 sections 2 and 7; C-0011 sections 1, 2 and 5; C-0001 section 2.
- roadmap-2026-10.md, its phase 4 paragraph, which places the database in the larger plan.
- `docs/design/app-shell.md` (M0.3), whose domain model the compatibility models join.

**Deliverables.**

- `compat/README.md`, `compat/schema/title.schema.json`, `compat/schema/README.md` and `compat/titles/README.md`.
- `src/Paneport.Core/`: the models, the loader, the precedence rules and the store.
- `src/Paneport.Desktop/`: a local folder for the fake host.
- `tests/Paneport.Core.Tests/`: the tests and the fixtures.
- `docs/design/compat-db.md`, with a row in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S6.4.1 | Title schema. | `compat/schema/` | The schema parses as JSON and declares draft 2020-12. An xUnit test reads it as plain JSON and checks that no environment allow-list key starts with `Steam` and that `targetDevices` matches the design document. A checklist in the design document maps every row of C-0008 section 2 to a schema clause. |
| S6.4.2 | Typed model and loader. | `src/Paneport.Core/` | xUnit: every valid fixture loads; every invalid fixture is rejected with the expected reason; loading, writing and loading again keeps every value. |
| S6.4.3 | Precedence rules. | `src/Paneport.Core/` | xUnit: one test for each rule of C-0008 section 1, including both exceptions; a reviewed entry that sets only `ceg` while computed values fill the other `drm` members; and tests of the launch rule of C-0008 section 5 for local and Steam titles. |
| S6.4.4 | Device layer store. | `src/Paneport.Core/` | xUnit with a temporary folder: an atomic replace (a failed write leaves the old file), one file per title, and file names that match the ids. |
| S6.4.5 | Fixtures. | `tests/Paneport.Core.Tests/` | The test code lists each invalid fixture with the rule it breaks. Review finds only fictional values in them, and the personal-data check of C-0011 section 2 passes on them once M0.2 has added it. |

**Verification.**

- `dotnet` job: `dotnet test` of `eng/ci.slnf` passes on Windows and Ubuntu, and the format check passes. Once M0.2 has added the trimmed publish of `tests/Paneport.TrimTest`, it shows no new warning.
- `checks` job: REUSE passes for the JSON files through `REUSE.toml` (C-0008 section 6). Once M0.2 has added the personal-data check, it passes on the fixtures.
- Pass: no failing test, and every rule of C-0008 sections 1 and 5 that the loader enforces has at least one test, as the design document lists.
- Scripts this stage creates: none besides the tests.

**Done when.** The checks pass. `docs/design/compat-db.md` describes how objects and arrays merge, how unknown fields and a newer `schemaVersion` are handled, and which rules the code enforces.

**Risks and fallbacks.**

- The schema can drift from C-0008. The checklist and the M8.3 check catch drift, and the contract wins.
- Merging nested objects can surprise. The design document fixes the semantics and the tests pin them.
- If an identifier of a target device cannot be confirmed, the schema lists the confirmed ones, and the design document records the gap for a later schema change.
- This stage depends only on M0.3. The trimmed test app and the personal-data check come from M0.2, which the plan runs in the same wave as M0.3 (plan section 6.3). If they are not merged when this stage runs, the pull request says which checks have not run. The personal-data check then covers `compat/` and `tests/` on every later run of the `checks` job (C-0011 section 2).

**Hands over to.** M6.5 (local title entries, the session configuration, and the iOS paths and bundling of the snapshot), M6.6 (the test title's entry and the layout field), M7.1 and M7.2 (Steam titles), M8.3 (the CI check reuses the models and the schema).

**Notes from earlier stages.**

- M0.3 ([L0 brief](L0-foundation.md), session log of 2026-10-30): `docs/design/app-shell.md` sections 2 and 10: the title schema must use the slug pattern of `TitleId`, `^[a-z0-9]+(-[a-z0-9]+)*$`, unless recelilious reads C-0008 section 1 differently, in which case the two are aligned through C-0008.

**Session log.**

- **2026-10-31 (UTC), first session.** Branch `feat/m6-4-compat-db-core`, pull request [#11](https://github.com/recelilious/Paneport/pull/11). M0.3, the only dependency, was Done, and the brief needs no decision.
  - **Done.** S6.4.1: `compat/schema/title.schema.json`, with the slug pattern of `TitleId`, as the note above asks, empty allow-lists, and the target devices `iPhone18,1`, `iPhone18,2`, `iPhone19,2`, `iPhone19,3` and `iPhone19,7`, which this session confirmed against ipsw.me, EveryMac and AppleDB; the 18 Pro Max has two identifiers. S6.4.2 to S6.4.4: the model, reader, writer, precedence rules, launch rule, bundled snapshot and device layer store in `src/Paneport.Core/Compat/`, with `ThermalState` in `Hosting/`. S6.4.5: 86 synthetic fixtures, each invalid one listed with the rule it breaks. Paneport.Desktop has `LocalFolders` and copies `compat/` next to the program. `docs/design/compat-db.md` records the design, with the checklist against C-0008 and the rules the code enforces with their tests.
  - **Decisions in the design, for review.** The device layer's `ceg` is only `unknown`, so only a reviewed entry opens the Direct path, the safe side of M6.5's open question. A reviewed entry states `launch` only when its own `drm` decides it. A reviewed local entry with `steamApi` or `steamStub` true or `ceg` `yes` is rejected. Unknown fields are rejected in both layers. A path segment that ends in a dot or a space is rejected.
  - **Verification.** On Windows: the locked restore, a build with no warning, 311 tests (168 new), both format checks, the trimmed publish, the personal-data scan (0 findings, now over `compat/` too), and the license and toolchain checks all pass. PowerShell 7.6's `Test-Json` agreed with the loader on every bundled fixture except the two where the code is stricter, and rejected the device fixtures because the schema requires what a reviewed file must hold, `name` and, for a local title, `executable` (`compat-db.md` section 9). `/code-review` found six points; five are fixed, and one, a rename across two stores of one folder on Windows, is a documented limit. REUSE, gitleaks and lychee run only in CI.
  - **Notes left** for M6.5 (the `ceg` question, an update operation, the iOS paths, the database in the services), M7.1 (the database in the services) and M8.3 (where the schema and the code differ).
  - **For the next session.** Only the merge is left, so M6.4 and S6.4.1 to S6.4.5 are Done in this commit (plan section 3.3).
- **2026-11-01 (UTC), second session.** Same branch and pull request. An independent review of `5a39578`, which reproduced each finding by running the code, found two medium points to fix, one medium question for recelilious and several low points.
  - **Done.** A name or string that escapes half of a surrogate pair, such as `"\ud800"`, made the reader throw, so one such file hid its whole layer; the scan now rejects it as `Json` at `$`. A path from the serializer shows only plain names and indices, and Paneport.Core lets its tests see internals to test that guard. A stated `dock` now follows C-0008 section 5: it is rejected only where the entry's own `drm` sets `ceg` to `no` and no marker to true, which replaces the first session's rule for a stated `launch`. A marker that the classifier cannot rule out is recorded as true, because `drm` holds only booleans, so an uncertain title takes the Dock path or is refused (`compat-db.md` sections 3 and 5). The schema and the code now agree on blank names (U+0085 and U+FEFF), on the maximum of `memoryEstimateMiB`, `frameRateCap` and `peakMemoryMiB`, and on a slug of at most 64 characters (`TitleId.MaxSlugLength`), and text with an unpaired surrogate is rejected. New tests cover the cleanup after a failed save, a path segment that ends in a space, the stated `dock` cases and the redaction of the serializer's paths; each fails when its rule is removed. The reads and writes document their I/O exceptions, whose messages can hold a local path, and `compat-db.md` records that the flush on iOS is `fsync`, so a power loss can still lose a recent save. It also corrects how a device `executable` replaces its arguments, which rules a device file follows, and the `Test-Json` result.
  - **Verification.** On Windows: the locked restore, a build with no warning, 350 tests (39 new), both format checks, the trimmed publish with no warning, the personal-data scan (0 findings), and the license and toolchain checks all pass. `Test-Json` accepts every valid bundled fixture and rejects every invalid bundled one except `fraction-integer.json` and `report-bad-date.json`. REUSE, gitleaks and lychee run only in CI.
  - **Waiting for recelilious.** The device can run another program than the reviewed one while the reviewed `drm` still opens the Direct path: a device `executable` such as a launcher whose computed `steamStub` is true, or a local device entry whose `exeSha256` is not in the reviewed list, still takes Direct. The code follows "a `drm` value set in the bundled entry always wins" of C-0008 section 1 literally. The proposed rule applies the reviewed `drm` only while the device runs the reviewed program, and otherwise the device's classification alone. It needs recelilious's decision and probably a change to C-0008.
  - **Notes left** for M6.5 (uncertain markers, the slug's length), M7.2 (uncertain markers) and L7 (the `ceg` question of S7.0.3).
  - **For the next session.** M6.4 and S6.4.1 to S6.4.5 are In progress again until the question above is answered. The commit that settles it sets them to Done (plan section 3.3).
- **2026-11-01 (UTC), the reviewed program.** recelilious chose the proposed rule: the reviewed `drm` counts only while the device runs the reviewed program.
  - **Contract proposal.** `contract/m6-4-reviewed-program`, committed locally and not pushed (C-0012 section 2): C-0008 1.1 limits the first exception of section 1 to the reviewed program, and C-0007 1.1 says the same in section 5.
  - **Done.** `CompatPrecedence.Merge` takes the bundled `drm` only while the device runs the reviewed program: for a Steam title, the device layer names no other `executable.path`, and a path where the bundled entry names none is another program; for a local title, the device layer has an entry whose `exeSha256` values are all reviewed, whatever path it names. Otherwise only the computed classification counts, which gives the Dock path or a refusal, and `EffectiveTitleSettings.ReviewedClassification` says why (`OtherProgram`, `UnreviewedBuild`). Two tests cover both scenarios of the review, a launcher with SteamStub and an unreviewed local build, and the cases that keep Direct; both fail without the rule. `compat-db.md` sections 4, 8 and 10 describe the rule and the pending contract change.
  - **Verification.** On Windows: the locked restore, a build with no warning, 352 tests (2 new), both format checks, the trimmed publish with no warning, the personal-data scan (0 findings), and the license and toolchain checks all pass. REUSE, gitleaks and lychee run only in CI.
  - **Notes left** for M6.5 and M7.2 (the reviewed program).
  - **Left.** recelilious reviews the contract proposal. Once it is accepted, the contract branch is pushed and merged first; then M6.4 and S6.4.1 to S6.4.5 are set to Done in this branch's last commit, and recelilious merges #11, which stays a draft until then.
- **2026-11-01 (UTC), contract acceptance.** recelilious accepted the contract proposal. The acceptance commit on `contract/m6-4-reviewed-program` applies C-0007 1.1 and C-0008 1.1 and drops their proposal sections, and the branch is pushed with its pull request, [#14](https://github.com/recelilious/Paneport/pull/14), which merges before #11. `compat-db.md` now quotes the accepted rule and no longer lists the contract change as open, and the notes for M6.5 and M7.2 cite C-0008 1.1.
  - **For the next session.** The verification above still holds, and this commit changes only text. Only the merges are left, #14 first and then #11, so M6.4 and S6.4.1 to S6.4.5 are Done in this commit (plan section 3.3).
- **2026-11-10 (UTC), verification findings.** Branch `fix/m6-4-verification-findings`, based on `main` at `d8d6291`, pull request [#16](https://github.com/recelilious/Paneport/pull/16). An independent check of `main` at `cab0050`, which ran the code, found two medium points and some wrong or missing text, and recelilious approved fixing them in one small pull request. M6.4 stays Done, and no contract changes.
  - **Done.** A reviewed Steam entry whose classification allows the Direct path, with no `executable` in either layer, gave Direct with no program to start (C-0007 section 5). Where no layer names an `executable`, the merge now gives the Dock path, or a refusal for a local title, and the schema and the code reject a stated `direct` without an `executable`. New tests cover the branches of the reviewed-program rule that keep the Direct path closed: an empty or missing `exeSha256` in a device entry, another program or an unreviewed build whose device entry has no `drm` yet, a reviewed Steam program without a device entry, reviewed blockers under another program, and the reviewed settings other than `drm`, which still apply. The fixtures `empty-hash-list.json` cover an empty `exeSha256` in both layers. Each of 14 mutants, one per new branch or check, fails the new tests meant for it. The `name` pattern now names every white-space unit outside ASCII, because `Test-Json`, built on JsonSchema.Net, reads `\s` as ASCII only and accepted names that the code rejects; a test compares the pattern with the code under .NET's dialect and its ECMAScript option. No source file holds a raw U+FEFF any more: the byte-order mark check uses `Encoding.UTF8.Preamble`, and the comments and `compat-db.md` write the pattern as ASCII text.
  - **Text.** The briefs of M6.4, M6.5 and M7.2 say that a reviewed `drm` wins only while the device runs the reviewed program, and "the Dock path or a refusal" now says "once classified", because the title is Unclassified before. `compat-db.md` corrects which device fixtures `Test-Json` rejects and why, the `notes` row, a local title's computed marker and the example of `DeleteAsync`'s exception. It also records that the stated-`dock` rule is narrower than the text of C-0008 section 5 on purpose, what a reviewed value hides for a Steam title, which is judged by its path, and that the app takes no device arguments from free text without a check.
  - **Verification.** On Windows: the locked restore, a build with no warning, 366 tests (14 new), both format checks, the trimmed publish with no warning, the personal-data scan (0 findings), and the license and toolchain checks all pass. `Test-Json` accepts every valid bundled fixture, rejects every invalid bundled one except `fraction-integer.json` and `report-bad-date.json`, and rejects a name of each white-space unit. REUSE, gitleaks and lychee run only in CI.
  - **Notes left** for M6.5 (an import's slug, another build's rating, device arguments), M6.6 (the hash of the copy on the device), M7.1 (another program's rating), M7.2 (no program means Dock, device arguments, what a reviewed Steam value hides) and L7 (the entries of S7.0.3).
  - **Proposed follow-up.** recelilious chose not to add these tests now. No test protects these rules, which a file can reach: U+0000 to U+001F in a path, and each of `*`, `?`, `"`, `<`, `>` and `|` alone; an `fpsLow1` of 0 or -1, and a frame rate of `1e400`, which only the `double.IsFinite` check rejects; a report rated `runs` or better without `fpsMedian`, and one without `peakMemoryMiB`; the limit of 64 characters in `CompatPath.IsPlainName`, and its empty name; the mapper's integer range; `TitleFolder`'s read limit; `DeleteAsync`'s cleanup of a leftover temporary file; and `ThrowIfCancellationRequested` before the move. The verifier's mutation runs left 45 of 142 mutants alive in all; the survivors not listed here need an entry made in code, or are equivalent.
  - **For the next session.** Only the merge is left. M6.4 and S6.4.1 to S6.4.5 stay Done.

## M6.5 Game import and session flow

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L6 |
| Depends on | M6.4, M5.2, M2.1 |
| Decisions needed | D9: how the app asks for the relaunch. recelilious decides before the stage starts. Options: (a) a screen that asks the user to close Paneport in the app switcher and open it again; (b) a button that ends the app, after which the user opens it again; (c) option (b) plus a local notification that reopens the app with one tap, which needs notification permission and is to be confirmed in this stage. There is also a question on `ceg` for local titles, under Risks and fallbacks. |
| Size | L |
| Branch | `feat/m6-5-import-and-session-flow` |
| Design documents | Writes `docs/design/session-flow.md` (with the D9 decision) and `docs/design/pe-classifier.md`. |

**Goal.** Let the user import a Windows game through the Files app, classify it by reading its files, and refuse it when it shows a Steam marker. Run it in a session built from its compatibility entry, with an in-game menu, a performance HUD, and the relaunch prompt after the session.

**Scope.**

In:

- Import:
  - A folder picked with `UIDocumentPickerViewController`, or placed in `Documents/Import/` through the Files app (C-0004 section 4, with the Info.plist keys of C-0009 section 4), goes into `Library/Application Support/Paneport/library/<slug>/`. The app creates `Documents/Import/` at start, so that the folder shows in the Files app. A folder that is already in the container is moved instead of copied where the file system allows it; to be confirmed in this stage.
  - Free space is checked first. The import shows progress and can be cancelled, and a cancelled import leaves nothing behind.
  - The library folder is excluded from backup, and the mark is set again after files are replaced (C-0004 section 4). The research notes that the flag can reset (precedents_and_ux_layer.md KQ5).
  - Removing a title deletes its files and its device-layer entry.
- The main program. It is matched by `exeSha256` against bundled `local-` entries, or the user chooses it among the `.exe` files. The choice is stored in the device layer.
- The PE classifier in Paneport.Core, where C-0007 section 2 puts classification:
  - Steam API: `steam_api.dll` or `steam_api64.dll` present anywhere in the install folder, or imported by any program file in it through its normal or its delay-load imports. File names and imported names match in any letter case, because the iOS file system is case-sensitive and Windows names are not (precedents_and_ux_layer.md KQ5);
  - SteamStub: a wrapper on the main program. The research found only one community-reported signal, a section name, and calls it unverified (steam_launch_single_process.md Key Question 6). The classifier implements the signals the design document lists, and treats an unusual or malformed main program as uncertain, never as clean;
  - `steam_appid.txt`: recorded, never created;
  - CEG: cannot be detected by reading files. The computed classification leaves it `unknown`, and the value comes from the reviewed entry (C-0007 section 5).
  The classifier only reads. It is written from public PE format documentation with our own structure definitions (C-0003 section 5), and nobody who writes it reads the source code of DRM-removal tools (C-0007 section 5). The result goes into the device layer, and a `drm` value from the bundled entry wins while the device runs the reviewed program (C-0008 section 1).
- Synthetic PE files. A writer in the test project builds them for the unit tests, and a file-based tool, `tools/SyntheticPe.cs`, writes test folders for manual and device checks (C-0011 section 1). Its output is never committed.
- Local title entries: `local-<slug>`, with a slug of lowercase letters, digits and single hyphens that is unique in the folder (C-0008 section 1), and the `exeSha256` of the main program.
- Refusal. A local title is launched only when `steamApi` and `steamStub` are false and `ceg` is `no`. Otherwise the app refuses and shows which value blocks the launch (C-0008 section 5, C-0007 section 5).
- The launch flow:
  - choose the title, then run the memory launch check of M6.3 when it exists;
  - set up JIT when the state is not `ready`, with the sequence of C-0006 section 3 and the pool size of C-0006 section 4, including `jitPoolMiB`;
  - start the session with the configuration of C-0005 section 2: architecture, translator options, environment, blocked helper programs, graphics settings, the prefix from `prefix` and the title id, and the locale from the settings. An `isolated` prefix is created from the template prefix when it is missing (plan section 7.4);
  - launch `executable.path` with its working directory and arguments through `pp_process_launch`. The install folder must be reachable from Windows. How the single-process Wine fork publishes drive letters is to be confirmed against M4.3 and M4.4;
  - show clear messages for `PP_E_JIT_NOT_READY` and `PP_E_SESSION_EXISTS`.
- The relaunch prompt (D9). It appears when the session ends, whether the game quit, exited or crashed (C-0004 section 1). After a relaunch, if the previous launch left a crash record (C-0005 section 2), the app says so once.
- The in-game menu. A small overlay button opens it, and so does a controller button combination chosen in the design document. It offers Resume, Quit game, the HUD on or off, the on-screen gamepad on or off, and the 10-minute measurement. While it is open, no input reaches the game. Whether it also freezes the game's threads is decided in the design document. That would need a new host function under C-0005 section 1. Otherwise the menu only holds back input.
- The HUD:
  - It shows the median and 1% low fps over the last few seconds and over a measurement, the footprint, the limit, the Game Mode flag and the thermal state. It redraws at most twice a second, because an overlay that animates competes with the game for GPU time and wake-ups (avalonia_ui_layer.md section 3.1 rules 6 and 7, and section 4, E2).
  - Frame times come from host counters. The present path reports each present through the Wine bridge (C-0005 section 3) into a ring that the host keeps, and a new [any] function lets .NET read it (C-0005 section 1). Which part of the present path reports presents is to be confirmed against what M5.1 and M5.2 built. C-0004 section 2 lists the allowed dependency directions and gives the DXMT fork no direct path to the host.
  - The design document defines the 1% low. The proposal is the frame rate at the 99th percentile of frame times, with the average of the slowest 1% of frames reported as well.
- Metrics recording and export. The export holds the frame times, the memory samples, the thermal timeline, the Game Mode flag, the evidence fields that the app can know, and the session log. The recording is kept on disk, so the last session can still be exported after the relaunch. Before export the app removes the personal data listed in C-0012 section 4 (C-0004 section 4). `tools/SessionMetrics.cs` computes the median, the 1% low, the peak footprint and the thermal states over time from an export. It prints the metrics table of the evidence record, a `reports` entry for the title file (C-0008 section 4), and a summary of the session log that names the Direct3D device the game created, from log lines that the design document lists.
- The iOS side of M6.4's loader: the container paths of the bundled snapshot and the device layer, and the build step that copies `compat/` into the app bundle (C-0009 section 4), unless a stage this one depends on already added it.
- Connections to M6.1, M6.2 and M6.3. Where one of them is already Done, the launch flow, the menu and the HUD use it. Whatever is not yet available is connected by M6.6 or by the integration session of L6.

Out:

- Steam titles: their classification and direct launch (M7.2), and Dock launches (M8.2).
- Setup-task sessions such as installers (C-0004 section 1), and Microsoft runtimes (plan sections 7.5 and 10).
- Exporting saves (D10, L7).
- Games that start other Windows processes (M8.1).

**Read first.**

- C-0007 sections 1, 2 and 5; C-0008 sections 1, 2, 4 and 5; C-0004 sections 1, 2 and 4; C-0005 sections 1, 2 and 3; C-0006 sections 3, 4 and 5; C-0009 section 4; C-0011 sections 1 and 2; C-0012 section 4; C-0003 section 5; C-0001 section 7.
- steam_launch_single_process.md Key Question 6; precedents_and_ux_layer.md KQ5; avalonia_ui_layer.md sections 3.1 and 4; graphics_directx_to_metal.md KQ7 and KQ8.
- `docs/design/compat-db.md` (M6.4), `docs/design/app-shell.md` (M0.3), `docs/design/jit.md` (M3.1, the JIT flow), the design document of M5.2 (DXMT), and the overlay design document of M2.1.

**Deliverables.**

- `src/Paneport.Core/` and `tests/Paneport.Core.Tests/`: the import service, the classifier, local entries, the launch state machine, the statistics and the recorder, and the synthetic PE writer.
- `src/Paneport.UI/` and `tests/Paneport.UI.Tests/`: the import screens, title details, relaunch prompt, in-game menu and HUD.
- `src/Paneport.iOS/`: the document picker, the container paths (including those of M6.4's loader), the bundling step for `compat/`, the backup flag, and the share sheet for the export.
- `src/Paneport.Interop/`, `tests/Paneport.Interop.Tests/`, `src/native/host/`, `src/native/include/paneport/` and `tests/native/`: the frame-time counters and the session configuration.
- `external/Paneport-wine` or `external/Paneport-dxmt`, as found: present reporting, on the fork's `paneport/<stage ID>` branch. This repository moves the submodule pointer.
- `tools/SyntheticPe.cs` and `tools/SessionMetrics.cs`, with `tools/README.md` updated.
- `tests/win32/`: the console test program (plan section 7.2), extended to print its arguments, working directory and environment. `tests/runtime/`: the session configuration and present-count cases.
- `docs/design/session-flow.md` and `docs/design/pe-classifier.md`, with rows in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S6.5.1 | Import pipeline: picker, copy or move, progress, cancel, free space, backup flag and removal. | `src/Paneport.Core/`, `src/Paneport.iOS/`, `src/Paneport.UI/` | xUnit with a temporary folder and a fake backup flag: progress reaches 100%; a cancel leaves nothing; too little space refuses before copying; every replaced file is marked again. UI tests of the import screen. |
| S6.5.2 | PE classifier and synthetic PE generator. | `src/Paneport.Core/`, `tests/Paneport.Core.Tests/`, `tools/SyntheticPe.cs` | xUnit on generated files: each marker is found in each place that C-0007 section 5 names, including names in other letter cases and delay-load imports; a clean program in a clean folder classifies as clean; malformed files classify as uncertain; the folder's files are unchanged afterwards (hashes and times). A folder written by the tool is flagged by the classifier. |
| S6.5.3 | Local title entries: slug, `exeSha256`, the match with bundled entries, and the refusal rule. | `src/Paneport.Core/` | xUnit: slugs follow C-0008 section 1 and stay unique; the hash covers the main program; a matching bundled entry is found; every combination of `drm` values that C-0008 section 5 does not allow for a local title is refused. |
| S6.5.4 | Launch flow: state machine, session configuration and process launch. | `src/Paneport.Core/`, `src/Paneport.iOS/`, `src/Paneport.Interop/`, `src/native/host/` | xUnit against a fake host: a JIT state other than `ready` leads to the JIT setup; both error codes produce their messages; a refusal by the launch check stops the launch. Harness: a session started with a configuration taken from a fixture entry runs the console program, which prints its arguments, working directory and allow-listed environment exactly as configured. |
| S6.5.5 | Relaunch prompt and the crash-record notice. | `src/Paneport.UI/`, `src/Paneport.Core/` | UI tests: after a session-ended event from the fake host, the prompt appears as D9 decided and no launch is offered; with a crash record present at start, the notice appears once. |
| S6.5.6 | In-game menu. | `src/Paneport.UI/`, `src/Paneport.Core/` | UI tests: the overlay button and the controller combination open it; while it is open, a fake input sink that stands in for M6.1's passes nothing to the game; Quit calls `pp_process_terminate` and then `pp_session_stop` on the fake host, in that order. |
| S6.5.7 | HUD and frame-time counters. | `src/native/host/`, the present path in a fork, `src/Paneport.Core/`, `src/Paneport.UI/` | CTest under `tsan`: the counter ring with concurrent writes and reads. xUnit: the median and 1% low of synthetic frame-time series equal hand-computed values. Harness: the presents counted for M5.2's Direct3D 11 triangle program match the number of frames the program reports, within 1. If the program does not print a frame count yet, this stage adds it. |
| S6.5.8 | Metrics export and summary tool. | `src/Paneport.Core/`, `src/Paneport.iOS/`, `tools/SessionMetrics.cs` | xUnit: an export built with planted personal values (a device name, a local path, an e-mail address) contains none of them, and an export written before a simulated relaunch can still be read after it. The tool's numbers and log summary on a synthetic export equal the expected ones. |

**Verification.**

- `dotnet` job: all tests pass, including the UI tests, and the format check passes.
- `native` job: CTest passes under `asan-ubsan` and `tsan`, and the conformance test passes with the new structs.
- `runtime` job: the session configuration case and the present-count case pass as S6.5.4 and S6.5.7 state.
- `ios` and `checks` jobs pass. The personal-data check passes on the fixtures and the sample exports.
- Scripts this stage creates: `tools/SyntheticPe.cs`, `tools/SessionMetrics.cs` and the two harness cases.
- Device check: the whole flow is accepted in L6 (steps 5 to 18). Until then the pull request marks it "not yet verified on device".

**Done when.** The checks pass. `docs/design/session-flow.md` records D9, the launch states, the menu, the HUD definitions and the export format. `docs/design/pe-classifier.md` lists every signal with its public source, and records that real samples are checked only on the device, with results only in evidence records (C-0007 section 5).

**Risks and fallbacks.**

- `ceg` for local titles. C-0008 section 5 launches a local title only when `ceg` is `no`, and C-0007 section 5 says that CEG cannot be detected and is set by hand in the title's entry. This brief therefore takes `ceg` from the reviewed entry, which M6.6 writes for the test title, and any other local title is refused until it has one. Whether the user may set `ceg` in the device layer is a question for recelilious. If the answer needs a change to C-0007 or C-0008, it goes through the contract process (C-0012 section 2).
- The SteamStub signal is unverified (steam_launch_single_process.md Key Question 6). The classifier errs toward "uncertain", which refuses a local title. Real samples are checked only on the device: the D6 title in L6, and Steam titles in L7 and L8.
- Frame times taken at different points of the present path give slightly different numbers. The design document says where they are taken, and the evidence names it.
- If the drive setup of M4.3 and M4.4 cannot reach the library folder, the session adds a mapping for it, and the design document says how.
- The in-game menu, its button and the HUD draw in the transparent overlay of M2.1. If the overlay fallback of C-0012 section 3 was adopted, the menu and the HUD follow it, as in M6.1's risks.

**Hands over to.** M6.6 (the full flow and the measurement tools), L6 (the acceptance flow), M7.2 (the classifier and the direct launch for Steam titles), M8.2 (the launch flow gains the Dock path), M8.4 (the measurement tools).

**Notes from earlier stages.**

- M0.3 ([L0 brief](L0-foundation.md), session log of 2026-10-30): `docs/design/app-shell.md` section 10 leaves to this stage whether Wine needs the locale setting in another form, such as `de_DE.UTF-8`, which the session flow then converts.
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-10-31): the device layer's `ceg` is only `unknown`, so a local title is refused until a reviewed entry sets `ceg` to `no`. If recelilious lets the user set it, the rule in `TitleEntryRules` and the merge in `CompatPrecedence` change (`compat-db.md` sections 3 and 10).
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-10-31): `DeviceLayerStore` loads, saves and deletes, but has no update; two callers that each load, change and save can lose one change. This stage decides whether to add one, and what it does with a rejected file (`compat-db.md` section 10).
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-10-31): the iOS head opens `CompatDatabase` over `compat/titles` in the bundle and `Library/Application Support/Paneport/compat/`. No head adds the database to `AppServices` yet; the first stage whose page reads it does (`compat-db.md` section 7).
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-11-01): the classifier stores true for a marker it cannot rule out, such as SteamStub on a main program it cannot parse, because `drm` holds only booleans and a missing member means not yet classified. `LaunchRule` then refuses the local title, as S6.5.3 expects, and a title is Unclassified only until the classifier has run (`compat-db.md` sections 3 and 5).
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-11-01): a slug is at most 64 characters (`TitleId.MaxSlugLength`), so a slug derived from a folder or program name is cut to fit (`compat-db.md` section 2).
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session logs of 2026-11-01 and 2026-11-10): a reviewed `drm` counts only while the device runs the reviewed program (C-0008 1.1 section 1). The layers pair by file name, hence by slug, so an import whose hash matches a reviewed build takes that bundled entry's slug, or the merge never meets the entry. The device entry lists in `exeSha256` the hash of the program the device runs. Under a bundled entry of the same slug that sets `drm`, a hash that the entry does not list gives `UnreviewedBuild`; without such an entry, `EffectiveTitleSettings.ReviewedClassification` is `None`. Either way only the computed classification counts, and the title is refused once classified. Show the reason (`compat-db.md` section 4).
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-11-10): where the device runs an unreviewed build, only `drm` stops counting; the rating, the reports and the other reviewed settings still come from the bundled entry (C-0008 1.1 section 1). This stage decides whether the title's page says that they belong to another build (`compat-db.md` section 10).
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-11-10): C-0008 section 5 forbids `arguments` that skip a launcher or an ownership check, and review checks that only in `compat/titles/`, never in a device file. The reviewed-program rule looks at the program and not at its arguments (C-0008 1.1 section 1), so a device entry that changes only the arguments keeps the reviewed classification. The app therefore takes no device `arguments` from free text without a check; if this stage lets the user set arguments, its design document says how that check works (`compat-db.md` section 8).
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-15): `StorageBootstrap.MarkAgain` renews the backup mark of a folder that says "No" after files in it were replaced, as C-0004 section 4 asks; a stage that writes into `prefixes/`, `library/`, `downloads/` or `runtime/` calls it. The bundle does not carry `compat/` yet (`docs/design/ios-app-head.md` section 9).
- M4.3 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-24): the drive letters. A launch whose `pp_process_config_t` names a `program_folder` maps that folder as `D:` through the prefix's `dosdevices/d:` before the process starts, and the program runs as `D:\<program>`, in that folder. The session's start removes every drive letter that maps `/` and the `d:` of an earlier launch, and the boot step publishes the prefix's letters as `\??\X:` links, which `GetLogicalDrives` lists ([single-process-wine.md](../single-process-wine.md) sections 5 and 9).
- M2.1 ([L2 brief](L2-phase-0-gates.md), session log of 2026-12-03): the menu and the HUD are overlays over the game view (`RootViewController.ShowOverlay` and `HideOverlay`, `docs/design/game-view-and-overlay.md` section 2), and `FrameStatistics` gives the median and the 1% low. Touches near the screen's edges can be delayed or cancelled by the system's gestures; whether the session screen defers them and hides the home indicator is for this stage.
- M6.3 ([M6.3 brief](#m63-memory-governor-and-file-backed-tier), session log of 2026-12-04): before JIT is set up, the launch flow calls `LaunchMemoryCheck.CheckAsync` with the title's `memoryEstimateMiB` and `jitPoolMiB` and shows `Describe()` of a refusal. The HUD reads `MemoryWatch.Status` and calls `MemoryWatch.Refresh` for new numbers; each app head creates the watch but keeps no reference, so this stage puts it where the HUD finds it (`docs/design/memory.md` sections 6 and 7).

**Session log.**

- **2026-12-04 (UTC), branch `feat/m6-5-import-and-session-flow`, based on `main` at `795414f`.**
  - **Decisions.** D9: a button that ends the app (the development plan's D9 row). `ceg` for local titles: recelilious decided that the user may declare that a local game carries none, which was not the recommended answer. That needs C-0007 1.3 and C-0008 1.2 (the entry of 2026-12-05 below).
  - **Done.** The import (S6.5.1), the classifier with `tools/SyntheticPe.cs` (S6.5.2), local entries, the declaration and the refusal rule (S6.5.3), the launch flow and the harness's session configuration case (S6.5.4), the relaunch prompt and the crash notice (S6.5.5), the in-game menu (S6.5.6), the host's frame ring with `pp_frames_read` as version 1.12 of the host interface, its binding, the frame rates and the HUD (S6.5.7), the session record, its redacted export and `tools/SessionMetrics.cs` (S6.5.8), the iOS side, `docs/design/session-flow.md` and `docs/design/pe-classifier.md`.
  - **Not built.** S6.5.7's report of presents: the runtime reports none yet. The hook in `wineios.drv`, its member of `wine_bridge.h` and the present-count harness case wait for the Wine fork, which another stage's pull request holds; they start after the coordinating session says so. Until then the HUD and the measurements say that no frames were reported.
  - **Verification.** On Windows: the build of `eng/ci.slnf` with no warning, its 1361 tests, both format checks, the trimmed publish, the personal-data scan (0 findings), and the license and toolchain checks all pass. In WSL: the frame ring's tests pass under ThreadSanitizer and under AddressSanitizer and UndefinedBehaviorSanitizer with clang, and the harness's case reader tests pass with gcc and clang. The `ios` and `runtime` jobs run only in CI. Not yet verified on device.
  - **Left.** The report of presents (above); the input of M6.1 behind `IGameInput` and `MenuChord` and the audio of M6.2; a working directory other than the install folder, which needs a member of `pp_process_config_t`; the text of DXMT's device lines, which is to be confirmed (`session-flow.md` section 9).
- **2026-12-04 (UTC), the review of [#77](https://github.com/recelilious/Paneport/pull/77).** The coordinating session's review found five medium and three low points, and all are fixed: the framework check knows `frames.h`; a session start that fails after the host counts the session ends in the relaunch prompt; a folder with a link is copied without it rather than moved; the import tests count the backup marks; the export removes whole device paths, with backslashes and in Wine's NT form too; a test sets a title's `jitPoolMiB`; the game screen returns the layer only when it took it; and the HUD shows no rates during a stall. The `ceg` declaration also follows the reviewed text of the contract draft: the main program only, valid while the device entry lists exactly its hash. On Windows, 1375 tests pass.
- **2026-12-04 (UTC), `main` with [#76](https://github.com/recelilious/Paneport/pull/76) and [#78](https://github.com/recelilious/Paneport/pull/78) merged into [#77](https://github.com/recelilious/Paneport/pull/77).** [#78](https://github.com/recelilious/Paneport/pull/78) merged first, so version 1.11 of the host interface is M6.3's and this stage's frame group is version 1.12. The crash notice covers M2.4's managed exception record as well as the host's record. The harness counts `program_folder` among the members that need a session.
- **2026-12-05 (UTC), contract acceptance.** recelilious approved the draft as written at 00:29. [#79](https://github.com/recelilious/Paneport/pull/79) applies C-0007 1.3 and C-0008 1.2 word for word, and this stage's pull request merges after it.
- **2026-12-05 (UTC), the statuses before the merge of [#77](https://github.com/recelilious/Paneport/pull/77).**
  - **Verification.** CI run 47391575581, on the merge with [#76](https://github.com/recelilious/Paneport/pull/76) and [#78](https://github.com/recelilious/Paneport/pull/78), passed all six jobs, the harness's `session_config` case among them. Not yet verified on device.
  - **Statuses.** S6.5.1 to S6.5.6 and S6.5.8 are Done with this merge. S6.5.7 and M6.5 stay In progress.
  - **For the next session.** Left of S6.5.7: the report of presents, which is the hook in the Wine fork's `wineios.drv`, the next member of `wine_bridge.h` and the present-count harness case. The fork clone it needs is a download, which recelilious has not approved yet.
- **2026-12-05 (UTC), the report of presents.** Branch `feat/m6-5-present-report`, based on `main` at `4724145`, and the Wine fork's branch `paneport/M6.5` from `paneport/integration` at `c45c74d` ([fork pull request #2](https://github.com/recelilious/Paneport-wine/pull/2), head `3739c6c`). recelilious approved the depth-1 fork clone at 06:03 UTC.
  - **Done.** Bridge version 5 with `report_present`; the display driver calls it for each present of a swapchain (`session-flow.md` section 6); the host records it in the frame ring; a native test through the fake fork; the harness member `present_count` on `d3d11_triangle`. The host interface's version is unchanged. The same fork pull request takes M6.3's two low review points, on the coordinating session's word: a failed `get_memory` keeps the last available value (`memory.md` section 3), and the fix's commit message corrects `c45c74d`'s statement that the shared user data's page count stays 0.
  - **Verification.** In WSL: the case reader and case file tests pass with the new member under ThreadSanitizer and under AddressSanitizer with UndefinedBehaviorSanitizer, and clang-format passes. The native session tests, the harness's child, the driver and the present-count case build and run only in CI. Not yet verified on device.
- **2026-12-05 (UTC), the statuses before the merge of [#81](https://github.com/recelilious/Paneport/pull/81).**
  - **Verification.** CI run 47487601697 passed all six jobs. In its `runtime` job `d3d11_triangle`, now with the present count, passed in both modes, so the host counted the program's 1,000 frames within 1. The review found nothing to fix. Not yet verified on device.
  - **Statuses.** S6.5.7 and M6.5 are Done with this merge.
  - **Open for later stages.** The input of M6.1 behind `IGameInput` and `MenuChord` and the audio of M6.2; a working directory other than the install folder, which needs a member of `pp_process_config_t`; the text of DXMT's device lines (`session-flow.md` section 9); and everything on the device. After the merge `paneport/integration` of the Wine fork moves to `3739c6c`.

## M6.6 Performance pass for the test game

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L6 |
| Depends on | M6.1, M6.2, M6.3, M6.5, M4.5 |
| Decisions needed | D6: the L6 test title, which is Gunbrella since 2026-12-23. The L6 brief above lists what the title must fit. Only S6.6.5 and the device measurements need it; S6.6.2, S6.6.3, S6.6.6, the host part of S6.6.4 and the glue check were built without it. S6.6.1 changes the Wine fork, and recelilious decides each fork clone and each fork change (plan edit of 2026-12-17, session log below); he approved the clone and this one change on 2026-12-21, and the stage does not need the title. |
| Size | L |
| Branch | `perf/m6-6-test-game-performance` |
| Design documents | Writes `docs/design/performance-l6.md` (the findings note) and `docs/design/file-lookup-cache.md`. Updates `docs/design/input.md` and `docs/design/compat-db.md` for the layout field. |

**Goal.** Bring the D6 title to the phase 2 gate on the iPhone 17 Pro: a median of at least 55 fps and a 1% low of at least 45 fps over 10 minutes, without a memory kill (C-0012 section 3). Measure first, change what the measurements point to, and record each change with its before and after numbers.

**Scope.**

In:

- Glue first. Check that the launch flow of M6.5 uses the input of M6.1, the audio session of M6.2, and the launch check and HUD data of M6.3. Connect whatever is still missing, so the title can be played and measured.
- The controller or touch layout field, which C-0008 section 2 adds together with the design document for on-screen controls. M6.1's `docs/design/input.md` defines it. This stage adds it to the schema as an optional field (C-0008 section 5), reads it in the loader of M6.4 and hands it to the overlay of M6.1 (S6.6.6).
- Measurement. Claude writes the measurement steps, and recelilious runs them on the iPhone and shares the export (C-0012 section 2). Each run lasts 10 minutes and is summarized with the HUD and `tools/SessionMetrics.cs`. With a Mac (D1), Instruments' Time Profiler and Metal System Trace (avalonia_ui_layer.md section 4) show where the time goes.
- Translator options within the allow-list (C-0008 section 2). The research points to the memory-ordering (TSO) settings as the main lever. For hosts with LRCPC and LRCPC2, FEX 2404 recommends TSO on, with its vector and memcpy TSO options off (x86_to_arm_translation.md KQ2). The research only infers from the M-series that the A19 Pro has LRCPC2, so the stage reads the device's CPU features, for example from the `hw.optional.arm` values that M1 dumps show, and records them in the findings note; whether iOS exposes them the same way is to be confirmed in this stage. The exact option names, and how the session passes them to FEX, are to be confirmed in this stage. Each new allow-list entry is a schema change under C-0008 section 5. S6.6.2 settled the names and the route, with no fork change; the device's CPU features are still to be read (session log of 2026-12-17).
- Translation stalls. The research reports that FEX added an on-disk code cache (x86_to_arm_translation.md KQ6). Whether it can work within the JIT pool rules of C-0006 is evaluated, not promised. Its files would go to `Library/Caches/Paneport/`. If C-0004 section 4 does not cover them, the change goes through the contract process. The cache's files are not keyed by the translator options (the fork's `ConfigId` is fixed at 0), so turning it on together with per-title options needs a fork change (session log of 2026-12-17).
- Graphics settings from the entry (C-0008 section 2), the levers a hot device needs:
  - `renderScale`, through the virtual monitor size that the display driver reports;
  - `frameRateCap`, through the present pacing.
  Where each one is implemented is to be confirmed in this stage. S6.6.3 built both in the app and the session's environment, with no fork change. `frameRateCap` is DXMT's `d3d11.preferredMaxFrameRate`, so it covers the Direct3D 10 and 11 titles that run on DXMT; a title that draws with another API needs its own pacing, or the limit is stated for it (session log of 2026-12-17).
- The shader cache, if M5.2 has not set it up already. DXMT's cache goes to `Library/Caches/Paneport/` (C-0004 section 4). The host sets it through the cache variables the research names (`DXMT_SHADER_CACHE` and `DXMT_SHADER_CACHE_PATH`, graphics_directx_to_metal.md KQ3), not through the title's environment allow-list. The values these variables take are to be confirmed in this stage.
- A case-insensitive file lookup cache in the Wine fork. iOS uses case-sensitive APFS, and Wine scans a whole directory when an exact name is not found (precedents_and_ux_layer.md KQ5). The cache maps case-folded names to real names per directory, and is invalidated when the directory changes.
- Thread quality of service for guest, translator, wineserver and render threads, so that the game's busiest threads can use the performance cores. The A19 Pro has two performance and four efficiency cores (roadmap). The calls are to be confirmed in this stage. S6.6.4 built the host's part: a class for the wineserver thread and one class for all guest threads. The host cannot tell the guest, translator and render threads apart (session log of 2026-12-17). The fork part gives a guest thread the class that its Windows priority asks for, and with it DXMT's render threads, which make themselves time critical, the highest one; the translator runs on the guest threads (session log of 2026-12-22).
- Thermal behavior. The thermal state is recorded over the 10 minutes. The research reports the serious state within about 10 minutes of heavy CPU work on a 17 Pro (ios_platform_constraints.md section 8). If heat limits the run, the entry sets a frame-rate cap or a lower render scale. A dynamic thermal response is designed only if static settings are not enough.
- The shell's cost during play: the overlay static or animated (avalonia_ui_layer.md section 4, E2), and the shell's share of the footprint against the target of 150 MB or less ([memory.md](../memory.md) section 7).
- The title's entry, `compat/titles/local-<slug>.json`, with:
  - `schemaVersion` 1, the `id` with the slug and the `exeSha256` of the main program, `name`, `executable` and `architecture` `x86_64`;
  - the settings found;
  - `ceg` set by hand to `no`, with the reason in the findings note (see the `ceg` question in M6.5). The other `drm` members come from the classification on the device, as M6.4's precedence allows;
  - `memoryEstimateMiB`, measured as C-0008 section 2 defines it;
  - `jitPoolMiB` if the default does not suit;
  - `graphicsApi` `d3d11` and `rating` `untested`.
  The test report is added in L6 and names the L6 evidence record. Every value comes from our own tests (C-0008 section 5).

Out:

- Changes that only help other titles.
- MetalFX upscaling, spatial or temporal, and frame interpolation. The roadmap places them in phase 4, and M8.4 adds spatial upscaling. Until then the test title's entry leaves `metalFx` at `off`.
- Contributions upstream. FEX changes stay in our fork (C-0003 section 10).

**Read first.**

- C-0008 sections 1, 2, 4 and 5; C-0005 section 2; C-0006 sections 3 and 4; C-0004 section 4; C-0010 section 4; C-0003 section 10; C-0011 section 1; C-0012 sections 2, 3 and 4.
- x86_to_arm_translation.md KQ2 and KQ6; graphics_directx_to_metal.md KQ3, KQ7, KQ8 and KQ9; precedents_and_ux_layer.md KQ5; ios_platform_constraints.md section 8; avalonia_ui_layer.md sections 3.1 and 4; roadmap-2026-10.md, its section on performance and game range.
- `docs/design/input.md`, `docs/design/audio.md`, `docs/design/memory.md`, `docs/design/compat-db.md` and `docs/design/session-flow.md`.

**Deliverables.**

- `external/Paneport-wine`, `external/Paneport-FEX` and `external/Paneport-dxmt`: the changes, on each fork's `paneport/<stage ID>` branch. This repository moves the submodule pointers.
- `src/native/host/`, `src/Paneport.Core/`, `src/Paneport.UI/` and `src/Paneport.iOS/`: the glue, the settings and the layout field. `tests/Paneport.Core.Tests/` and `tests/Paneport.UI.Tests/`: the layout field tests.
- `compat/schema/title.schema.json` (allow-list entries and the layout field) and `compat/titles/local-<slug>.json`.
- `tests/runtime/`: the lookup cache cases and benchmark, the translator option runs, and the graphics settings cases.
- `docs/design/performance-l6.md` and `docs/design/file-lookup-cache.md`, with rows in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S6.6.1 | Case-insensitive file lookup cache. | `external/Paneport-wine` | Harness on a case-sensitive volume, since the default macOS volume is case-insensitive (precedents_and_ux_layer.md KQ5); the harness makes one with `hdiutil` for a case with `case_sensitive_volume` (built ahead of the fork, session log of 2026-12-19). Lookups with and without the cache give the same result for existing, missing, created, renamed and deleted names. 10,000 lookups of names whose case differs from the files', in a folder of 10,000 files, run at least 10 times faster with a warm cache than without it. The fork-free part is built ahead, as recelilious answered on 2026-12-17: `file_lookup.exe`, the cases `file_lookup` (correctness, passes without the cache) and `file_lookup_bench` (the baseline, which does not judge speed) and [file-lookup-cache.md](../file-lookup-cache.md), a proposal. The cache, built on the fork's branch `paneport/S6.6.1` (session log of 2026-12-21), the cases `file_lookup_uncached` and `file_lookup_bench_uncached` and the comparison of the two benchmark runs in `eng/mac/run-harness.sh` are built; the stage is Done when the `runtime` job shows the four cases passing and the comparison at 10 times or more. It did with 10,000 files, 130.2 and 140.6 times (run 50768474410 of 2026-12-21); since then the job's cases make 4,000 files, and [file-lookup-cache.md](../file-lookup-cache.md) section 5 has the command that repeats the check with 10,000. |
| S6.6.2 | Per-title translator options. | `compat/schema/`, `src/Paneport.Core/` (no fork change was needed) | xUnit: keys outside the allow-list are rejected. Harness: the checksum benchmark (plan section 7.2) prints the right checksum under every allowed option set, and its run times are recorded. |
| S6.6.3 | Graphics settings from the entry: render scale and frame-rate cap. | `src/Paneport.Core/`, `src/Paneport.iOS/` (no fork change was needed) | Harness: the triangle program on the monitor that `renderScale` 0.5 makes renders its picture correctly, and the presented image still fills the layer (pixel checks at fixed points). The harness's layer sizes its drawable from the case's display, so it cannot show the size of the program's back buffer or the stretch; both are device checks. The cap's effect on the times of the presents is not a harness check: the first run's layer let the presents come faster than the cap, so the harness reports the interval, fails only a mean of more than twice the cap's, which a layer that ignores the cap cannot cause, and the effect is a device check. The case reader holds a case's `frame_rate_cap` to the cap in its `DXMT_CONFIG`. |
| S6.6.4 | Thread quality of service. | `src/native/host/`, Wine fork (`server/thread.c`, `dlls/ntdll/unix/paneport.c`) | CTest of the table from thread role to class, and of how a class and a Mach policy combine. Harness: the host's log lists the class given to each thread role during a test program run, and the harness checks the list; the case `thread_priorities` checks the class that follows each Windows priority. The host knows two roles, the wineserver and the guest. |
| S6.6.5 | Test title's compatibility entry. | `compat/titles/` | The M6.4 test loads it with every rule check, and the personal-data check passes. Review checks that every value has a measurement or a reason in the findings note. |
| S6.6.6 | On-screen layout field: the optional field that `docs/design/input.md` defines, in the schema, the typed model and the overlay. | `compat/schema/`, `src/Paneport.Core/`, `src/Paneport.UI/` | xUnit: an entry without the field gets the default layout, an entry with a valid value loads it, and an invalid value is rejected with the expected reason. A headless UI test shows the overlay with the layout that a fixture entry names. |

**Verification.**

- `runtime` job: S6.6.1 to S6.6.4 pass as their checks state.
- `dotnet` job: the tests of S6.6.2 and S6.6.6 pass, together with the rest of `eng/ci.slnf`.
- `native`, `ios` and `checks` jobs pass.
- Scripts this stage creates: the lookup cache cases and benchmark, the translator option runs, the graphics settings cases and the layout field tests.
- Device check (recelilious, required): a baseline run before the changes and a final run after them, 10 minutes each, summarized with `tools/SessionMetrics.cs`. Pass for the final run: a median of at least 55 fps, a 1% low of at least 45 fps, a peak footprint below the limit, and the app alive at the end. The before and after table goes into the pull request and is carried into the L6 evidence record.

**Done when.** The automated checks pass, and the final device run meets the gate's numbers. `docs/design/performance-l6.md` lists each change with its before and after numbers, and the entry is reviewed. If the levers above do not reach the numbers, the pull request says so with the measurements, and recelilious decides: another D6 title, a new stage for more work, or L6 to record a Fail.

**Risks and fallbacks.**

- The CPU side, translation and JIT, is more likely to limit performance than graphics (roadmap; graphics_directx_to_metal.md KQ9).
- The research reports that TSO stores to write-combined GPU memory are very slow on some hosts, with unified-memory systems faring better (x86_to_arm_translation.md KQ2). The profiling watches for it.
- The phone may throttle within 10 minutes (ios_platform_constraints.md section 8). A 60 fps cap and a lower render scale reduce heat.
- Shader compilation in a first session lowers the 1% low. The findings note and the evidence record whether the cache was warm.
- If a setting helps only on a cool device, or only right after a fresh launch, the findings note says so.

**Hands over to.** L6 (the settings for the acceptance run, and the before and after numbers), L7 (direct launches of Steam titles use the same settings path), L8 (for M8.4: the method, the tools, the lookup cache, the render scale and frame-rate cap, and the translator options), and the Direct3D 9 and Direct3D 12 decision expected after L6 (plan section 8, D11).

**Notes from earlier stages.**

- M4.1 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-11): fork branches, pointer moves and the fast-forward of `paneport/integration` after a merge are in `docs/design/forks.md` section 4.2. The `CLAUDE.md` and `AGENTS.md` of the FEX fork and the `AGENTS.md` of the DXMT fork are their upstreams' contribution policy, which this stage's work in the forks leaves untouched (forks.md section 4.3).
- M4.5 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-25): recelilious gave this stage two follow-ups of #38 on 2026-11-25. Native ARM64EC code that is given the fixed address of the shared user data, `0x7ffe0000`, such as a CRT function called with a pointer into the page, still faults, because FEX redirects only guest instructions to the page where Wine places it (`runtime-macos-harness.md` section 3.1); this stage handles it only if its game needs it. A check that tells a load that FEX redirects as it translates it from one that its fault path emulates, such as a FEX statistic of emulated loads that the harness expects to stay 0 for the thunk calls, is part of this stage's performance work: both paths give the same values, and only the emulated one costs an exception per read.
- M6.4 ([M6.4 brief](#m64-compatibility-database-core), session log of 2026-11-10): the test title's reviewed `drm`, with `ceg` set to `no` by hand, counts only while the device runs a build that the entry lists (C-0008 1.1 section 1). The entry's `exeSha256` (S6.6.5) therefore lists the hash of the copy on the device, as M6.5's import computes it; otherwise the merge gives `UnreviewedBuild`, and the title is refused once classified (`compat-db.md` section 4).
- M8.3 ([L8 brief](L8-dock-alpha.md#m83-compatibility-checks-and-reports), session log of 2026-11-23): the `checks` job runs `tools/CheckCompat.cs` on `compat/titles/`. The test title's entry is named after its id, and each report names an evidence record that the same change adds or that is merged already. While every report names a commit hash, the computed `rating` is `untested`, so the entry states `untested` or no `rating` (`compat-db.md` sections 2.2 and 8.1).
- M6.3 ([M6.3 brief](#m63-memory-governor-and-file-backed-tier), session log of 2026-12-04): measure the session's start-up cost on the device and replace `LaunchMemoryCheck.SessionStartBytes` (512 MiB, not yet measured); tune the margin, the pressure thresholds and the formula of the physical memory size. An export of a measurement reads the governor's timeline with `NativeHost.GetMemoryTimeline`, which Paneport.Core does not offer yet (`docs/design/memory.md` sections 3, 6 and 7).
- M6.5 ([M6.5 brief](#m65-game-import-and-session-flow), session log of 2026-12-04): the runtime reports the presents of a swapchain since bridge version 5 (session log of 2026-12-05), so a game that draws with GDI alone still shows no frame rate in the HUD and the measurements. The 10-minute measurement, the export and `tools/SessionMetrics.cs` are in `docs/design/session-flow.md` sections 6 to 9; the memory samples of the record come from `MemoryWatch`, not from the governor's timeline.
- M6.1 ([M6.1 brief](#m61-input-stack), session log of 2026-12-13): the layout field is `touchLayout`, a string with `standard` as the only value and the default (`docs/design/input.md` section 10). `PadLayout.Find` already falls back to it for an unknown name, and `OnScreenGamepad.Layout` takes the layout. Gamepads reach programs through XInput only, so a test title that reads controllers through DirectInput or RawInput sees none; section 5 of that document names the two follow-ups, and this stage decides whether the title needs the one in `dinput`. A game's session loads Wine's XInput even where the game brings Microsoft's (section 5), which is read from the source and not yet seen with such a game. Touches in the direct mode make no raw input, so a title that reads raw input needs the trackpad mode (section 6).
- M7.1 ([L7 brief](L7-steam-library.md#m71-sign-in-library-and-downloads), design of 2026-12-13): the launch check `LaunchMemoryCheck` looks at memory only. A download leaves at least 2 GiB free, but nothing tells the player later that the volume has become too full for the file-backed tier, which refuses a commit that would leave less than 1 GiB (`docs/design/memory.md` section 9). Whether a launch checks this, and what it says, is for this stage to decide, together with M8.4.

**Session log.**

- **2026-12-17 (UTC), branch `perf/m6-6-part-1`, based on `main` at `af0df905`: M6.6 part 1, the pieces that need neither the test game nor a fork ([#134](https://github.com/recelilious/Paneport/pull/134)).**
  - **Plan edit.** [development-plan.md](../development-plan.md) lists D6 among the dependencies of M6.6, in the stage's row and in the decision's, and D6 is open. recelilious agreed on 2026-12-17 at about 11:43 UTC to build the parts that do not need the game first. Only S6.6.5 and the device measurements need the title. S6.6.1 changes the Wine fork, and a fork clone needs recelilious's approval ([forks.md](../forks.md) section 4.2), so it waits for that and not for the title. S6.6.2, S6.6.3 and the host part of S6.6.4 need no fork, as the fork asks below read, and recelilious decides each fork clone and each fork change. (Corrected on 2026-12-17 after the review of [#134](https://github.com/recelilious/Paneport/pull/134): the entry first said that S6.6.1 to S6.6.4 all change a fork.) The two rows of the plan are unchanged, and D6 still gates the stage's Done.
  - **Done.**
    - S6.6.6, the layout field. `touchLayout` is an optional string in `title.schema.json`, in `TitleEntry` and in the loader. The schema and the loader check its form, which is a slug's (lowercase ASCII letters and digits joined by single hyphens, at most 64 characters), so a name of another form is rejected as `InvalidValue` at `$.touchLayout` and a value that is no string as `Type`. `standard` is the only layout and the default. The merge takes the device entry's name, then the bundled entry's, then `standard`; `GameSessionConfig.TouchLayout` carries it to `GameOverlayViewModel.Layout`, and `GameOverlayView` gives that to `OnScreenGamepad.Layout`. The form is all that the loader checks because [input.md](../input.md) section 10 says that an older app reads a newer entry: a name of the right form that this build does not ship shows `standard` and writes one warning, which does not hold the name. A strict `enum` in the schema is the alternative, and it would contradict that sentence. `EveryFileInCompatTitlesLoads` holds each reviewed entry of `compat/titles/` to the list of layouts that the app ships, so the fallback cannot hide a typo there. No layout name or look beyond `standard` is added, and the app offers no choice; those are recelilious's. `input.md` section 10 and `compat-db.md` sections 2, 4, 6 and 8 describe it, and `session-flow.md` section 4 has the row.
    - The check of the glue. M6.1's `GameInputRouter` with the capture, M6.2's audio session (started before the host's session and stopped after it), M6.3's launch memory check, `MemoryWatch` and the readings of the HUD through `SessionMonitor` are connected in `CompositionRoot.ComposeGames` and `GameAdapters.cs`, and the shader cache folder reaches the host. No gap there was small enough to fix, so no file of the iOS head changed. Two rows and one open item of `session-flow.md` that still said M6.1 and M6.2 were not connected are corrected. Four gaps are larger and are listed here for the stages that own them: `GameSessionConfig.Graphics` is built but nothing reads it and the host takes no graphics member (S6.6.3; a new member of `pp_session_config_t` would be a C-0005 change); the translator options have no carrier in the configuration (S6.6.2); `BlockedExecutables` is carried and not used (M8.1); and no code sets a thread's quality of service (S6.6.4).
  - **Not built.** `NativeHost.GetMemoryTimeline`. The scope of this stage does not list it. The note under M6.3 says that an export of a measurement reads the governor's timeline, but the session record's memory samples come from `MemoryWatch` (the note under M6.5), `memory.md` says that the stage which exports a measurement adds it, and nothing reads the timeline today. It would touch `IRuntimeHost`, `INativeHost`, `NativeRuntimeHost`, three fakes and the iOS `InteropNativeHost`, which only CI compiles, for no reader. It stays for the stage that exports the timeline.
  - **Fork asks.** What each of S6.6.1 to S6.6.4 would need from the forks, read from the forks' `paneport/integration` sources with `gh api`, in memory. Nothing was cloned, built or run, so each item is a reading and not a result. Only S6.6.1 must change a fork; S6.6.2, S6.6.3 and the host part of S6.6.4 need none, and recelilious decides each fork clone and each fork change.
    - S6.6.1: the Wine fork, branch `paneport/S6.6.1`, `dlls/ntdll/unix/file.c` (`find_file_in_dir` and `lookup_unix_name`) and perhaps one new source file, 250 to 500 lines by estimate. It needs a depth-1 clone of the Wine fork, a download that recelilious approves first. Invalidation is the hard part, because the server makes the creates, renames and deletes that change a directory. How the harness makes a case-sensitive volume is open. The Win32 check, the benchmark, the case and `file-lookup-cache.md` need no clone.
    - S6.6.2: no fork part. FEX reads `FEX_<OPTION>` variables from the process environment, and the session's environment block carries them to it: the cases `seh_multiblock_off` and `pool_evict` already set `FEX_MULTIBLOCK` and `FEX_MAXCODEBUFFERSIZE` that way. The stage is the schema's `translator` allow-list, `CompatLists.TranslatorKeys`, `GameSessionConfig.Create` and one `checksum` case per option set, 100 to 200 lines. Wine's `get_core_id_regs_arm64` is a stub on Apple hosts, so FEX on the phone probably sees no LRCPC or LSE, which the research's TSO advice assumes. That is for a device run to settle. (It is no stub since the entry of 2026-12-23 below.)
    - S6.6.3: no change in DXMT. The cap is `DXMT_CONFIG=d3d11.preferredMaxFrameRate=<N>` in the session's environment. It covers the Direct3D 10 and 11 titles, which run on DXMT; a title that draws with another API needs its own pacing, or the limit is stated for it. The render scale is probably `ContentScaleFactor` times `renderScale` as the scale that `GameDisplay` already passes, 40 to 80 lines here. The fallback is a size ratio in `dlls/wineios.drv/display.c` of the Wine fork (branch `paneport/S6.6.3`, 30 to 80 lines, with the clone).
    - S6.6.4: the host can set the class of the wineserver thread, which `bridge_start_thread` names, and one class for all guest threads, inside `bridge_mark_thread`, which runs on each guest thread. That is 100 to 200 lines in `src/native/host/` and a CTest, which only CI builds, since the host is for Apple systems only. It cannot give the guest, translator and render threads classes of their own. Wine's `paneport_init_thread` (`dlls/ntdll/unix/paneport.c`) marks every thread `PP_THREAD_MARK_GUEST`, nothing sends `PP_THREAD_MARK_TRANSLATOR`, and the threads of FEX and DXMT are ordinary Wine threads, so separate classes need a role mark or a thread name from a fork (branch `paneport/S6.6.4`, 0 to 30 lines by the first estimate, which a clone would check). (Corrected on 2026-12-17 after the review of [#134](https://github.com/recelilious/Paneport/pull/134): the entry first said that the host could set the class of every role.)
    - So S6.6.2, the app side of S6.6.3 and the host side of S6.6.4 could follow as a second part with no clone and no title, if recelilious agrees.
  - **Verification.** On Windows: the Core and UI test projects build with no warning, and all of their tests pass, 2,996 and 355, apart from the two that skip where the test cannot create links. `tools/CheckCompat.cs` passes its self-test, whose new case has the schema refuse a layout name of another form, and passes on `compat/titles/`. `dotnet format` of the four projects and of `tools`, and the personal-data scan, pass. The rest of `eng/ci.slnf` (the Desktop, Interop and Steam projects and the trim test) is not restored on this workstation, so the `dotnet` job runs it; the `ios` job, the REUSE check and the link check run only in CI. Not yet verified on device.
  - **The tests cannot yet tell the hand-off from the default.** With `standard` the only layout, every name finds the same layout, so no test can show that the entry's layout reached the gamepad rather than the default. The headless tests expect `PadLayout.Find(name)`, so they hold as they are once a second layout exists, which is recelilious's call.
  - **Statuses.** S6.6.6 is Done with this merge, and M6.6 is In progress. S6.6.1 to S6.6.5 stay Planned.
  - **Left.**
    - S6.6.1, with its fork clone, once recelilious approves the clone.
    - S6.6.2, S6.6.3 and S6.6.4 without a fork first, and a fork part only where the readings above turn out wrong.
    - S6.6.5 and every measurement on the device, which need D6.
    - The larger gaps of the glue check, and `GetMemoryTimeline` (above).
    - C-0008 section 2 still ends on the sentence that a controller or touch layout field is added together with the design document for on-screen controls. This part did that, and recelilious may tidy the sentence in a contract change; it is left as it is here.
- **2026-12-17 (UTC), branch `perf/m6-6-part-2`, based on `main` at `70e3bfcf`: M6.6 part 2, the translator options, the graphics settings of the entry and the host's thread classes, with no fork change ([#138](https://github.com/recelilious/Paneport/pull/138)).**
  - **Plan edit.** None. recelilious's agreement of 2026-12-17 to build the parts that need neither the game nor a fork covers this part. The review of [#134](https://github.com/recelilious/Paneport/pull/134) left four lows, which this part fixes:
    - F1: S6.6.4's host route covers the wineserver thread and one class for all guest threads, not four roles. The fork asks above now say that separate classes need a role mark or a thread name from a fork.
    - F2: S6.6.1 is the only stage that changes a fork. The plan-edit bullet, the fork asks and the Decisions-needed cell now say that S6.6.2, S6.6.3 and the host part of S6.6.4 need none, and that recelilious decides each fork clone and each fork change.
    - F3: the frame rate cap is DXMT's, so it covers the Direct3D 10 and 11 titles that run on DXMT. The scope, the fork asks and [graphics-dxmt.md](../graphics-dxmt.md) section 5 say that a title that draws with another API needs its own pacing, or a stated limit.
    - F4: the comment above `ShowLayout` in `GameOverlayViewModel.cs` now says that the controller sets its `Config` in `StartAsync`, just before the Starting phase, so the first phase that the overlay shows has the entry's layout and a phase before it may read an older one.
  - **Done.**
    - S6.6.2, the translator options. The `translator` allow-list holds `TSOEnabled`, `VectorTSOEnabled` and `MemcpySetTSOEnabled`, FEX's three memory-ordering switches, each `"0"` or `"1"`. `TranslatorOptions` (`src/Paneport.Core/Compat/`) is the one table of key, variable and values. The schema, `CompatLists.TranslatorKeys` and `TitleEntryRules` follow it, and `TitleSchemaTests.TranslatorOptionsMatchTheTable` holds the schema to it. A key outside the table is `NotAllowed` at `$.translator.<key>`, and the case of the key counts; a value outside the option's list is `InvalidValue`. `GameSessionConfig.Create` makes one variable for each option, `FEX_` and the key in capitals, after the entry's `environment`, so an option wins over an environment variable of its name. It refuses a key or a value that the table does not hold, so that a device layer from a newer build cannot put an unknown variable into the process. The route is the one that the cases `seh_multiblock_off` and `pool_evict` already use: the configuration's environment, `build_environment` in `session.c` (which drops only the two `DXMT_SHADER_CACHE` variables and sets them itself), the fork's `apply_environment`, the process's environment block and FEX. The schema allows `"0"` and `"1"` only because FEX reads each of these with `strtoull(value, nullptr, 0)`: `"true"` reads as 0, which for `TSOEnabled` would switch TSO off, the change that FEX's own description calls highly likely to break a multithreaded program.
    - Left out of the allow-list on purpose: `HalfBarrierTSOEnabled`, which the research does not name; `Multiblock`, `MaxInst`, `SMCChecks` and `X87ReducedPrecision`, which are debugging and compatibility switches and not levers that the research names; `HostFeatures`, which can fault; and `MaxCodeBufferSize`, which the pool rules of C-0006 own. Each can be added later as a schema change under C-0008 section 5. Two findings for the stages that follow. FEX's on-disk code cache is not keyed by the option set (the fork fixes its `ConfigId` at 0), so a stage that turns the cache on together with per-title options needs a fork change. Wine's `get_core_id_regs_arm64` is a stub on Apple hosts, so FEX on the phone probably sees no LRCPC or LSE, and which set suits the A19 Pro is for the device run. (It is no stub since the entry of 2026-12-23 below.)
    - S6.6.3, the graphics settings of the entry, in the app and the session's environment. `GameSessionConfig.Create` takes the screen's refresh rate and puts `DXMT_CONFIG=d3d11.preferredMaxFrameRate=<N>` into the environment when the entry's `frameRateCap` divides it (`GameGraphics.CapDivides`: the cap is at least 1, no larger than the rate, and divides the rate in whole hertz). DXMT's swapchain turns the cap into the least time between two presents, so a cap that does not divide the rate would show frames for uneven numbers of refreshes. A cap that does not divide the rate, or that cannot be checked because the rate is 0 or not a number, is left out of `Graphics` and of the environment, and `GameSessionController` logs one warning, "The title's frame rate cap does not divide the screen's refresh rate, so it is not applied." The rate is `MaximumFramesPerSecond` of the screen that the game view is on (`GameDisplay.RefreshRateOf`). The render scale reaches the host as the display's scale: `GameGraphics.HostScale` is the screen's scale times `renderScale`, within the host's 0.5 to 8, and `GameDisplay.Size` gives it with the view's size in points. The driver then reports a monitor of the points times that scale, Windows programs see only its pixels at 96 DPI, and the layer stretches the smaller picture over the view. Touches are positions across the view, so the scale does not change their mapping. The controller shows the screen with the graphics (`ShowAsync(GameGraphics)`) before it starts the session. `metalFx` is carried and nothing reads it (M8.4).
    - S6.6.4, the host's thread classes ([native-host.md](../native-host.md) section 13). The thread that `bridge_start_thread` makes, which is the wineserver's, gets the class user-interactive in `run_session_thread`, before its body runs. Every thread that calls `bridge_mark_thread` gets user-initiated, once the signal dispatcher has accepted the mark. `thread_qos.c` holds the table and logs one line at INFO for each role, "The thread class of the wineserver is user-interactive." and "The thread class of the guest threads is user-initiated.", and a warning when the system refuses a class, which fails nothing. `platform_darwin.c` calls `pthread_set_qos_class_self_np` behind `pp_platform_set_thread_qos`, so the tests can run against a stand-in. The wineserver answers every call of every guest thread, so it never ranks below one. The guest class lets the thread that draws use the performance cores, and the host cannot tell that thread from a worker, so the highest class is not given to all of them. Both classes are first values, to be measured on a device. The reaper thread that the design of M8.1 starts through `start_thread` would get the wineserver's class; it is idle almost always, and a stage that makes it do more work gives it a role of its own.
    - The harness. Four new `checksum` cases hold the translator options to the program's checksum: `checksum_tso_off` (`FEX_TSOENABLED=0`), `checksum_vector_tso`, `checksum_memcpy_tso` and `checksum_tso_all` (all three on). With the existing `checksum` they cover five of the eight combinations: the default, each switch at its other value, and all three TSO switches on. Their PASS lines record the run times that the findings note will want; nobody has compared them yet. `d3d11_triangle_half` is the triangle on the monitor that a render scale of 0.5 makes: 874 by 402 points at scale 3 times 0.5 is 1,311 by 603 pixels, which the case gives as that size at scale 1 because a case takes a whole number for its scale. `d3d11_triangle_cap` is the triangle with `DXMT_CONFIG=d3d11.preferredMaxFrameRate=30` at 120 Hz. A new case member, `frame_rate_cap` (`tests/runtime/harness/case_file.c`), makes the child read the host's times of the presents and report the mean interval after the first 10 presents next to the cap's interval. It first failed the case when the interval was under 75% of the cap's, and the first CI run showed that the runner's layer does not honor the cap, so it reports and does not fail on the interval. Both triangle cases run from the app's shape of the runtime, as `d3d11_triangle` does. The child of every program case now also checks that the host logged the two class lines. `PerformanceCaseTests` holds each of these cases to what `GameSessionConfig.Create` gives for the entry that it stands for.
  - **Choices that are open to review.**
    - The allow-list: three options, each `"0"` or `"1"`, and the left-out ones above.
    - The cap's divisor rule: a cap that does not divide the refresh rate is dropped with a warning and not rounded to the nearest divisor, so the entry's number never turns into another. The alternatives are to pass it anyway or to pick a divisor.
    - The render scale: it is the screen's scale times `renderScale`, within the host's 0.5 to 8, so a scale that would go below 0.5 stops there.
    - The classes: user-interactive for the wineserver and user-initiated for all guest threads.
    - The harness's cap report: 10 presents skipped and at least 40 presents, with no failure on the interval.
  - **The `touchLayout` check.** The coordinating session confirmed after the review of #134 that the loader's check of `touchLayout` stays form-only, for the reason that the entry above gives (an older app reads a newer entry). This part changes nothing there.
  - **Not built.**
    - S6.6.1, and every other fork change: no fork clone is approved.
    - Separate render and translator classes: they need a role mark from a fork.
    - The code cache and any other translator option, each a stage of its own.
    - A cap for a title that does not draw with Direct3D 10 or 11, and MetalFX.
    - S6.6.5 and every measurement on a device, which need D6.
  - **Verification.** On Windows: the Core and UI test projects build with no warning, and all of their tests pass, 3,053 and 355 (part 1's baseline was 2,996 and 355), apart from the two that skip where the test cannot create links. `tools/CheckCompat.cs` passes its self-test, 716 cases, whose new case has the schema refuse a translator value that the option's list does not hold, and passes on `compat/titles/`. `dotnet format` of the projects that changed and of `tools`, and the personal-data scan, pass. In WSL, with clang 22: `thread_qos.c` and `test_thread_qos.c` build with `-Wall -Wextra -Wpedantic -Werror` against a Linux stand-in for the Apple calls, and its four cases pass; `platform_darwin.c` and the harness's `single_child.c` compile with `-fsyntax-only` against shims for the Apple headers; the case reader's unit test, 25 cases with the new `frame_rate_cap`, runs and passes under Linux; clang-format is clean on every file of C that this part changed, and clang-tidy on the new files and the case reader.
  - **Not verified.** Nothing ran on a device or on macOS. `session.c`, `fake_wine_fork.c` and `test_session.c` need the fork's headers, which stay off this workstation, so only CI compiles them. The `native`, `runtime` and `ios` jobs run everything else that is new: `test_thread_qos` and `threads_get_their_classes`, the six new harness cases and the child's checks, and the iOS head's changes. The cap's effect on the pace of a game has not been seen anywhere, since the runner's layer did not honor it and the harness only reports the interval. Device findings still open: how a class combines with the Mach thread policies of the Wine server, whether the classes change the frame times, how the cap paces a game on the phone, how the stretched picture looks and what the render scale saves in frame time and heat, and which TSO set suits the A19 Pro.
  - **After the review of #138.** The review found no high or medium finding, and these lows are fixed in the same PR. The wineserver half of `threads_get_their_classes` could pass without the host's doing, because a thread starts with the class of the thread that makes it, so the test now lowers the main thread's class before it starts the session and puts it back once it has read the two classes. A role's log line that the log refused was never said again, so `pp_thread_qos_apply` now gives the line back and the next thread of the role says it, with a new case of `test_thread_qos` that fails on the old code. Relative priority 0 is the highest within a class and not the middle one, in `platform.h` and in [native-host.md](../native-host.md) section 13. The checksum cases show only that the program computes the same checksum with the variables set, because FEX ignores a `FEX_` name that it does not know, and the half-size case shows only that the program renders correctly on the smaller monitor, because the harness's layer sizes its drawable from the case's display and not from the program, so the size of the back buffer is a device check. `refreshRate` has no default in `GameSessionConfig.Create` and `DirectLaunchRequest.Create`, so that a caller cannot leave it out and drop every cap without saying so, and the controller has a test for the cap of a Steam title. The comment of `MinHostScale` cites `display.c` and [display-driver.md](../display-driver.md) section 3, and not C-0005. The three option sets that no case covers are named under Left.
  - **The first CI run of #138.** It found two things, and both are fixed in the same PR. clang-tidy (`misc-use-internal-linkage`) wanted `fake_fork_server_qos` and `fake_fork_guest_qos` declared in `fake_wine_fork_exports.h`, as the fake's other exports are. And `d3d11_triangle_cap` failed in both modes of the `runtime` job: DXMT logged `Found config env: d3d11.preferredMaxFrameRate=30`, so the variable had reached it, but the presents came every 13.64 ms in single mode and every 12.32 ms in pool mode, against the cap's 33.33 ms, and the program counted a median of 76.2 frames per second in single mode. The runner's layer does not pace the program at the cap, which the brief's check row and the earlier text had allowed for, so the cap's effect is a device check, and `frame_rate_cap` now makes the child report the mean interval next to the cap's and fail the case only when it cannot read the presents (section 5.7 of [runtime-macos-harness.md](../runtime-macos-harness.md)). Everything else passed in that run: the `checks` and `dotnet` jobs, `native`'s build, clang-format and both sanitizer runs, and the other 40 cases of single mode and 46 of pool mode, among them the four `checksum_*` cases, `d3d11_triangle_half` and the two class lines of every program case. The `ios` job was skipped because it needs `runtime`, which failed, so no run has compiled the iOS head's changes yet.
  - **Notes left.** In the M8.4 notes of the [L8 brief](L8-dock-alpha.md#m84-aaa-performance-and-launcher-service-titles): S8.4.1 to S8.4.3 overlap this part, which already carries the translator options, the cap and the render scale into the session.
  - **Statuses.** S6.6.2 and S6.6.3 are Done with this merge, S6.6.3 with the cap's effect left to a device check. S6.6.4 is In progress: its host part is built, and separate render and translator classes need a fork. M6.6 stays In progress, and S6.6.1 and S6.6.5 stay Planned.
  - **Left.**
    - S6.6.1, with its fork clone, once recelilious approves the clone.
    - Separate render and translator classes, if the first measurement shows a need, with a role mark from a fork that recelilious decides.
    - S6.6.5 and the measurements on the device, with the findings note, which need D6.
    - The three option sets that no case covers: TSO off with the vector switch on, with the memcpy switch on, and with both on. Each is one more case if the measurements show that a title needs it.
    - A harness check of the cap, if a layer that honors DXMT's least present duration can be made, for instance one in a window that the compositor paces; until then only a device shows the effect. A cheaper step is a check by the child that DXMT's log line `Found config env: d3d11.preferredMaxFrameRate=<cap>` came, which shows that the variable reached DXMT; the first run's log has it.
    - Three more lows of the review of #138. Nothing in the harness ties the case's `frame_rate_cap` to the cap in its `DXMT_CONFIG` value, though `PerformanceCaseTests` does; the case reader could require that the two are equal. `GameSessionConfig.Create` replaces a `DXMT_CONFIG` or `FEX_` variable of the same name that the title's own environment holds, where it could append to it with `;` or say that it is set. The text of the device check in `GameDisplay.cs` should name the display link's 80 to 120 Hz range and the 60 Hz fallback when the view has no window. (Part 3 below builds these: the tie, the append to a `DXMT_CONFIG`, no 60 Hz for the cap, and the text.)
    - `GetMemoryTimeline` and the larger gaps of part 1's glue check.
- **2026-12-17 (UTC), branch `perf/m6-6-part-3`, based on `main` at `bdd50c91`: M6.6 part 3, three lows that the review of #138 left, with no fork change ([#141](https://github.com/recelilious/Paneport/pull/141)).**
  - **Plan edit.** None. recelilious's agreement of 2026-12-17 to build the parts that need neither the game nor a fork covers this part. The coordinating session asked for three lows of the review of [#138](https://github.com/recelilious/Paneport/pull/138) (B-F5, B-F6 and the rest of A-N6) and for any other part of the brief that needs no game, no device and no fork change; it found none (below).
  - **Done.**
    - B-F5, the cap goes after a `DXMT_CONFIG` that the settings hold. `GameSessionConfig.Create` made the variable from the cap alone, so a `DXMT_CONFIG` in the settings' environment was lost. It now adds `d3d11.preferredMaxFrameRate=<N>` as the last entry of the value, after taking a trailing semicolon and white space off it, and the cap alone makes the value when the settings hold none or an empty one. DXMT splits the variable at `;` and keeps the last entry of a name (`Config::setOption` is `insert_or_assign` in `src/util/config/config.cpp` of the fork at its pinned commit, read with `gh api` in memory), so the cap wins over an entry of its name and the rest of the value is kept. A held value stays as it is when no cap applies. No entry can hold the variable today: the allow list is empty, and `TitleSchemaTests.TheSessionOwnsTheVariablesThatItSetsItself` keeps `DXMT_CONFIG` off every list. The append therefore guards a configuration that something other than this build's loader made, and a later change of the list. A translator option still replaces a `FEX_` variable of its name, and the app's own values still replace `LANG`, `LC_ALL` and `WINEDLLOVERRIDES`, as in #138. [session-flow.md](../session-flow.md) section 4 and [graphics-dxmt.md](../graphics-dxmt.md) section 5 say it.
    - B-F6, an unknown refresh rate is no longer 60. `GameDisplay.RefreshRateOf` answered 60 for a view in no window, so the cap was checked against a rate that nobody had read. It answers 0 now, which is what the callers already take for "not known" (`GameSessionConfig.Create`, `GameGraphics.CapDivides` and the gate page, which says "unknown"), and the game view's own loop treats a view in no window as one with nothing to pace ([game-view-and-overlay.md](../game-view-and-overlay.md) section 4, which now says how the app reads the rate). `GameGraphics.RateIsKnown` (finite and at least 1) is the one test of "known", and `CapDivides` uses it. `GameSessionController` reads the rate once and its warning says which case it is: "The screen's refresh rate is not known, so the title's frame rate cap is not applied." where the cap cannot be checked, and the old text where it does not divide the rate. The monitor that the game sees is the one place that needs a number whatever the view does, because the host takes a refresh rate from 1 to 1000: `GameDisplay.MonitorRefreshRate` reports 60 Hz for a view in no window and logs "The game view is in no window, so the monitor of the game is reported at 60 Hz.", so a record shows that the value was made up, and the cap never reads it. The game view is a subview of the root view controller's view, so it is in no window only early at start-up or late at the end. The text of the device check in `session-flow.md` now names the display link's 80 to 120 Hz range.
    - A-N6, the rest. The case reader (`tests/runtime/harness/case_file.c`) ties `frame_rate_cap` to the case's own `DXMT_CONFIG` in both directions. It reads the variable as DXMT does, as entries apart at `;`, with white space allowed around a key and its value and the last entry of a name winning. It refuses a case whose `frame_rate_cap` is not the whole number that the last `d3d11.preferredMaxFrameRate` gives, and a case whose variable sets that option and that has no member, so the interval that the child reports is always that of the cap that DXMT got. A value that is no whole number counts as a cap that no member can equal. A case without the option and without the member is as before. `PerformanceCaseTests` still holds the case to what `GameSessionConfig.Create` makes of the entry. The child, `report_frame_rate_cap` in `single_child.c`, now has an upper bound: it fails the case when the mean interval of the presents is more than twice the cap's, which a layer that ignores the cap cannot cause, since such a layer lets the program go faster and does not slow it below the cap. The first run's mean was 13.64 ms against a bound of 66.67 ms. The lower side is still a report, as in #138, and its line adds "faster than the cap asks" below 75% of the cap's interval, so that a reader of a log sees the verdict. [runtime-macos-harness.md](../runtime-macos-harness.md) section 5.7 and `tests/runtime/README.md` say it.
    - One comment of `thread_qos.c`, a nit of the review of #138: the log refuses a line when its queue is full and also while it is not running (`PP_E_BUSY` and `PP_E_NOT_INITIALIZED`), and the comment named only the first. A sentence of the [L8 brief](L8-dock-alpha.md) that said that `d3d11_triangle_cap` checks the cap's effect on the harness is corrected: the case reports the intervals, and the effect is a device check, as #138 left it.
  - **Other parts of the brief.** None is small enough to belong here. What is left of the scope needs the D6 title, a device or a fork change, or is a decision for another stage:
    - S6.6.1 waits for recelilious's approval of the Wine fork clone. Its Win32 check program, its benchmark, its case and `file-lookup-cache.md` need no clone and could be built ahead if recelilious wants them before the fork.
    - S6.6.5, every measurement, the findings note's numbers, the thermal record, the shell's cost during play and the device's CPU features need D6 or a device.
    - Two documents need no game, device or fork change and could be next parts of their own. The measurement steps that the brief says Claude writes: [session-flow.md](../session-flow.md) sections 6 to 9 hold the method, and the steps are best written together with the findings note once D6 names the title, whose settings and runs they list. And the evaluation of FEX's on-disk code cache against the pool rules of C-0006, a paper study from the fork's sources that is a stage's worth of reading.
    - The three option sets without a case are one case each, only if a measurement shows that a title needs them. `GetMemoryTimeline` has no reader (part 1). The free-space check of M7.1 is a product decision for this stage together with M8.4.
  - **Choices that are open to review.**
    - Append, not replace: the cap is the last entry, which DXMT's last-entry rule makes the winner. A value of the settings that ends inside a `[program]` section line would hide the cap, because DXMT reads the parts of a value in order with one section state; the allow list holds no such value, and a check for one is not built.
    - A translator option replaces a `FEX_` variable of its name and is not appended to it or reported. The review of #138 offered saying that a variable is replaced; with an empty allow list for the environment nothing can be replaced yet, so no line is written.
    - The unknown rate leaves the cap out with a warning of its own, and the monitor is reported at 60 Hz with a warning.
    - The upper bound is twice the cap's interval: a tighter bound would fail on a loaded runner, and a looser one would pass a program that stalls. The first run's 13.64 ms leaves a margin of nearly five.
    - A case that sets the cap in its `DXMT_CONFIG` must name it in `frame_rate_cap`, and the other way round, so the report always names the cap that DXMT got.
  - **Not built.**
    - An uncapped control, a second run of the triangle without the cap, to compare the means of two runs. The runner's layer does not pace the program at the cap, so both runs would show the same mean, and the control would cost one more case in each mode.
    - A check that DXMT's log line `Found config env: d3d11.preferredMaxFrameRate=<cap>` came, the cheaper step that #138 named. DXMT's logger writes through Wine's debug output and writes a file only when `DXMT_LOG_PATH` names a folder, so the check needs a variable of the case that sets the path, a folder in the prefix and a read of the file after the run. The first run of #138 shows the line in its log, and no check holds it.
  - **Verification.** On Windows: the Core and UI test projects build with no warning, and all of their tests pass, 3,071 and 355 (#138: 3,053 and 355), apart from the two that skip where the test cannot create links. The 18 new cases of the Core project hold the append (six values of the settings, an unchanged value when no cap applies), the test of a known rate (eight values) and the controller's warning for an unknown rate. `dotnet format` of the projects that changed and the personal-data scan pass. In WSL, with clang 22: the case reader's unit test, 26 cases with the new `frame_rate_cap_follows_dxmt_config`, builds with `-Wall -Wextra -Wpedantic -Werror` and passes under Linux, and that new case fails against the reader of `main`, which takes a case whose cap and `DXMT_CONFIG` differ; the reader takes all 47 case files of `tests/runtime/cases/`; `single_child.c` compiles with `-fsyntax-only` against the shims for the Apple headers; clang-format is clean on the five files of C that changed, clang-tidy is clean on `case_file.c` and `test_case_file.c`, and on `single_child.c` it finds only the five `readability-implicit-bool-conversion` ternaries that clang-tidy 22 raises on code that earlier parts wrote and CI's clang-tidy 23 passes.
  - **Not verified.** Nothing ran on a device or on macOS. `GameDisplay.cs` is compiled only by the `ios` job. The child's new failure on a slow interval runs only in the `runtime` job, and no run trips it, since the runner's layer never paces below the cap, so that path is read and not run. The text of the device check, whether the 60 Hz line appears at all, and whether the screen's rate is the one that frames come at, are device findings.
  - **Statuses.** S6.6.3 stays Done, and its row lists this pull request. S6.6.4 stays In progress. M6.6 stays In progress, and S6.6.1 and S6.6.5 stay Planned.
  - **Left.**
    - S6.6.1, with its fork clone, once recelilious approves the clone; its fork-free parts could be built ahead.
    - Separate render and translator classes, if the first measurement shows a need, with a role mark from a fork that recelilious decides.
    - S6.6.5 and the measurements on the device, with the findings note, which need D6; the measurement steps and the study of the code cache, which could be written before.
    - The three option sets that no case covers.
    - A harness check of the cap, if a layer that honors DXMT's least present duration can be made; and a check that DXMT's log line came (above).
    - `GetMemoryTimeline` and the larger gaps of part 1's glue check.

- **2026-12-19 (UTC), branch `feat/s6-6-1-lookup-checks`, based on `main` at `04644257`: S6.6.1, the part that needs no fork change, built ahead per recelilious's answer of 2026-12-17.**
  - **Plan edit.** None. recelilious answered on 2026-12-17 that the parts of M6.6 that need neither a fork change nor the test game are done ahead, and that the fork parts are asked item by item. S6.6.1's own row stays Planned: the cache is a change of the Wine fork and still waits for the approval of the clone and of the change, which is recelilious's open item.
  - **Done.**
    - `tests/win32/programs/file_lookup.c` and `tests/win32/checks/file_lookup_check.c`: `file_lookup.exe <folder> check` runs six groups on a folder of mixed-case names (open, attributes, size, identity and content in four spellings, the listing and a search by one name, missing names, a create after a miss, a rename, and a delete followed by a create in another spelling), and `bench [files]` times the makes and three passes of 10,000 lookups. It passes today, with no cache.
    - `tests/runtime/harness/volume.c` and the case member `case_sensitive_volume`: the harness's way to a case-sensitive volume, which the stage's open item asked for. A sparse image of 512 MiB made by `hdiutil create -fs "Case-sensitive APFS"`, mounted by `hdiutil attach -mountpoint` at `C:\paneport-tests\volume` of the run's prefix, probed for `CaseProbe` and `caseprobe`, and detached and deleted after the run. No download, no privilege. See [runtime-macos-harness.md](../runtime-macos-harness.md) section 5.8.
    - The cases `file_lookup` and `file_lookup_bench`, with their expected outputs. The second prints `create_us`, `cold_us`, `warm_us` and `exact_us` and judges none of them: the 10-times check compares a run with the cache to one without, and the cache does not exist, so the figures are the baseline. They are in the case's `stdout.txt` of the `runtime` job's logs.
    - [file-lookup-cache.md](../file-lookup-cache.md): how Wine finds a name of another case at the fork commit that `main` pins (`6c7ab56d`, read with `gh api` in memory), and the proposal: the cache's place in `find_file_in_dir`, its key (the folder's device and inode, and the folded name), the version stamp and the checks that keep it right through creates, renames and deletes from Wine and from outside, its 8 MiB bound, one lock for all pseudo-processes, a test switch for the comparison, and how the cases prove each hazard.
  - **Found.** A missing name is scanned twice today, because `lookup_unix_name` asks again with a question mark added for a reparse point, and a Mac's own volume never scans, since the host matches the case. The second finding is why the case needs its own volume.
  - **Not built.** The cache and its approval; the case `file_lookup_uncached` and the comparison of two benchmark runs; a mode of the program in which the harness changes the volume from outside between two lookups, which needs a handshake in both roles of single mode and passes today.
  - **Verification.** On Windows with WSL's clang 22: the check and benchmark sources compile with `-Wall -Wextra -Wpedantic -Werror -Wvla` against a stand-in for the Win32 calls that follows Windows' matching of names, and run there with all six groups passing and the benchmark passing at 500 files; the unit tests of the harness's volume (5 cases against a stand-in for `hdiutil`), of the case reader (the new case and the old ones) and of the files of the repository (every case and expected output) pass under AddressSanitizer and UndefinedBehaviorSanitizer; `main.c` compiles with `-fsyntax-only`; every changed C file is formatted by clang-format 22. Nothing ran on macOS or under Wine, and nothing was built with llvm-mingw: the `runtime` job's first run shows whether Wine scans on the mounted image, what `hdiutil` does on the runner, and how long 10,000 uncached lookups take.
  - **Left.**
    - S6.6.1's cache, once recelilious approves the clone and the change.
    - The first figures of the baseline, from the first `runtime` run; if the benchmark's time in each mode is a burden for the job, its file count is an argument of the case.
    - The rest of the list of 2026-12-17: S6.6.5 and the measurements on the device, which need D6; separate render and translator classes, if a measurement shows a need.

- **2026-12-21 (UTC), branch `feat/s6-6-1-lookup-cache`, based on `feat/display-activation-on-detach` (stacked on [#191](https://github.com/recelilious/Paneport/pull/191)), and the Wine fork's branch `paneport/S6.6.1` on the fork commit that #191 pins: S6.6.1, the cache.** recelilious approved the clone of the Wine fork, which held only `dlls/ntdll/unix`, and this one fork change on 2026-12-21.
  - **Plan edit.** None. S6.6.1's row goes from Planned to In progress.
  - **Done.**
    - The fork: `dlls/ntdll/unix/lookup_cache.c` and the changes of `file.c` and `unix_private.h` (`find_file_in_dir` asks the cache after the exact `fstatat` and the volume test, in place of the open and read of the folder; names that could be 8.3 names bypass it). What it is and where the code left [file-lookup-cache.md](../file-lookup-cache.md) is in that document's section 3.7. This repository does not move the pointer `external/Paneport-wine`: the coordinating session sets it after the fork's branch is pushed, so the pull request does not build until then.
    - The cases `file_lookup_uncached` and `file_lookup_bench_uncached`: `file_lookup` and `file_lookup_bench` with `PANEPORT_LOOKUP_CACHE=0` in their `environment`, naming the same expected outputs, in every mode in which the cached cases run. A unit test holds each pair together in every member but the switch.
    - The comparison, in `eng/mac/run-harness.sh` after the cases of a mode ran: `warm_us` of the cached benchmark must be at least 10 times smaller than the uncached one's, else the run fails with one line that has both figures; a missing figure fails it too. It is a function of the script and not a member of a case (the harness runs one case per process) and not a step of the job (C-0011 describes the job), so no contract changes. `--self-test` and a run of the same judgment before the real one cover its logic on planted figures. `create_us` of both runs is printed on a line of its own and is a note, not a failure: 10,000 creates on a shared runner vary by more than the cache's one `fstatat` and one lock each, and the first runner figures decide whether a limit has ground.
    - Appendix A.2 of [pseudo-processes.md](../pseudo-processes.md): one row for the fork's one new file-scope variable, `lookup_cache_table` of `lookup_cache.c`, `Shared`, guarded by `lookup_cache_table.mutex` (and `lookup_cache_table.once` for `.enabled`), and `ntdll.so` is 263 rows. The check of data symbols that the document designs in section 3.3 is not built, so the appendix is the only list that exists.
    - The benchmark program's last line said that the speed is not judged and the figures are the baseline; it now says that the harness judges the speed from two runs, and `file_lookup_bench.txt` follows.
    - [file-lookup-cache.md](../file-lookup-cache.md) says what is built (sections 3, 5, 6 and 7), and the README of `tests/runtime`, that of `tests/win32`, `runtime-macos-harness.md` and `eng/README.md` follow.
  - **Found.**
    - The cache's version is device, inode, modification and change time, and not the entry count that the design named, because a use cannot know the count without reading the folder.
    - The review of the fork changed it after the first version: it asks `lookup_cache_find` but not `lookup_cache_list` for a name that ends in `?`, never asks the cache for a name of length 0 or over 255, drops a listing after a failed hit check only on `ENOENT` or `ENOTDIR`, lets one thread at a time read a folder, and asks a folder whose listings went unused for more misses (section 3.7 items 8 to 10). The variable is `lookup_cache_table` and no other symbol of `ntdll.so` has the name.
    - `lookup_unix_name`'s second question, with a question mark added, now ends at a quiet listing's negative answer, so a missing name costs no scan once the folder has been quiet for 2 s.
  - **Verification.** The fork's own tests, outside both repositories, ran on Linux under AddressSanitizer, UndefinedBehaviorSanitizer and ThreadSanitizer with 8 threads, against the first version of the fork's file (`790affbd`); the code changed after that (`300af5cc`: the question-mark rule, the back-off, the single builder, the drop rule), and the review reran only its own reproductions of those changes. A pass of the full tests on `300af5cc` is not recorded and this repository cannot check any of them. Here: `bash -n` and `eng/mac/run-harness.sh --self-test` pass under Git Bash and in WSL, and three mutations of the judgment (the factor 9, a strict comparison and no test of an uncached run that measured nothing) each fail the self-test; the cases of `tests/runtime/` parse, and `test_files` of the harness, with its new case, passes built with gcc in WSL and with clang under AddressSanitizer and UndefinedBehaviorSanitizer, and fails when a member of an uncached case is changed; clang-format 22 is clean on the two C files that changed; the four case files are valid JSON. The glue that decides whether to judge is the function `judge_lookup_cases`, and `--self-test` runs it on planted result lines: two passes judged, a failed or skipped case not judged and not counted twice, one case of two, no case, and a full run that lacks one or both cases failing with one line; the test of Windows line ends checks that its planted log has a carriage return, which BSD sed's `\r` would not give.
  - **Not verified.** Nothing ran on macOS or under Wine, and the fork's `file.c` change was not built on a Mac: the `runtime` job is the first run of the cache under Wine, of the four cases, of the comparison and of the 10 times. Whether Wine scans on the mounted image, how long 10,000 uncached lookups take in each mode (the benchmark's timeout is 900 s), and whether `warm_us` clears 10 times in the pool and multi modes are the first figures that the job shows. The `ios` job's build of `ntdll.so` is the other place where the file is compiled. That the case's `environment` reaches the host's `getenv` in single and pool mode is read from the documents only, and the comparison names it when the uncached run is less than 3 times slower than the cached one.
  - **The first run on macOS.** The `runtime` job of run 50768474410 (2026-12-21, on `b209eb5f`) built the fork with the cache and passed every case: 47 in single mode and 55 in pool mode, the four lookup cases among them in both.
    - `warm_us` was 279,076 µs with the cache and 36,354,020 µs without it in single mode, 130.2 times, and 244,312 µs against 34,367,607 µs in pool mode, 140.6 times. At least 10 times are needed.
    - The uncached runs were that much slower in both modes, so a case's `environment` reaches the host's `getenv` in single and in pool mode.
    - The benchmark's cases took 92 s with the cache and 221 s without it in single mode, and 103 s and 152 s in pool mode, against their timeout of 900 s.
    - The job runs the harness in single and in pool mode only, so no figure exists for multi mode.
  - **Statuses.** S6.6.1 is Done with this merge: the `runtime` job showed the four cases passing in both modes and the comparison far above 10 times. The pointer of `external/Paneport-wine` names the fork's commit `5689fac3`, whose last change adds `unix/lookup_cache.c` to the sources in `dlls/ntdll/Makefile.in`; the fork's pull request 9 is its record. M6.6 stays In progress.
  - **Left.**
    - The fast-forward of the fork's `paneport/integration` branch to `5689fac3`, which recelilious decides once this pull request has merged ([forks.md](../forks.md)).
    - recelilious's questions: the scan of `read_directory_data_readdir` for a no-wildcard `FindFirstFileW`, the test switch in the product's library, the 8 MiB budget, the handshake mode, and a limit for `create_us`.

- **2026-12-22 (UTC), branch `test/generated-code-program` ([#206](https://github.com/recelilious/Paneport/pull/206)), and the branches `paneport/L6` of the Wine and FEX forks: code that a game generates at run time.** No row of the status table changes: the work is the groundwork under every title that brings its own JIT compiler.
  - **Plan edit.** None.
  - **Done.**
    - `jit.exe`, 16 checks of code that a program writes, patches and faults in ([tests/win32/README.md](../../../tests/win32/README.md#the-jit-program)), and the cases `jit` and `jit_multiblock_off`. A check that hangs costs 75 s and its own line, and the next check runs.
    - Wine: the watch of translated code by the pages of the host, and no failure when macOS refuses writable and executable memory outside the pool ([runtime-macos-harness.md](../runtime-macos-harness.md) section 2.1).
    - FEX: the tracker on that watch, no endless loop at an execute fault, the right address in it, a suspension check in loops of conditional jumps, and two repairs of the code that checks itself (section 3.1 of the same document).
    - Appendix A.2 of [pseudo-processes.md](../pseudo-processes.md) has the two new variables of `ntdll.so`.
  - **Found.** The program's first run, [50878023229](https://github.com/recelilious/Paneport/actions/runs/50878023229), failed 14 of the 16 checks in single mode or in pool mode, or did not reach them. Read from the forks' sources, they have five causes:
    - A store into code that has run stayed unseen without a flush, a defect of the runtime: FEX took the write permission from 4 KB, and the host gives permissions to 16 KB.
    - An instruction that runs into a page that is not executable never ended, a defect of FEX: its own report of the execute fault looked like a write to code.
    - The same fault named the start of the instruction, and Windows names the first byte that could not be fetched, a defect of FEX.
    - `SuspendThread` with `GetThreadContext` waited without end for a thread in a compiled loop, a defect of FEX: such a loop never came to a check.
    - `VirtualAlloc` and `VirtualProtect` failed with error 5 for writable and executable memory, a limit of the harness's single mode, which has no pool.
    - The review of the fork changes found two more, both in FEX's code that checks itself, which no run had reached: a thread that waited for its own lock, and spill slots left on the stack. The rounds of three checks went from 1,000 to 3,000, past the 1,024 trapped writes after which FEX changes to that code.
  - **Verified.** In run [51000654530](https://github.com/recelilious/Paneport/actions/runs/51000654530) `jit` and `jit_multiblock_off` passed in single and in pool mode, with no check skipped: `jit` in 1.3 s and 1.2 s, three runs of `jit_multiblock_off` in 3.9 s in each mode. The other cases passed too, and their times together were within 2 % of a run with the old pins, 1,359 s against 1,332 s. The check in loops shows no cost in `checksum.exe`, whose hot loop goes back with a conditional jump: 23 runs with the old pins (run [50997583779](https://github.com/recelilious/Paneport/actions/runs/50997583779)) gave 4,331 MiB/s on average and 23 with the new ones 4,332, with a standard deviation of 300 and 260, so a difference under about 4 % would not show. That loop waits for four multiplications in each iteration, and a shorter one can lose more. Not yet run on the iPhone.
  - **Decided under the delegation of 2026-12-22.** No new option: a title for which the watch is too slow can set FEX's `SMCChecks`, once a title needs it and the allow-list of the entries takes it.

- **2026-12-22 (UTC), branch `feat/m6-6-memory-measurement`, based on `main`: a page that measures how memory runs out ([#223](https://github.com/recelilious/Paneport/pull/223)).** Claude Opus 5.6 wrote the changes. The coordinating session asked for them under the delegation of 2026-12-22.
  - **Why.** The 512 MiB left out of the memory that Windows sees, the launch check's margin of 384 MiB, and the waits of 250 ms and 2 s between readings have no measurement behind them (`docs/design/memory.md` section 11).
  - **Done.** The developer page Memory has five runs beside the status and the canary, which it now records too: fills at 100, 500 and 2,000 MiB/s until iOS closes the app, a fill to 90 % of the limit that then frees its memory and reads on for five minutes, and a watch that only reads while a game runs. Each reading, each value of the pressure source and each trip to the background goes to a file at once. After the next launch the page shows when each run passed 80 % of the limit and 1,639, 1,024 and 512 MiB of headroom, how long the app lived after each, the largest growth within 250 ms and 2 s, what a reading takes, and the reports with their values.
  - **Own choices.** The canary moved into the new page's code, and the page kept its name, so that the briefs that send the tester there stay true. A run that holds its fill ends when the app leaves the screen, because iOS would then close the suspended app and the record would not say why; once the second kind of fill has freed its memory it goes on, so that a trip to the background can be part of it. The memory holds random bytes, so that the system cannot compress it. The readings are the governor's own (`pp_memory_get_status`), and a second pressure source beside the governor's gives the value that iOS sent.
  - **Verification.** Unit tests of the rate, the course of each run, the record and the page, with a fake device and clock. The device's side compiled on Windows only against stand-ins for iOS's types.
  - **Not verified.** Nothing ran on the iPhone. The steps for one sitting are with the coordinating session.
  - **What the page cannot show.** Whether `F_PUNCHHOLE` frees blocks: the canary's result has no size of the file after the release. The moment of the kill itself: the record ends with the last reading, at most about 10 ms earlier. How fast the tier is in a game: the canary's run gives only its own duration. The growth in a game needs a title on the device.

- **2026-12-22 (UTC), branch `feat/s6-6-4-thread-priorities` ([#221](https://github.com/recelilious/Paneport/pull/221)), and the branch `paneport/S6.6.4` of the Wine fork: the fork part of S6.6.4.** S6.6.4 becomes Done with the merge, as far as it goes without a device.
  - **Plan edit.** None.
  - **Found.** The class that the host gives a guest thread did not last. In single-process mode the wineserver holds the task's port, so it set its Mach policies on every guest thread when the thread registered, right after the host had given the class, and any policy that is set on a thread takes its class away. The checks of #138 could not see it, since the host's call had worked.
  - **Done.**
    - Wine (`1667b66`): the wineserver sets nothing while a thread's priority asks for the class that it has. A thread that sets its own priority gets the class that fits, so DXMT's threads, which make themselves time critical, get user-interactive. When another thread sets it, the wineserver sets an importance that stands for the class. The table is in [native-host.md](../native-host.md) section 13.
    - `threads.exe priorities` and the case `thread_priorities`; `d3d11_triangle` checks that a time critical thread got the highest class. `error_contains` takes up to 12 strings.
    - Three cases of `test_thread_qos` for what the fork relies on.
  - **The pin.** `1667b66` starts from `paneport/L6` (`16aba4d`) and holds M8.1's `d6a1ae6` and `05a277f` of [#209](https://github.com/recelilious/Paneport/pull/209), which change the same function. The pull request pins `437d022`, which joins it with `0132121` of [#219](https://github.com/recelilious/Paneport/pull/219) and so also holds the Steam token of [#218](https://github.com/recelilious/Paneport/pull/218).
  - **The review** of the change before its first push found two high, three medium and four low points, all of them fixed. The two that mattered most in the code: a thread that set its own priority while another thread did could keep a class or an importance that Windows did not report, and the highest class gives a process that is no app a lower base priority than the tests expected.
  - **Decided under the delegation of 2026-12-22.** No change of the bridge and no role mark: the Windows priority already tells DXMT's threads apart. The priority class of a process and real-time priorities change nothing on the host.
  - **Verified.** On Windows 11, `threads.exe priorities` built by the pinned llvm-mingw printed the expected lines, as an x86-64 and as an i686 program. Before the join with `0132121`, the native test and both harness cases passed on macOS in single and in pool mode (run [51109449299](https://github.com/recelilious/Paneport/actions/runs/51109449299)). GitHub's runner limits every thread to host priority 20, so the numbers of the classes are checked only on a machine without that limit, and none has run them. Not run on the iPhone.
  - **Left.** What the classes do to frame times on the iPhone, with M6.6's measurements, and with them whether DXMT's workers that compile pipelines, which are time critical too, take the performance cores from the game.
- **2026-12-22 (UTC), the branch `paneport/L6` of the FEX fork: a thread that starts keeps the memory of its lookup cache.** `external/Paneport-FEX` moves from `b10b9c8` to `221e245`, one commit. No row of the status table changes.
  - **Found.** M8.1's `thread_churn.exe`, which starts and ends threads in batches of eight, sometimes hung. A thread that ended freed the address range of its lookup cache first and removed the range's mark afterwards. The mark is what makes FEX commit the range's pages at their first fault. A thread that started in between got the same range, marked it and lost the mark to the thread that ended. Its first lookup then faulted, FEX did not know the range, and Wine's unwinder never came to an end on the emulator's stack.
  - **Done.** The mark goes before the range is freed. No other place in FEX removes such a mark.
  - **Verified.** On macOS the program hung in 178 of 1,415 runs without the change and in none of 1,408 with it, where both builds took turns on the same machines (runs [51116744601](https://github.com/recelilious/Paneport/actions/runs/51116744601) and [51116759100](https://github.com/recelilious/Paneport/actions/runs/51116759100)). Not run on the iPhone.
  - **Left.** The case `thread_churn` comes with [#209](https://github.com/recelilious/Paneport/pull/209). A stop for the unwinder is on the branch `paneport/M8.1-unwind` of the Wine fork (`af70ddf`) and not pinned yet.
- **2026-12-22 (UTC), branch `fix/l6-crypt32-on-ios`, and the Wine fork's branch `paneport/L6-crypt32` on `16aba4d` of [#206](https://github.com/recelilious/Paneport/pull/206): the modules that a game imports, [#225](https://github.com/recelilious/Paneport/pull/225).** The reading of a Unity 2023 player's import table showed `CRYPT32.dll`, whose `DllMain` in Wine refuses to load without its Unix library, and the phone had none, so no such game could start.
  - **Plan edit.** None.
  - **Done.**
    - The fork, `0fa4fa2`: `dlls/crypt32/unixlib.c` builds for iOS without the Mac's trust settings. The pull request pins `0ecf5f5`, which joins it with `437d022` of [#221](https://github.com/recelilious/Paneport/pull/221).
    - `crypt32` in the list of the app's Unix libraries, in the bundle's layout and in the texts that name them.
    - `crypto.exe` and `modules.exe`, and the cases `crypto`, `modules_unity`, `modules_unreal`, `modules_launcher` and `modules_unix`, which run in single and pool mode with the phone's Unix libraries only.
    - [runtime-ios.md](../runtime-ios.md) section 2: the library, the root certificates that the phone lacks, and why each module left out is missing; [pseudo-processes.md](../pseudo-processes.md): the one row of the library's state.
  - **Found.** Without the library (run [51112338292](https://github.com/recelilious/Paneport/actions/runs/51112338292)), `crypto.exe` ended with 0xC0000142 before its first line, and `crypt32` was the only module that a group of games or launchers names and that failed for a reason of its own: `cryptnet`, `cryptui`, `wintrust` and `msi` failed because they import it. Of the modules of Wine with a Unix library, six are not in the build and three more refuse to load; [runtime-ios.md](../runtime-ios.md) section 2 names them.
  - **Decided under the delegation of 2026-12-22.**
    - No list of root certificates ships. It would be a component of its own with a row in C-0003, and no title is known to need it.
    - The modules of the group `unix` that do not load stay as they are, because no game imports them.
  - **Verified.** `crypto` and the four `modules_` cases pass in single and in pool mode on macOS with the phone's Unix libraries (run [51177545731](https://github.com/recelilious/Paneport/actions/runs/51177545731)). Every module of the three groups of games and launchers loads, and each group fits one image region of the pool; [runtime-ios.md](../runtime-ios.md) section 5.7 has the sizes. Not run on the iPhone.
  - **Left.** The root certificates and HTTPS, as [runtime-ios.md](../runtime-ios.md) section 2 says, and the sizes of a real game.
- **2026-12-22 (UTC), branch `feat/l6-network-adapters` on [#225](https://github.com/recelilious/Paneport/pull/225), and the Wine fork's branch `paneport/L6-network` on `0ecf5f5`: the network adapters inside the session.** Unity's player and launchers ask for the adapters as they start. `nsi.dll` sent each request to a driver that runs in a process of its own, which single-process mode never starts, so every call failed.
  - **Plan edit.** None.
  - **Done.**
    - The fork, five commits: `26c0833` builds the tables of `nsiproxy.sys` without the routing headers that the iPhoneOS SDK lacks; `51a1d13` lets `nsi.dll` ask the driver's Unix library itself when the device is missing, in single-process mode only; `83ef890` lets `iphlpapi` show adapters without DNS servers when `dnsapi` has no resolver; `0b06c2c` and `82e6bcc` hold the fixes of the review.
    - `nsiproxy` in the list of the app's Unix libraries, in the bundle's layout and in the texts that name them.
    - `adapters.exe` and the case `adapters`, which runs in all three modes, in single and pool mode with the phone's Unix libraries only, and a row for the program in the test app.
    - [runtime-ios.md](../runtime-ios.md) section 2: what the SDK has, what answers and what does not; [pseudo-processes.md](../pseudo-processes.md): the five rows of the library's state.
  - **Decided under the delegation of 2026-12-22.**
    - The device comes first and the library second, so a session with the driver uses the driver, as upstream. The corrections of the tables on Apple's systems hold for both.
    - When the host refuses the routes or the neighbours, their table is empty and the call succeeds. An error would take the adapters away from a program that asked only for them.
    - No `dnsapi.so` for iOS, no notifications of a change and no ICMP echo in single-process mode. Each fails at once with an error.
  - **The review** of the change before its first push found two medium and seven low points. Both medium ones are fixed: the loopback and every tunnel showed a gateway that they do not have, and the program did not check the sockets, the neighbours or the loopback's IPv6 address. The low ones are fixed too. One of them was worse than it looked: the review said that the 32-bit way was untested, and it would have failed in the window of a 32-bit program, because `wow64.dll` does not convert the two addresses inside the request.
  - **Left.** The case `x86_adapters`, the i686 build of `adapters.exe`, once [#217](https://github.com/recelilious/Paneport/pull/217) is on `main` and a case can name its architecture. Until then no 32-bit program has made such a call. (Added with S7.0.4 on 2026-12-23.)
- **2026-12-23 (UTC), branch `feat/l6-cpu-features` on [#233](https://github.com/recelilious/Paneport/pull/233), and the Wine fork's branch `paneport/L6-cpu` on `9be11f1`: programs and FEX learn what the machine is.** No row of the status table changes.
  - **Plan edit.** None.
  - **Found.** Outside Linux, Wine's `get_core_id_regs_arm64` was a stub, and FEX takes the processor's features from the registry values that Wine makes of its answer. So FEX used no feature that is optional in Arm's first 64-bit architecture: exclusive loops for every locked instruction, `ldar` and `stlr` for every ordered access, and an x86 processor that has AVX2 and lacks SSE4.2, AES and PCLMULQDQ. The phone ran the stub too: its message stands in [the record of 2026-12-18](../../evidence/2026-12-18-l4-first-program.md). `GetComputerNameW` failed and `COMPUTERNAME` was missing, because only `wineboot` makes the key that both read, and a session starts without it.
  - **Done.**
    - The fork, three commits: `e8227fc` asks the system for ten features and fills two ID registers with the answers; `619a57c` gives the computer its name at the start of a session, and `USERDOMAIN` and `LOGONSERVER` with it; `ad8c0a1` shortens a name of more than 15 characters. The pull request pins `5153ca7`, which joins them with the text rendering of #233. [single-process-wine.md](../single-process-wine.md) section 9 has both.
    - `cpu_features.exe` runs the instructions of four sets against known answers, and its case fails when one of the sets is missing.
    - `speed.exe` with the cases `speed` and `speed_features_off`, and `computer_name.exe` with its case. Both programs are in the test app's list.
  - **Decided under the delegation of 2026-12-22.**
    - The features that FEX could use and that are not among the ten, such as DotProd, I8MM, FCMA, FRINTTS and CSSC, wait for a figure that asks for them.
    - `speed_features_off` stays in the job, so that every run compares both on one machine.
  - **The review** of the change before its first push found nothing high or medium and four low points. Three are fixed: a computer name that is too long gave none at all, `speed.exe` freed memory that a thread might still use after a wait ran out, and a sentence of the harness's document had become wrong. The fourth is under Left.
  - **Verified.** On macOS, in single and in pool mode, `cpu_features`, `speed`, `speed_features_off` and `computer_name` pass with the pinned Wine (run [51239740456](https://github.com/recelilious/Paneport/actions/runs/51239740456) of [#246](https://github.com/recelilious/Paneport/pull/246), which carries this change). Before that, all program cases that allow an environment passed in pool mode with the six features switched on by `FEX_HOSTFEATURES` and the old Wine, 58 of them (run [51232455412](https://github.com/recelilious/Paneport/actions/runs/51232455412), on a virtual Apple M1).
  - **Figures.** Both runs compare the features off and on, each in single and in pool mode, which gives four pairs. Times are for one operation.

    | Operation | Off | On | Change |
    |---|---|---|---|
    | Addition of 256 bits with carries | 1.01 to 1.29 ns | 0.65 to 0.71 ns | 35 to 47 % less |
    | Comparison of two doubles | 0.58 to 0.74 ns, once 1.73 ns | 0.48 to 0.53 ns | 17 to 28 % less, without the outlier |
    | Load, load and store along a chain | 1.62 to 1.76 ns | 1.47 to 1.55 ns | 5 to 12 % less |
    | Locked addition, one thread | 6.80 to 7.86 ns | 7.54 to 7.74 ns | none that is clear |
    | Locked compare and exchange, one thread | 5.84 to 6.66 ns | 7.75 to 8.88 ns | 21 to 46 % more |
    | Locked addition, four threads | 12.05 to 17.40 ns | 16.99 to 25.46 ns | 41 to 72 % more |
    | Locked compare and exchange, four threads | 10.43 to 16.57 ns | 17.28 to 41.12 ns | 1.7 to 2.9 times |

    The other loads and stores show no change, and the calls to the wineserver differ more from run to run than between the two settings.
  - **Found with the figures.** LSE does not make locked instructions faster on this processor, as had been expected, but slower. With LSE alone, a compare and exchange of one thread took 8.82 and 8.65 ns against 5.90 and 6.66 ns, so the cause is that feature and none of the others. For four threads a likely reason is that an exclusive loop lets one core keep the line for several rounds, which this test rewards and which is not fair to the other threads; that is not measured. The phone's processor is five generations newer, so its figures decide.
  - **Left.**
    - Whether LSE stays on: the phone's figures, with it and without it. Step 20 gives only the first half, because the app has no way to switch a feature off.
    - 32-bit programs are told that they have VAES and no AVX, because FEX derives the one before it takes away the other. The fix, `5465f2e` on the FEX fork's branch `paneport/L6`, is not built yet and comes with the next pin of that fork.
- **2026-12-22 (UTC), branch `feat/start-in-working-folder`, based on [#217](https://github.com/recelilious/Paneport/pull/217), and the Wine fork's branch `paneport/S6.5.4-working-folder`: a game starts in the folder that its entry names.** No row of the status table changes: S6.5.4 is Done, and this closes an open item of [session-flow.md](../session-flow.md) section 12.
  - **Plan edit.** None.
  - **Found.** An entry could name only the program's own folder, so a game with its program in `bin\` that reads its data from the install folder did not start. And the import of a title that matches a reviewed entry kept only the program's path, so the reviewed arguments and working directory were lost.
  - **Done.**
    - `working_folder` in `pp_process_config_t`, which makes the host interface 1.22, and in `struct wine_paneport_launch` of the fork (`78305d0`), which makes the entry header 6. A caller that knows neither starts its program as before.
    - The app passes a folder that is among the title's files and refuses any other; the host checks it again.
    - `CompatPrecedence` gives an imported title the reviewed arguments and working directory while its build is a reviewed one.
    - The harness's member `working_folder` and the cases `session_working_folder` and `session_working_folder_below`.
  - **Decided under the delegation of 2026-12-22.**
    - The reviewed values are taken when the layers are merged, not copied at the import. Titles that are already imported get them too, and a later correction of the reviewed entry reaches them.
    - A user may import the folder around the reviewed install folder, or one inside it. The working directory then moves with the program. Where the two paths do not say where it lies, the game starts in its program's folder.
    - The app takes no link on the way to the folder, while the host follows one that stays in the install folder. The import makes none, so a link there is a mistake in the title's files.
  - **A review before the push** found seven points, and six are fixed (the fork's `440e7af`).
    - A device entry of a Steam title could start the reviewed program in another folder. It is refused now, as other arguments are.
    - The host and the fork refuse a name that Windows changes or refuses, such as `data.`, count bytes that are no UTF-8, and check the length of the program's own folder, which the fork copied unchecked.
    - Open: no test starts the fork with a launch of the older size. The host and the fork always ship together, so none is ever sent.
  - **Verified.** The Core tests on Windows; the unit tests of the harness's case reader; the fork's and the host's checks of the path on their own, with 200,000 random texts, right and wrong UTF-8 among them, and at the length limit; and the changed fork built for Linux, where it runs the programs `hello`, `loader_report` and `controls` as before.
  - **Not verified.** The launch itself runs only on Apple's systems, so the native tests and the two cases wait for CI. Nothing ran on the iPhone.
- **2026-12-23 (UTC), branch `feat/landscape-while-playing` on [#246](https://github.com/recelilious/Paneport/pull/246): a game is always landscape.** Claude Opus 5.6 built it.
  - **The gap.** The app followed the phone at all times. A game that was started with the phone upright got an upright monitor, and a turn during the game stretched the picture of every game that never resizes its swapchain, as the triangle of [L5](../../evidence/2026-12-20-l5-one-triangle.md) showed.
  - **Done.** `LandscapeHold` holds the app in landscape from the preparation of a launch until the game screen is gone, and waits up to 2 seconds for the turn, at the start of the preparation and again right before the game screen shows ([session-flow.md](../session-flow.md) section 4.1). The console of the test flavor keeps every orientation.
  - **Decided under the delegation of 2026-12-22.** A game is always landscape: a default, open to change. The turn comes after the checks of a launch and not at the tap on "Play", so that a refusal or the way to the JIT setup does not turn the page.
  - **Verification.** The rule and the launch flow are tested on Windows. Only the `ios` job compiles the view controller. Not yet verified on device: step 12 above and the open items of `session-flow.md` section 12.
- **2026-12-23 (UTC), branch `feat/l6-big-program-start` on [#246](https://github.com/recelilious/Paneport/pull/246), with the FEX fork's branch `paneport/L6` at `1c4feba` and the Wine fork's branch `paneport/L6-code-log` at `b6faac0` on `0a3096e`: a large program's start.** No row of the status table changes.
  - **Plan edit.** None.
  - **Found.** A study of what FEX does when a game of many megabytes of code starts for the first time, and the review of the first fix, showed four gaps.
    - Each thread took 1301 MiB of addresses, so 18 threads filled a window of 24 GiB. FEX's allocator reserved 1 GiB of that for the heap of a thread, half of it only to align the rest, and a second lookup cache that is off 256 MiB. The study had counted the lookup cache alone; the review found the allocator.
    - FEX's log is off, and the messages with which it ends a program on purpose were lost with it.
    - The counters of the code pool come only when a program ends, so the log of a game that crashed or was closed could not say whether FEX's code buffer had filled.
    - No case measured the compiler or filled a code buffer of the usual size.
  - **Done.**
    - FEX: a new thread takes 53 MiB of addresses ([runtime-ios.md](../runtime-ios.md) section 6.3). The second lookup cache takes addresses only while it is on (`49f4389`), and the allocator reserves spans of 16 MiB, once (`5cfcd18`). The spans are a definition in the allocator's source, a submodule of upstream's, so FEX's build compiles a copy with other lines and stops unless each line that it replaces stands in the source exactly once.
    - FEX: freeing a block of 8 MiB works with these spans (`1c4feba`). A large page is as large as its span now and has room for one block of the largest size class, where upstream's has room for seven. A page of one block is full, and so in no list, when that block is freed, and the allocator took it out of a list through a null pointer. The copy puts it back into the list first.
    - FEX: a reservation that is refused ends the program with a line that names the size, and such lines go out although the log is off (`e5d6eca`). The same pin brings `5465f2e`: 32-bit programs are no longer told that they have VAES without AVX.
    - Wine (`9252e6b`): a line in the host's log for each range of generated code ([runtime-ios.md](../runtime-ios.md) section 4.4). The harness fails a program case in pool mode when a range has no line.
    - Wine (`b6faac0`): memory at an aligned address never lies over other memory. Since the spans are aligned, each thread asks for aligned memory, and one run of `threads_repeated` in 40 ended in Wine's assertion that no two views overlap, 66 ms after the start. In a gap with no aligned address, `map_reserved_area` rounded the start up beyond the gap's end and compared the negative room with the size as an unsigned number. No caller had asked for more than Windows' granularity before. The same change keeps the search from the top down above the lower limit that the caller gives. The case `aligned` makes such gaps ([runtime-macos-harness.md](../runtime-macos-harness.md) section 5.7).
    - `compile.exe`, a program of 4096 functions that times how long FEX compiles it, with the cases `compile`, `compile_large`, `compile_threads` and `compile_l2` ([runtime-macos-harness.md](../runtime-macos-harness.md) section 5.7). `compile_threads` runs with the small address map too.
    - The group `gamemaker` of `modules.exe` and its case: the modules that a game made with GameMaker imports, and those that it loads by name. `openal32.dll` is not among them, because it is no part of Windows or Wine; such a game brings it or does without.
  - **Decided under the delegation of 2026-12-22.** 88 MiB is the limit of addresses for one thread in `compile_threads`: above the 80 MiB of a thread that keeps the buffers in which it compiled, and below the 91 MiB that the 80 threads would take if each span were reserved twice again. It was 128 MiB until the first run on a Mac. Spans of 16 MiB hold the largest block of the allocator's size classes, 8 MiB, but only one to a page, which the allocator does not free by itself. The copy adds that rather than taking spans of 32 MiB, which would cost each thread 32 MiB more. The program judges no time, because a runner's speed changes from run to run.
  - **The review** found the allocator's 1 GiB for each thread (high) and that `compile_l2` passed with the cache off (medium). Both are fixed. A second review, of that fix, found the crash with blocks of 8 MiB (high), which `1c4feba` fixes, and that the line for a refused reservation could wait for the loader's lock (low), which it fixes too. Two low points stay: a range of the code pool whose view cannot be made, which needs a program out of memory, is counted but not logged, and a full log queue holds the lock of Wine's memory manager while the line of a range waits.
  - **Verified.** With rpmalloc as FEX builds it, 1, 10 and 80 threads took 53 MiB each on Windows, against 1301 MiB before. The allocator's own test program, with the allocator's checks on, passed with the new sizes, without its three tests of an overridden `malloc`, which FEX's build does not use. Both FEX modules build.
    - Blocks of 7 MiB, 7 MiB + 1, 8 MiB, 8 MiB + 1, 16 MiB and 33 MiB: a small Windows program, linked with the copy of `rpmalloc.c` that FEX's build makes and with FEX's definitions and its aligned reservation, makes three blocks of a size, writes to both ends and the middle, frees them, and does so 20 times without and 20 times with an alignment of 64 bytes. One run frees them on the thread that made them, one on a new thread each, after which the first thread makes the next. Then eight threads make and free 4000 blocks of random sizes up to 9 MiB each, most of them on another thread than the one that made them. All of it passes, with the allocator's checks off and on, and so it does with upstream's source and reservation. With the copy of `5cfcd18` it crashes at the first three sizes and in the random part. The program is not in the tree.
    - On the macOS runner (run [51289196820](https://github.com/recelilious/Paneport/actions/runs/51289196820), before `b6faac0`), every case of `compile.exe` and `modules_gamemaker` passed. Each of 80 threads took 59 MiB, in both address maps, and with the second lookup cache each of four took 336 MiB. FEX compiled 2.3 MB of code in 0.45 s in single and 0.24 s in pool mode, and 18.5 MB in 3.13 s and 2.10 s. The second pass over the 18.5 MB took 2.55 s and 1.74 s, because no buffer held all of the code.
    - The search in `map_reserved_area`, copied out of `virtual.c`: of 2 million random requests, 204,633 got memory outside every reserved area before the fix and none after it, and each got the best place that there is.
    - `b6faac0` and the case `aligned` have not run on a Mac yet, and nothing of this on the phone.
  - **Left.** Whether the first code buffer should be 32 MiB, whether buffers of 64 MiB are worth their room in the pool, and whether FEX's code should be kept on disk between runs all wait for the figures of `compile.exe`, on the runner and then on the phone.
- **2026-12-23 (UTC), branch `fix/l6-shared-sections` on [#250](https://github.com/recelilious/Paneport/pull/250), with the Wine fork's branch `paneport/L6-shared-sections` at `c925b8f` on `b6faac0`: programs with a shared section off a host page.** No row of the status table changes. Claude Opus 5.6 built it.
  - **Plan edit.** None.
  - **Found.** recelilious tried Gunbrella, the game that D6 names, on the iPhone for the first time, with the package of commit `7584c60`. JIT got ready and the Windows session started, but the program did not (`STATUS_INVALID_IMAGE_FORMAT`): it has one shared writable section of 24 bytes, 4 KiB behind the start of a host page, and Wine refuses to map that. None of its code ran. Every test program had sections of 16 KiB, so no test could show it.
  - **Changed.** The Wine fork gives the process a copy of such a section ([single-process-wine.md](../single-process-wine.md) section 5). `sections.exe`, `sections_large.exe` and `game_imports.exe` have sections of 4 KiB, shared sections off a host page, code beside written data, 24 MiB of code, and the 20 modules that this game imports.
  - **Verified.** The three programs pass natively on Windows, built with the pinned llvm-mingw; linked with sections of 16 KiB, `sections.exe` fails, as it should. Not yet verified: the cases on a Mac, and the game on the iPhone.
- **2026-12-23 (UTC), branch `test/l6-base-taken` on `feat/joined-games` at `fb05a2c5`: a case whose program's base is taken starts again.** No row of the status table changes. Claude Opus 5.6 planned it and wrote the documents, and Claude Sonnet 5.6 wrote the code.
  - **Plan edit.** None.
  - **Found.** In 3 to 4 of 100 starts of pool mode macOS has something at `0x140000000` before `pp_init` runs, and a program without relocations cannot start there ([runtime-ios.md](../runtime-ios.md) section 6.3). `main_image_line` failed for that alone in run [51411218480](https://github.com/recelilious/Paneport/actions/runs/51411218480), so any run could turn red without a fault of ours.
  - **Changed.** The harness starts such a run again, once for each case, and says so. The runner's last line counts these cases ([runtime-macos-harness.md](../runtime-macos-harness.md) section 5.1). The child decides by the fork's own line and by what the host holds, not by the exit code. `loader_report_fixed_taken` now also fails when the harness does not recognize that line.
  - **For the player.** The design now says what helps on the phone: close Paneport and open it again. The app got no new text.
  - **The review** found that a second start could hide a fault that has nothing to do with the base (medium). Now a crash record, a refused call, a report of the lock check, a timeout, a signal and a failed check of the host itself each keep the case red. One low point stays: `fixed_pair_single` expects a refusal, so if the host could reserve nothing there and the case failed for another reason, it would be started again once.
  - **Verified.** On Linux, with the address and undefined behavior sanitizers, against a fake of the child and with a stand-in for the part that asks the Mach map: refused once, refused twice, refused in the second of three runs, another fault with the same exit code, a case that takes the base itself, and a refusal together with a refused call, a crash record, a lock report or a signal. With the restart switched off, decided by the exit code, or without one of these last four conditions, a test fails. The runner's count is part of its self-test.
  - **Not verified.** Nothing has run on a Mac yet, so neither has the child's side, which needs the host. A run in which macOS takes the base will show the whole way.
- **2026-12-23 (UTC), branch `feat/m8-2-video-fails-cleanly`: whether a game's video fails or hangs.** No row of the status table changes. Claude Opus 5.6 built it, on the joined branch of [#262](https://github.com/recelilious/Paneport/pull/262).
  - **Found, by reading the fork at `efb1ff4b`.** No hang: a source reader, a source resolver beside a media session and `RenderFile` each end with an error ([runtime-macos-harness.md](../runtime-macos-harness.md) section 5.7). So the fork is not changed. A source resolver with a callback loses the error on the way and gives another one, and the status of the callback says `S_OK`; that is upstream's fault and stays open.
  - **Changed.** `video_open.exe` opens a clip of our own in the three ways, each with a limit of 15 seconds, and the cases `video_open` and `x86_video_open` expect the errors that the reading gave.
  - **The review** found that the expected error of the media session was wrong (high) and that the document said nothing of the lost error (medium). Both are fixed, and so are its low points.
  - **Verified.** On Windows both Media Foundation ways open the clip, so the clip is a good one, and a planted hang is named while the other ways still run. Not yet verified: both cases on a Mac, and the phone.
- **2026-12-23 (UTC), branch `fix/l6-guard-pages` ([#264](https://github.com/recelilious/Paneport/pull/264)), taken over into `fix/approved-fork-repairs`, with the Wine fork's `cad0491`: guard pages of 4 KiB on host pages of 16 KiB.** No row of the status table changes.
  - **Plan edit.** None.
  - **Why.** Wine protects whole host pages. A guard page of 4 KiB takes the 12 KiB beside it along, and a program that reads data there got a guard page exception that Windows does not raise.
  - **Who uses guard pages, from reading the lane's Wine and public sources.** Nothing in this table but the last row has a test of ours.

    | Program | What happens | Verdict |
    |---|---|---|
    | `__chkstk`, so every large stack frame | Wine commits a thread's whole stack at its start. Its guard is one whole host page near the bottom, and `StackLimit` lies right above it | Right, no slower. An overflow is reported with 16 KiB left. A larger `SetThreadStackGuarantee` is accepted and not kept |
    | `_resetstkoflw` of the C runtime | The restored guard of 4 KiB in the stack covers 16 KiB | Right. The next overflow is reported up to 12 KiB early |
    | Fibers | Their stacks have a guard of 4 KiB | Right. An overflow is reported 8 KiB early |
    | Boehm's collector in Unity | Unity's copy sets `MANUAL_VDB`: the program says itself what it wrote, and no page is protected. It asks `VirtualQuery` where the stack's guard is | Right |
    | Boehm's collector elsewhere, and .NET's | `GetWriteWatch` reports all four pages when one of them was written | Right, with up to four times the pages to scan |
    | .NET's stacks | It restores the guard as the C runtime does | Right |
    | A guard page that a program sets beside its own data, for a stack or a buffer of its own | An access to the data raised the exception | **Wrong until this change** |
  - **Done.** An access to a page without a guard raises nothing: Wine takes the guard away from the host page, and the access runs again. `vectored.exe` reads and writes data on both sides of a guard page, for both targets.
  - **What it costs.** One fault for each guard page that has data beside it, and that guard: it no longer reports a later access. A program that finds the end of its own stack this way loses the report and not its data. A program that grows a buffer when its guard is hit does not grow it, and fails at the next host page. Keeping the guard would need a single step after each such access, which stops the other threads.
  - **Left open.** A system call whose buffer lies beside such a guard page can still fail, when the program has not touched the buffer since. When two threads touch the host page at the same moment, the first takes the guard away and goes on, and the second gets an access violation, because its fault no longer finds a guard. An access that starts beside a guard page and ends in it raises nothing: the processor names only the address where it starts. No access and read-only pages are weaker in the same way: they take the widest permission of their host page.
  - **Verified.** `vectored.exe` passes on Windows for x86-64 and i686. The change of Wine passes a syntax check for macOS and iOS against stand-ins for Apple's headers. A review found the two cases with threads and with an access over both pages, which are left open, and nothing else. It has not run on a Mac yet.
  - **Taken along.** The fork's `f34f723` is `iphlpapi`'s repair for adapters without a DNS server of the wanted family. The case `adapters` shows it only on a Mac whose DNS servers are all IPv4: with an IPv6 server among them it passed before too.
- **2026-12-24 (UTC), branch `fix/l6-dxgi-thunks`: the second try of Gunbrella on the iPhone, and the cause of its crash.** No row of the status table changes. Claude Opus 5.6 did it.
  - **Plan edit.** None.
  - **Found.** With the package of commit `8a693fd8a218` the program starts, its own code runs, and it makes a Direct3D 11 device. In three starts of three it then ended with exit code `0xC0000005`, 0.6 seconds after the start and before a first picture. The game asked the adapter for its factory (`IDXGIAdapter::GetParent`), and DXMT read the interface's identifier, the first argument, as the adapter itself. The compiler had made a wrong entry thunk for that call ([graphics-dxmt.md](../graphics-dxmt.md) section 4). No test program of ours had called such a function from x86-64 code.
  - **Changed, the DXMT fork** (approved by recelilious on 2026-12-24): `paneport/L6-thunk-names` at `30cab1b` on `0288a40` returns the three smart pointers in a register.
  - **Changed here.** `dxgi_calls.exe`, for x86-64 and as `x86_dxgi_calls`, finds the adapter, the display and the factory as a game does. `eng/mac/check-entry-thunks.sh` fails DXMT's build on such a thunk, and on one name with two bodies.
  - **The review** found that the check missed the same fault for objects of 8 and 16 bytes (medium), which the second part of the check now finds, that a module without names passed, and that the program did not compare the adapter that it got back. All are fixed.
  - **The review of the pull request** found that the check saw no thunk in DXMT's own object files (medium): they are compiled with `-marm64x`, which puts the ARM64EC code into a section that `llvm-objdump` does not read, and the self-test compiled without it. Only the linked modules were checked. The check now reads that section, also in the parser library beside `src`, looks at exit thunks too, and fails when the object files show no thunk. On 87 object files compiled that way it passes with the repair and names 17 wrong thunks without it. `dxgi_calls` now also requires the values that three of its calls bring back.
  - **Verified.** On Windows the program passes, 64-bit and 32-bit. Of all native modules of the package only `dxgi.dll` has a wrong thunk that a program can reach. With the three classes marked, DXMT's Windows sources compile without one (84 files; one small file needs a header that only the build makes). Before the repair `dxgi_calls` crashed on the Mac at the same place as the game, in single and in pool mode (run [51521899262](https://github.com/recelilious/Paneport/actions/runs/51521899262)).
  - **Not verified.** The repair has not run on a Mac or on the iPhone yet.
- **2026-12-24 (UTC), branch `feat/explain-a-session`: a session's export says what went wrong or ran slowly.** No row of the status table changes. Claude Opus 5.6 planned it and checked it, and Claude Sonnet 5.6 wrote most of the code.
  - **Plan edit.** None.
  - **Why.** The first try of Gunbrella on the iPhone failed at its start, and its export did not say why in words. The next one must do so for someone who cannot see the phone.
  - **Changed, the tool.** `tools/SessionMetrics.cs` shows where the long frames were and what was near them, the captured lines by class and minute, and the processor time of each group of threads per frame. It still reads the export of an older build.
  - **Changed, the record and the export** ([session-flow.md](../session-flow.md) section 8). New are the times to the program and to the first picture, the state of the shader cache, what input reached the game, the cause of the end, how the game was quit, and every two seconds the processor time by group of threads. The export also has the earlier sessions, the crash records, JIT and the end of the app's log, and it can be made without a session.
  - **Changed, for the player.** The app says why a game ended when a line of the runtime and the exit code agree. Quit asks the game to close with Alt and F4 and ends it after five seconds; the way through the Dock is as before. After 30 seconds without a picture the app says so.
  - **Changed after the second try of Gunbrella.** The game crashed, and recelilious read the hint on opening the app again as the reason. The page now says first that the game crashed, and the hint stands below a line and a heading of its own ([session-flow.md](../session-flow.md) section 3.3).
  - **Corrected in the steps.** Steps 12 and 14 and the evidence template still said that a small window is stretched over the screen and that touches are right only in full screen. Since 2026-12-23 the picture keeps its shape and touches follow it. The template also said that "Quit game" ends the program at once.
  - **Decided by recelilious on 2026-12-24.** The limit for a hot phone stays on during the gate, and a measurement that misses the figures because of heat counts as not passed. The brief had left this open ("Heat can fail the gate" above).
  - **Changed, the host.** `pp_threads_read_times` reads the processor time of each thread, in interface 1.24 ([native-host.md](../native-host.md) section 13).
  - **Found after the review**, from the lines that the Wine fork really prints: the app looked for the line about a taken base among the captured ones, where it never is, and the test had an invented line. So that cause would never have shown. Both are fixed.
  - **The review** found that the export could carry the output of another game (high), because the app's log held what a program prints and the export takes lines from the logs of four runs. An earlier session's reason could name a file of that game (medium). Both are fixed: the log takes no program's lines, the export withholds those of older builds, and the numbers of Steam apps are hidden. A low point is fixed too: a measurement that the session's end cuts off has no last interval without its time. Three low points stay. The count of input events also counts those that the host refused. The five seconds after Quit go on while the app is away. And a record without one readable line gives an export that the tool refuses.
  - **Verified.** The tests of Paneport.Core and Paneport.UI pass, and the tool reads the export of the first try.
  - **Not verified.** Neither the iOS head nor the host's new function has been built or run on a Mac yet. What a reading of all threads costs on the phone is not known either.
- **2026-12-24 (UTC), branch `docs/l6-third-try`: the third try of Gunbrella on the iPhone, and the gate's first measurement.** No row of the status table changes. recelilious played, and Claude Opus 5.6 read the export and wrote the record.
  - **Plan edit.** None.
  - **The game runs**, with picture and sound, with the package of commit `7776ad2d0af9`. The repair of DXMT's entry thunks holds on the iPhone.
  - **The gate failed.** The ten minutes gave a median of 59.8 fps and a 1% low of 29.4 fps ([record](../../evidence/2026-12-24-l6-2d-game.md)). After 5:44 the phone was at "serious", and the app limited the game to 30 fps. Until then the 1% low was 57.6 fps. The gate stays open and is measured again.
  - **Found.** The game runs at about half its speed at 30 fps. The limit did not cool the phone while the game was in front ([memory.md](../memory.md) section 4). iOS refuses the GPU work that DXMT submits from the background, and after each return the frames came evenly at once. How the picture looked then was not reported ([display-driver.md](../display-driver.md) section 4).
  - **Next.** By recelilious's decision, what the game costs per frame is brought down before the gate is measured again. This package's export has no processor time by thread; packages since `462b2e8b` have it, so the next session with one of them shows which threads use it.
  - **Not verified on device.** A physical controller, touches outside the on-screen gamepad, and the steps of the acceptance run that this sitting left out. The record lists them.

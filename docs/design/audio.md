# Audio

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-05T12:08Z |

Back to the [design index](README.md).

This document describes stage M6.2 (see the [L6 brief](stages/L6-2d-game.md)): how Windows programs play sound on the iPhone. Wine's `winecoreaudio.drv` is ported to the iOS RemoteIO unit in the Wine fork, the app owns the audio session and the interruptions, and the host passes the fork whether audio is active. Audio capture, MIDI, media decoding, layouts beyond stereo and background audio are out of its scope.

On a device, only this is known: three games played their sound on an iPhone, the first on 2026-12-24 ([L6 record](../evidence/2026-12-24-l6-2d-game.md)) and two on 2026-12-26, one of them a 32-bit program ([L7 record](../evidence/2026-12-26-l7-steam.md)). Everything else that only a device can show is **not yet verified on device** (C-0012 section 1 item 9).

**Status.** Implemented in M6.2. The fork's part is on its branch `paneport/M6.2`. The `runtime` job runs the host's and the harness's tests and the cases of section 8, with the capture back end; the iOS driver is only built and linked there.

## 1. Parts

| Part | Where | What it does |
|---|---|---|
| Driver | `dlls/winecoreaudio.drv` of the fork | The endpoint, the streams (`coreaudio.c`) and the output layer (`output.c`) with its back ends |
| Bridge, version 6 | `paneport/wine_bridge.h` | `get_audio_active` and `set_audio_handler`, through which the fork reads whether audio is active and hears of its changes (C-0005 section 3) |
| Audio API | `src/native/include/paneport/audio.h`, `src/native/host/audio.c` | `pp_audio_set_active` (C-0005 section 2) |
| Audio session | `src/Paneport.iOS/` | The category, the activation and the interruption observer |
| Test programs | `tests/win32/programs/tone.c`, `tests/win32/programs/smoke.c` | `tone.exe`, which lists the endpoints and plays a tone; `smoke.exe`, the L6 smoke program, which plays the same tone while it draws (S6.0.1) |
| Cases | `tests/runtime/` | The tone through WASAPI and XAudio2 into the capture back end |

## 2. The driver and its back ends

`winecoreaudio.drv` is the driver that Wine's `mmdevapi` loads on macOS. Its upstream form uses the CoreAudio HAL, which iOS does not have: it enumerates devices with `AudioObjectGetPropertyData` and opens each stream through `kAudioUnitSubType_HALOutput`. The fork adds one virtual device beside the upstream HAL code: its streams use an output layer (`output.c`) with a RemoteIO back end (`output_ios.c`) and a capture back end (`output_capture.c`). The HAL code is not built for iOS. The streams' data, their render callback and the `mmdevapi` surface are the same in both. On iOS the driver's MIDI entry points report no device (`coremidi_ios.c`), since the SDK has no CoreMIDI synthesizer.

| Back end | Where it is built | Endpoints | Output |
|---|---|---|---|
| RemoteIO | iOS | The one virtual device | `kAudioUnitSubType_RemoteIO` |
| HAL, without the output layer | macOS, for local runs on a Mac | Upstream's, one for each device | Upstream's `kAudioUnitSubType_HALOutput`, unchanged |
| Capture | The macOS build, which only the harness uses; never the iOS build | The one virtual device | A thread that pulls the render callback once for each period and writes what it gets to a file. After a pull that came a period or more late it does not pull faster to catch up |

**Which back end a macOS build uses.** The capture back end is chosen only when the process environment holds `PANEPORT_AUDIO_CAPTURE`, with the path of the file to write. The harness sets it in the environment of the child that runs the case. It is a variable of the host process, which a Windows program cannot set. Without it the driver is upstream's. The variable is read in macOS builds only.

**The capture file** is a sequence of records, one for each pull of a stream's render callback: a header of 32 bytes in the machine's byte order (the magic `PPAC` as a 32-bit value, the stream's number from 1, the sample rate, the channels and bits of a sample as 16-bit values, whether the samples are floating point, the frames, and the time of the pull in nanoseconds of the monotonic clock as a 64-bit value), then the frames in the stream's format. Records exist from the stream's creation to its release, silent while the stream is not started; while audio is inactive there are none.

**The render callback** of the virtual device runs on the system's audio thread. It only copies samples from the stream's lock-free buffer into the unit's buffer, applies the volumes, and fills with silence what the buffer does not hold. It takes no lock, allocates nothing, runs no guest code and never calls into .NET (C-0004 section 1). The buffer is a ring with the callback as its one reader and the client's side of the driver as its one writer, which keeps upstream's lock among its own threads; an atomic count of the held frames joins the two. Stopping a stream waits for a callback that may still read it, so that a reset can then move the ring's offsets. The HAL form keeps upstream's callback, which takes the stream's lock.

**One unit for each stream.** As upstream does, each stream opens its own output unit, from its creation to its release, and iOS mixes them. Games through XAudio2 usually have one stream, the mastering voice's.

**Whether GitHub's macOS runners have an output device.** They do: in CI run 47517932467 of 2026-12-05, `system_profiler SPAudioDataType` on the `runtime` job's runner listed a default output device, "Speakers", with 2 channels. The harness does not depend on it, because its cases use the capture back end.

## 3. The endpoint and the buffers

**The endpoint.** With the RemoteIO and capture back ends the driver reports exactly one default render endpoint, "Paneport Audio", and no capture endpoint. Its mix format is 48 kHz, 2 channels (front left and front right), 32-bit floating point. RemoteIO converts from this format to the hardware's rate and layout, such as the 44.1 kHz of some Bluetooth headphones, so the endpoint never changes during a session.

**Buffer sizes.** Translation loads the CPU, so the buffers are larger than Wine's defaults (graphics_directx_to_metal.md KQ10):

| Size | Value | How to change it |
|---|---|---|
| The device period that `mmdevapi` reports | 20 ms, in place of Wine's 10 ms; the minimum period stays 10 ms | `PANEPORT_AUDIO_PERIOD_MS` in the session's environment, in milliseconds: 1 to 9 becomes 10, above 100 becomes 100, and anything else that is no positive number gives 20 |
| The stream's buffer | What the program asks for; never less than three periods, and for an event-driven stream in shared mode never less than 100 ms | The program's own request, above these floors |
| The session's preferred I/O buffer duration | 10 ms | The audio session's code in `Paneport.iOS` |
| The session's preferred sample rate | 48 kHz | The same |

**Who can set `PANEPORT_AUDIO_PERIOD_MS`.** The harness can, through a case's `environment`. A title cannot yet: its compatibility entry's `environment` takes only the keys on the schema's allow-list (C-0008 section 2), and that list is empty. A title would need the variable on the list, in `compat/schema/title.schema.json` and `CompatLists.EnvironmentKeys`, which is for M6.6 or whoever first needs it. By the code, it would then reach the driver: the app passes a title's `environment` to `pp_session_start`, and the fork puts the session's variables into the app process's environment, which the driver reads, and from which a Windows process takes its own.

**Why an event-driven stream has at least 100 ms.** `mmdevapi` gives such a stream three periods, 60 ms, when it asks for less, and FAudio, which XAudio2 uses, asks for 30 ms and fills the whole buffer at each event. In CI runs 47517932467 and 47524110022 of 2026-12-05 the XAudio2 tone came out 99 to 179 ms too long. In the second of them the excess was silence of whole periods that the driver had put in for want of samples, while the WASAPI tone, with 100 ms of buffer, passed. Two things emptied the buffer. The capture back end took up to three periods with no wait after a stall, which no device does; it no longer does. And the program's side was itself late: in each mode of that run one silence began at a pull 33 ms after the one before it, with the buffer not refilled in between. The floor is margin for that second cause, not a need that the runs have proven: they do not show how much margin a device needs. Since the floor came with the change of the capture back end's pacing, a run that passes cannot tell which of the two removed the silences. The floor adds up to 40 ms of latency to such a stream.

**Where the floor is set, and how to change it.** It is `VIRTUAL_LEAST_EVENT_BUFFER` in the fork's `dlls/winecoreaudio.drv/coreaudio.c`, in units of 100 ns; another value is a change of the fork. A program's request above the floor applies as it is, and without a change of the fork a `PANEPORT_AUDIO_PERIOD_MS` of 34 or more lifts the three periods above 100 ms. The device check judges the value, in L6 steps 8 and 9 ([the stage brief](stages/L6-2d-game.md)), and M6.6 tunes it for the test title.

If sound crackles under load on the device, the buffers grow (the brief's fallback), and M6.6 tunes them for the test title.

## 4. Interruptions, route changes and failures

**The path of an interruption.**

1. iOS posts `AVAudioSession.interruptionNotification`. The app's observer runs on, or moves to, the main thread.
2. When an interruption begins, the app calls `pp_audio_set_active(0)`.
3. The host keeps the value and, when it changed, calls the fork's audio handler on the main thread before the call returns.
4. The driver stops and disposes of every stream's output unit. The streams keep their state and their data: their buffers do not drain, so a program that waits for room waits.
5. When the interruption ends, the app activates the session again and calls `pp_audio_set_active(1)`.
6. The driver makes every stream's unit anew and starts it.

**Resuming.** The app resumes after every interruption that ends, whether or not the notification's options carry `shouldResume`: the sound is a running game's, which has no play button, and Apple's Human Interface Guidelines say that a game need not check before it resumes. An interruption may also never report its end, so the app tries again when it becomes active.

**A unit is made anew on each activation**, rather than started again. One path then covers an interruption, a reset of the media services, after which old units are dead although they may report that they run, and a unit that refuses to start. The streams' volumes are applied to the new unit.

**A reset of the media services** (`mediaServicesWereResetNotification`): the app sets the category again, activates the session and reports inactive and then active.

**Route changes**, such as plugging in or unplugging headphones. RemoteIO follows the route by itself, and the game keeps playing, also on the speaker after headphones are unplugged. If a route change stops a unit, the driver makes it anew when it next looks.

**When the driver looks.** While audio is active it looks at most once a second, at every stream's unit, and makes anew each that no longer runs or did not start. It looks from the period thread of an event-driven stream, and from the calls that read a stream's padding or position, so that a program that polls, as through DirectSound, is covered too.

**Failures.** A unit that cannot be made or started does not fail the program's stream: the program gets it, without sound, the driver logs the reason once through the bridge, and it tries again when it next looks and at each change to active. Until then the stream's buffer does not drain, as during an interruption. If the app cannot activate the audio session, as during a call, it logs it, reports audio inactive and starts the game anyway. It tries again when an interruption ends or the app becomes active, and the sound starts once that succeeds.

**A program that ends without releasing its audio**, as most games do through `ExitProcess`, and as every program does that `pp_session_stop` or `TerminateProcess` ends. In single-process mode the session's reaper releases its streams since S8.1.2 ([pseudo-processes.md](pseudo-processes.md) section 5.4). It stops their units when the process has ended for Windows, and frees the streams and their buffers when the process's last thread has left. So a launcher that ended before its game plays nothing on. If a thread never leaves, the streams stay, stopped. Before S8.1.2 such a unit went on pulling its buffer until the app reported audio inactive.

## 5. The audio session

The app configures the session when a game session or a console session starts, before `pp_session_start`:

- the category `playback`, mode `default`, with the option `mixWithOthers`: the game's sound mixes with the music or podcasts of other apps and does not stop them, and it plays although the Ring/Silent switch is on;
- the preferred sample rate and I/O buffer duration of section 3.

After the session stopped, the app first reports audio inactive, which stops every unit, and then deactivates it: iOS does not deactivate a session whose I/O runs. The units of an ended program have stopped by then (section 4); this is for one whose stop failed. The next session's start reports the state anew.

**Audio focus.** recelilious decided on 2026-12-05 that the game's sound mixes with other apps' audio rather than stop it. Their answer was "与其混音" ("mix with it"). Interruptions such as a call, Siri or an alarm still pause and resume the game's sound (section 4).

**The Ring/Silent switch.** recelilious decided on 2026-12-05 that the switch does not mute the game. Their answer was "不跟着静音" ("don't follow the silent switch"). So the category stays `playback`, as the brief has it: the game keeps sounding with the switch set to silent, and the volume buttons set its volume. `ambient` also mixes, but the switch mutes it.

## 6. `pp_audio_set_active` and the bridge

**The host API** is in `paneport/audio.h`: `pp_audio_set_active(uint8_t active)`, marked `[main]`. `active` is 0 or 1; any other value is refused with `PP_E_INVALID_ARGUMENT`. Audio is active when the host starts. A call with the value that is already in force changes nothing and calls no handler.

**The bridge rather than the fork's entry header.** C-0005 section 3 lists reading whether audio is active, and hearing of its changes, among what the fork does through the bridge. Version 6 of `paneport/wine_bridge.h` appends:

- `get_audio_active()`: 1 or 0, on any thread;
- `set_audio_handler(handler, user_data)`: the host calls the handler on its main thread, inside `pp_audio_set_active`, after each change. As with the display handler, `set_audio_handler` returns only once no call of the replaced handler runs, and fails with `PP_WINE_E_BUSY` from inside the handler. The handler stays registered when the session ends.

The driver registers its handler once, when the process creates its first stream, and then reads `get_audio_active` under its own lock before it starts a unit, so that a change that comes between the two is never lost.

## 7. XAudio2 and the SDL question

XAudio2 titles use Wine's built-in `xaudio2_*.dll`, which are built on the FAudio that Wine bundles as a PE library. The research says that FAudio needs SDL 3.2 or later (graphics_directx_to_metal.md KQ10); that is the standalone project's build. Wine builds its bundled copy with `FAUDIO_WIN32_PLATFORM`, which puts the samples out through WASAPI in shared, event-driven mode, with the format converted by `mmdevapi` where it differs. So XAudio2 needs no SDL and no change of the fork on iOS (S6.2.5), and the case `audio_xaudio2` runs the whole path.

## 8. The test program and the cases

**`tone.exe`** ([tests/win32](../../tests/win32/README.md)) prints the number of render and capture endpoints, whether the default render endpoint is listed, and its mix format. Then it plays a 440 Hz sine tone for 2 seconds in shared mode, event-driven, or through XAudio2 with `--xaudio2`. Through XAudio2 it waits a second after the voice has played its buffer before it releases the engine: XAudio2 means by that that it has mixed the buffer, and up to the stream's buffer of it still waits to be played, which releasing the engine cuts off. CI run 47525929881 lost the last 61 ms of the tone that way, with the 100 ms that the program waited before, on a runner whose pulls were mostly late. In WASAPI mode the program waits until the stream is empty. With `--leave` it ends its process halfway through the tone, without stopping or releasing anything, as most games end. With `--pattern` it writes a quarter of a second of known samples before the stream starts. `--seconds N` plays longer, for the check of an interruption on the device.

**The cases** run in the `runtime` job with the capture back end:

| Case | Program | Pass |
|---|---|---|
| `audio_pattern` | `tone.exe --pattern` | The capture holds exactly the pattern, value by value (S6.2.1) |
| `audio_wasapi` | `tone.exe` | Exit code 0, the endpoint lines of section 3 (S6.2.3), and the tone's checks |
| `audio_xaudio2` | `tone.exe --xaudio2` | The same, through XAudio2 (S6.2.5) |
| `audio_interrupted` | `tone.exe` | Once the capture holds half a second of sound, the harness reports audio inactive and, a second later, active; the tone's checks hold, and the pulls paused for at least 900 ms |
| `audio_late` | `tone.exe` | The output cannot start at first, because the folder of the capture file does not exist. The harness makes it once the driver logged the failure; the program gets its stream anyway, and the tone's checks hold |
| `smoke` | `smoke.exe --tone-seconds 2` | The tone's checks, in one session with the image, the gamepad script and the memory report (S6.0.1) |
| `audio_left` | `tone.exe --leave` | The program ends in the middle of the tone without releasing anything. Its stream ends with its process, so no pull comes after the session has ended |
| `kill_audio` | `proc_audio.exe kill harness` | The program plays the tone while its three children, which play silence, are terminated one after another. The tone's checks hold, and the stream of each child stops with its process, long before the program's own (S8.1.4) |

`x86_audio_wasapi` and `x86_audio_xaudio2` (S7.0.4) are the i686 twins of the cases of those names, with the same checks and expected output.

`audio_late` and `audio_left` show the driver's retry and what the app's end of a session relies on, with the capture back end; neither runs the iOS back end or the app's code.

**The harness's checks** (`tests/runtime/harness/audio_capture.c`) read the one stream of the capture that holds sound. The pattern's check compares the frames from the first that is not zero to the last. The tone's checks: from the first to the last sample that is not silent, the capture is within 50 ms of 2 seconds; its dominant frequency is within 1% of 440 Hz; and no silence in between is longer than 50 ms. The check of `kill_audio` looks at the other streams too: there is one for each child, and its last pull came at least 100 ms before the last pull of the stream with the tone.

**The host's test** (`tests/native/test_audio.c`) runs under `asan-ubsan` and `tsan` with a fake output as the handler: inactive stops it, active starts it again, repeated calls change nothing, and the calls that the rules refuse are refused.

## 9. Device check

None of these steps has run yet. In the device test build's console, with a JIT session:

1. Run `tone.exe` and `tone.exe --xaudio2`: each is audible and steady. With music from another app playing, both are heard.
2. Run `tone.exe --seconds 30` and interrupt it, for example with a phone call or a timer: the tone pauses and resumes.
3. Plug in or unplug headphones during the 30-second tone: it goes on.

## 10. Public material consulted

- Apple: [AVAudioSession](https://developer.apple.com/documentation/avfaudio/avaudiosession), [Handling audio interruptions](https://developer.apple.com/documentation/avfaudio/handling-audio-interruptions), [Responding to audio route changes](https://developer.apple.com/documentation/avfaudio/responding-to-audio-route-changes), [QA1749 on the media services reset](https://developer.apple.com/library/ios/qa/qa1749/_index.html), [kAudioUnitSubType_RemoteIO](https://developer.apple.com/documentation/audiotoolbox/kaudiounitsubtype_remoteio), [kAudioUnitSubType_HALOutput](https://developer.apple.com/documentation/audiotoolbox/kaudiounitsubtype_haloutput), and the Human Interface Guidelines on [playing audio](https://developer.apple.com/design/human-interface-guidelines/playing-audio).
- Microsoft: the documentation of [WASAPI](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi) and [XAudio2](https://learn.microsoft.com/en-us/windows/win32/xaudio2/xaudio2-introduction).
- Wine's sources in the fork: `dlls/winecoreaudio.drv` and `dlls/mmdevapi`.

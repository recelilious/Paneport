# Audio

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-05T11:55Z |

Back to the [design index](README.md).

This document describes stage M6.2 (see the [L6 brief](stages/L6-2d-game.md)): how Windows programs play sound on the iPhone. Wine's `winecoreaudio.drv` is ported to the iOS RemoteIO unit in the Wine fork, the app owns the audio session and the interruptions, and the host passes the fork whether audio is active. Audio capture, MIDI, media decoding, layouts beyond stereo and background audio are out of its scope.

Nothing here has run on a device. What only a device can show is **not yet verified on device** (C-0012 section 1 item 9).

**Status.** Draft. The parts of the Wine fork (sections 2 to 4 and 8) are designed from the L6 brief and the research and are checked against the fork's source when its work starts.

## 1. Parts

| Part | Where | What it does |
|---|---|---|
| Driver | `dlls/winecoreaudio.drv` of the fork | The endpoint, the streams and the output layer with its three back ends |
| Bridge, version 6 | `paneport/wine_bridge.h` | `get_audio_active` and `set_audio_handler`, through which the fork reads whether audio is active and hears of its changes (C-0005 section 3) |
| Audio API | `src/native/include/paneport/audio.h`, `src/native/host/audio.c` | `pp_audio_set_active` (C-0005 section 2) |
| Audio session | `src/Paneport.iOS/` | The category, the activation and the interruption observer |
| Test program | `tests/win32/programs/tone.c` | `tone.exe`, which lists the endpoints and plays a tone |
| Cases | `tests/runtime/` | The tone through WASAPI and XAudio2 into the capture back end |

## 2. The driver and its back ends

`winecoreaudio.drv` is the driver that Wine's `mmdevapi` loads on macOS. Its upstream form uses the CoreAudio HAL, which iOS does not have: it enumerates devices with `AudioObjectGetPropertyData` and opens each stream through `kAudioUnitSubType_HALOutput`. The driver gets an output layer with three back ends. Everything above the layer is the same for all of them: the streams, the render callback, the resampling and the `mmdevapi` surface.

| Back end | Where it is built | Endpoints | Output |
|---|---|---|---|
| RemoteIO | iOS | The one virtual device | `kAudioUnitSubType_RemoteIO` |
| HAL | macOS, for local runs on a Mac | Upstream's, one for each device | Upstream's `kAudioUnitSubType_HALOutput`, unchanged |
| Capture | The macOS build, which only the harness uses; never the iOS build | The one virtual device | A thread that pulls the render callback once for each period and writes what it gets to a file |

**Which back end a macOS build uses.** The capture back end is chosen only when the process environment holds `PANEPORT_AUDIO_CAPTURE`, with the path of the file to write. The harness sets it in its own process before the session starts. It is a variable of the host process, which a Windows program cannot set. Without it the driver is upstream's.

**The capture file.** It starts with the format (the sample rate, the channels, the bits and whether the samples are floating point) and holds the samples that the render callback delivered, from each start of a unit to its stop. A stream that is never started writes nothing. The harness reads it after the program ended.

**The render callback** runs on the system's audio thread. It only copies samples from the stream's lock-free buffer into the unit's buffer, applies the volumes, and fills with silence what the buffer does not hold. It takes no lock, allocates nothing, runs no guest code and never calls into .NET (C-0004 section 1).

**One unit for each stream.** As upstream does, each stream opens its own output unit, and iOS mixes them. Games through XAudio2 usually have one stream, the mastering voice's.

**Whether GitHub's macOS runners have an output device.** The harness does not depend on the answer, because its cases use the capture back end. The answer is recorded here once CI shows it.

## 3. The endpoint and the buffers

**The endpoint.** The RemoteIO and capture back ends report exactly one default render endpoint and no capture endpoint. Its mix format is 48 kHz, 2 channels (front left and front right), 32-bit floating point. RemoteIO converts from this format to the hardware's rate and layout, such as the 44.1 kHz of some Bluetooth headphones, so the endpoint never changes during a session.

**Buffer sizes.** Translation loads the CPU, so the buffers are larger than Wine's defaults (graphics_directx_to_metal.md KQ10):

| Size | Value | How to change it |
|---|---|---|
| The device period that `mmdevapi` reports | Set against the fork's source; see below | The environment variable `PANEPORT_AUDIO_PERIOD_MS` of the session, from a title's compatibility entry (C-0008) |
| The stream's buffer | What the program asks for, and never less than three periods | The program's own request |
| The session's preferred I/O buffer duration | 10 ms | The audio session's code in `Paneport.iOS` |
| The session's preferred sample rate | 48 kHz | The same |

The period's default and the variable's range are fixed once the fork's periods are read; the aim is 20 ms in place of Wine's 10 ms. If sound crackles under load on the device, the buffers grow (the brief's fallback), and M6.6 tunes them for the test title.

## 4. Interruptions, route changes and failures

**The path of an interruption.**

1. iOS posts `AVAudioSession.interruptionNotification`. The app's observer runs on, or moves to, the main thread.
2. When an interruption begins, the app calls `pp_audio_set_active(0)`.
3. The host keeps the value and, when it changed, calls the fork's audio handler on the main thread before the call returns.
4. The driver stops the output unit of every started stream. The streams keep their state and their data: their buffers do not drain, so a program that waits for room waits.
5. When the interruption ends, the app activates the session again and calls `pp_audio_set_active(1)`.
6. The driver makes each started stream's unit anew and starts it.

**Resuming.** The app resumes after every interruption that ends, whether or not the notification's options carry `shouldResume`: the sound is a running game's, which has no play button, and Apple's Human Interface Guidelines say that a game need not check before it resumes. An interruption may also never report its end, so the app tries again when it becomes active.

**A unit is made anew on each activation**, rather than started again. One path then covers an interruption, a reset of the media services, after which old units are dead although they may report that they run, and a unit that refuses to start. The streams' volumes are applied to the new unit.

**A reset of the media services** (`mediaServicesWereResetNotification`): the app sets the category again, activates the session and reports inactive and then active.

**Route changes**, such as plugging in or unplugging headphones. RemoteIO follows the route by itself, and the game keeps playing, also on the speaker after headphones are unplugged. If a route change stops a unit, the driver's period thread finds that a started stream's unit no longer runs, and makes it anew.

**Failures.** If a unit cannot be made or started after an interruption, the session goes on without sound: the driver logs the reason once through the bridge, and the game does not end. If the app cannot activate the audio session, it logs it and starts the game anyway.

## 5. The audio session

The app configures the session when a game session or a console session starts, before `pp_session_start`:

- the category `playback`, mode `default`, with the option `mixWithOthers`: the game's sound mixes with the music or podcasts of other apps and does not stop them, and it plays although the Ring/Silent switch is on;
- the preferred sample rate and I/O buffer duration of section 3.

After the session stopped, the app deactivates it.

**Audio focus.** recelilious decided on 2026-12-05 that the game's sound mixes with other apps' audio rather than stop it (their answer, given in Chinese, was "mix with it"). Interruptions such as a call, Siri or an alarm still pause and resume the game's sound (section 4).

**The category.** `playback` is the brief's. `ambient` also mixes, but the Ring/Silent switch mutes it. Whether the switch should mute the game is **pending recelilious's decision**; until then `playback` stands, which ignores the switch.

## 6. `pp_audio_set_active` and the bridge

**The host API** is in `paneport/audio.h`: `pp_audio_set_active(uint8_t active)`, marked `[main]`. `active` is 0 or 1; any other value is refused with `PP_E_INVALID_ARGUMENT`. Audio is active when the host starts. A call with the value that is already in force changes nothing and calls no handler.

**The bridge rather than the fork's entry header.** C-0005 section 3 lists reading whether audio is active, and hearing of its changes, among what the fork does through the bridge. Version 6 of `paneport/wine_bridge.h` appends:

- `get_audio_active()`: 1 or 0, on any thread;
- `set_audio_handler(handler, user_data)`: the host calls the handler on its main thread, inside `pp_audio_set_active`, after each change. As with the display handler, `set_audio_handler` returns only once no call of the replaced handler runs, and fails with `PP_WINE_E_BUSY` from inside the handler. The handler stays registered when the session ends.

The driver registers its handler once and then reads `get_audio_active` under its own lock before it starts a unit, so that a change that comes between the two is never lost.

## 7. XAudio2 and the SDL question

XAudio2 titles use Wine's built-in `xaudio2_*.dll`, which are built on the FAudio that Wine bundles as a PE library. The research says that FAudio needs SDL 3.2 or later (graphics_directx_to_metal.md KQ10); that is the standalone project's build. Wine's build of its bundled copy is expected to put the samples out through `mmdevapi` and to need no SDL, on iOS as on any system. **To be confirmed against the fork's source and the `tone.exe --xaudio2` case**, and recorded here (S6.2.5).

## 8. The test program and the cases

**`tone.exe`** ([tests/win32](../../tests/win32/README.md)) prints the number of render and capture endpoints, whether the default render endpoint is listed, and its mix format. Then it plays a 440 Hz sine tone for 2 seconds in shared mode, event-driven, or through XAudio2 with `--xaudio2`. With `--pattern` it writes a quarter of a second of known samples before the stream starts. `--seconds N` plays longer, for the check of an interruption on the device.

**The cases** run in the `runtime` job with the capture back end:

| Case | Program | Pass |
|---|---|---|
| `audio_pattern` | `tone.exe --pattern` | The capture holds exactly the pattern, value by value (S6.2.1) |
| `audio_wasapi` | `tone.exe` | Exit code 0, the endpoint lines of section 3 (S6.2.3), and the tone's checks |
| `audio_xaudio2` | `tone.exe --xaudio2` | The same, through XAudio2 (S6.2.5) |
| `audio_interrupted` | `tone.exe` | The harness reports audio inactive during the tone and active again a second later; the tone's checks hold |

**The tone's checks**, computed by the harness: from the first to the last sample that is not silent, the capture is within 50 ms of 2 seconds; its dominant frequency is within 1% of 440 Hz; and no silence in between is longer than 50 ms.

**The host's test** (`tests/native/test_audio.c`) runs under `asan-ubsan` and `tsan` with a fake output as the handler: inactive stops it, active starts it again, repeated calls change nothing, and the calls that the rules refuse are refused.

## 9. Device check

Not yet verified on device. In the device test build's console, with a JIT session:

1. Run `tone.exe` and `tone.exe --xaudio2`: each is audible and steady. With music from another app playing, both are heard.
2. Run `tone.exe --seconds 30` and interrupt it, for example with a phone call or a timer: the tone pauses and resumes.
3. Plug in or unplug headphones during the 30-second tone: it goes on.

## 10. Public material consulted

- Apple: [AVAudioSession](https://developer.apple.com/documentation/avfaudio/avaudiosession), [Handling audio interruptions](https://developer.apple.com/documentation/avfaudio/handling-audio-interruptions), [Responding to audio route changes](https://developer.apple.com/documentation/avfaudio/responding-to-audio-route-changes), [QA1749 on the media services reset](https://developer.apple.com/library/ios/qa/qa1749/_index.html), [kAudioUnitSubType_RemoteIO](https://developer.apple.com/documentation/audiotoolbox/kaudiounitsubtype_remoteio), [kAudioUnitSubType_HALOutput](https://developer.apple.com/documentation/audiotoolbox/kaudiounitsubtype_haloutput), and the Human Interface Guidelines on [playing audio](https://developer.apple.com/design/human-interface-guidelines/playing-audio).
- Microsoft: the documentation of [WASAPI](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi) and [XAudio2](https://learn.microsoft.com/en-us/windows/win32/xaudio2/xaudio2-introduction).
- Wine's sources in the fork: `dlls/winecoreaudio.drv` and `dlls/mmdevapi`.

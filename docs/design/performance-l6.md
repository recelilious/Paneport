# Performance of the L6 Test Game

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-26T06:32Z |

Back to the [design index](README.md).

This is the findings note of M6.6 ([L6 brief](stages/L6-2d-game.md#m66-performance-pass-for-the-test-game)): what the test game Gunbrella did on the iPhone, what it costs, and why its compatibility entry holds what it holds. **The game meets the phase 2 gate with every setting at its default.** The records are [2026-12-24](../evidence/2026-12-24-l6-2d-game.md) and [2026-12-26](../evidence/2026-12-26-l6-2d-game.md); both are from `iPhone18,1` with iOS 27.4.

## 1. Before and after

| Ten minutes on the phone | Median | 1% low | Highest thermal state |
|---|---|---|---|
| Before: `7776ad2d0af9`, 2026-12-24, limit of 60 fps | 59.8 fps | 29.4 fps | Serious |
| The same run until the phone got hot (5:43) | 60.0 fps | 57.6 fps | Fair |
| After: `864320c3dbce`, 2026-12-26, no limit | 60.0 fps | 58.3 fps | Fair |

- **Between the two runs** the limit of 30 fps for a hot phone gave way to caps in steps, which never go below the rate that a game holds by itself (S8.4.6, [memory.md](memory.md) section 4). The second run never got hot, so it does not show what they do at "serious". It passed because the phone stayed cooler, and why it did is not known.
- **The changes of M6.6 itself** were in both packages: the file lookup cache (S6.6.1), the translator options (S6.6.2), the graphics settings (S6.6.3) and the thread classes (S6.6.4). So the phone has no figures without them. On macOS a warm lookup is more than 100 times faster with the cache ([file-lookup-cache.md](file-lookup-cache.md)).

## 2. What the game costs

From the sessions of 2026-12-26 with the player standing still, in milliseconds of processor or graphics time per second ([L8 log](stages/L8-dock-alpha.md) of that day):

| | 60 fps | 30 fps |
|---|---|---|
| All processor time | 1262 | 792 |
| of it the game's busiest thread | 566 | 111 |
| of it the other game threads and the wineserver | 629 | 616 |
| Graphics | 159 | 80 |

- **Graphics take 159 ms of each second at 60 fps.** What that costs in heat, and what a lower resolution or MetalFX would gain, was not measured.
- **Half of the processor time does not follow the frames.** It is likely one thread that calls the wineserver without a rest. This is the first thing to repair for heat, and M8.4 looks for it. **Since 2026-12-31 it is gone:** Wine keeps a timer that one thread uses in the process, and the same scene takes 373 ms instead of 1262 on the phone ([L8 log](stages/L8-dock-alpha.md) of that day).
- **The busiest thread probably waits in a loop** for a part of each frame. On a PC the game was seen to do so. On the phone it was not seen; the two frame rates suggest it, with 9.4 ms per frame at 60 fps and 3.7 at 30.
- **The overlay costs less than 1 %** of the processor time while nothing on it is touched. With a stick circling, the app's own threads took 72 ms per second instead of 39, and graphics 205 instead of 159.

## 3. The entry's values

`compat/titles/local-gunbrella.json` (S6.6.5):

| Field | Value | Why |
|---|---|---|
| `id.exeSha256` | One hash | The program on the phone, as the import computed it and as every export names it. Another build of the game is not covered |
| `executable.path`, `architecture` | `Gunbrella.exe`, `x86_64` | The program that was imported and played |
| `drm.ceg` | `no` | CEG is Steam's, and this copy comes from GOG. The classification on the phone sets the other members of `drm` |
| `graphicsApi` | `d3d11` | The export shows a Direct3D 11 device with feature level 11_1 |
| `memoryEstimateMiB` | 1055 | The higher of two measurements, 1055 and 975 |
| `rating` | `untested` | Reports of a commit do not count (C-0008 section 3) |
| The report's `rating` | `playable` | Of the scale's words this fits best: it ran at full speed without a serious issue. It was played for ten minutes, not to its end |

**Left at the defaults, because the game meets the figures with them:** `jitPoolMiB` (48.1 MiB of generated code and 74.8 MiB of images in a pool of 512), `translator`, `graphics`, `environment` and `runtimes`.

## 4. Open

**M6.6 stays in progress for these measurements on the phone:**

- The figures before and after each change of M6.6, which take a package without the change.
- A first session with a cold shader cache: both runs had a warm one or do not say.
- The processor's features as iOS names them.
- The cost of a session's start for the launch check, which still counts 512 MiB ([memory.md](memory.md) section 6), and the app's own share of the footprint.
- Whether the game's folders are read more than they change, which decides what the file lookup cache gains ([file-lookup-cache.md](file-lookup-cache.md) section 4).

**M8.4 has these:**

- What the caps do at "serious", where this game's own 60 fps should hold.
- The load that does not follow the frames, and the names of the threads behind it.

<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport

> Run Windows programs on iPhone 17 Pro and iPhone 18 Pro, and launch the Windows games in your own Steam library through Steam.

**Status:** early development, with a first milestone: **on 2026-12-24 Paneport ran its first commercial Windows game on an iPhone.** The game is Gunbrella, a 64-bit Direct3D 11 game without DRM. On 2026-12-26 it passed the project's test for a 2D game: ten minutes of play on an iPhone 17 Pro with a median of 60 frames per second and a 1% low of 58. So the whole chain works on the phone: Wine, the translation of x86-64 code, Direct3D on Metal, sound, and the on-screen gamepad or a Bluetooth keyboard.

What is still missing:

- **Heat.** In an earlier measurement the phone got hot after six minutes. The app then held the game at 30 frames per second, which halved its speed. Now the app lowers the frame rate in steps and never below the rate that a game holds by itself. What that does on a hot phone has not been seen yet.
- **Steam.** On 2026-12-26 a first game from a Steam library ran on the phone, and the project's test for Steam downloads was passed. The sign-in and the download took place on the phone too. The game is Dusk City, a 64-bit game without DRM. It was played for 35 minutes, with a median of 80 frames per second in a measurement of ten minutes. The test also needed a 32-bit game or one with a fixed address. The free demo of Disjunction, a copy from GOG, is both, and it ran for almost three minutes on the same day. Its picture was stretched sideways, and that is not repaired yet. A game from Steam that belongs on the way through Steam's own software can now be tried without it: its page asks first and says when the game has copy protection and will most likely not open, and before each start Paneport checks that the program files are as Steam sent them. Nothing of this has run on the phone yet. A game that really needs Steam still waits for Valve's client, which Paneport cannot run yet.
- **Other games.** Three games have been tried, one of them a demo.

CI checks every change. The [records](docs/evidence/README.md) hold what was tested on the phone, and the [development plan](docs/design/development-plan.md) tracks every stage.

## The name

Paneport combines pane and port.

- **pane** stands for Windows, as in a window pane.
- **port** means porting, and also suggests portable and a harbor.

Pane sounds like pain, which fits how porting usually feels.

## What it is

A sideloaded iOS app built from four layers:

- **Windows compatibility layer:** an ARM64 build of upstream Wine, with the whole runtime inside one iOS process.
- **CPU translation:** dynamic translation of x86 and x86-64 machine code to ARM64, which needs JIT.
- **Graphics:** Direct3D calls translated to Metal.
- **Steam integration:** sign in to the user's own account, manage the library, and keep each game's Steam features and DRM working as intended. While Paneport cannot run Steam's own software, a game that needs it may be tried without Steam, if the user says so: the game then finds no Steam, its Steam features do not work, and no check is skipped or answered. A game with Steam's copy protection will most likely end at once, and the app says so before the start. This is built and has not run on the phone yet. A game that does not open without Steam still waits for Valve's client.

On the iPhone, the player's pages use Apple's own controls (UIKit), written in C# through .NET for iOS. The pages of developer mode and the desktop head use Avalonia. [C-0004](docs/contracts/C-0004-architecture-and-layout.md) and [C-0010](docs/contracts/C-0010-languages-and-style.md) record the technology choices.

## Requirements

- Developer Mode is enabled, and the app is signed with your own Apple ID and sideloaded.
- JIT is obtained by attaching a debugger.
- The app will not be published on the App Store.

## Quick start

The shell also runs on Windows, as a desktop head with sample data and a fake native host, for work on the user interface.

Prerequisites:

- The exact .NET 10 SDK version that [global.json](global.json) names. No other SDK stands in for it, so at the repository root `dotnet --version` prints that version, or reports that it is missing.
- Git.
- For an IDE, Visual Studio 2026 or Rider 2026.1 or later. Visual Studio 2022 cannot target .NET 10.

From the root of a clone, build, test, and run the desktop head:

```bash
dotnet build eng/ci.slnf -c Release
```

```bash
dotnet test eng/ci.slnf -c Release
```

```bash
dotnet run --project src/Paneport.Desktop
```

`eng/ci.slnf` is the solution filter that CI builds and tests. Without the iOS workload, always name it in `dotnet` commands and open it, not `Paneport.slnx`, in an IDE: a bare `dotnet build` at the root picks up `Paneport.slnx`, whose iOS project then fails with NETSDK1147. Do not run the `dotnet workload restore` that the SDK then suggests, because it ignores the pinned workload set. The last command opens a window titled Paneport on the Library page. Builds and test runs send usage data to Microsoft and Avalonia unless `DOTNET_CLI_TELEMETRY_OPTOUT`, `TESTINGPLATFORM_TELEMETRY_OPTOUT` and `AVALONIA_TELEMETRY_OPTOUT` are set to `1` ([solution-and-build.md](docs/design/solution-and-build.md) section 7). The iOS app head needs a macOS build host (C-0009 section 1): a Mac with Apple silicon, or the `ios` CI job, as [dev-environment.md](docs/design/dev-environment.md) describes. [CONTRIBUTING.md](CONTRIBUTING.md) lists the checks to run before a push.

## Contracts first

This project writes contracts before implementation. All contracts live in [docs/contracts](docs/contracts/README.md).

| Number | Title |
|---|---|
| [C-0001](docs/contracts/C-0001-project-charter.md) | Project charter |
| [C-0002](docs/contracts/C-0002-repository-and-commits.md) | Repository and commits |
| [C-0003](docs/contracts/C-0003-licensing.md) | Open-source licensing |
| [C-0004](docs/contracts/C-0004-architecture-and-layout.md) | Architecture, components and layout |
| [C-0005](docs/contracts/C-0005-native-host-interface.md) | Native runtime host interface |
| [C-0006](docs/contracts/C-0006-jit-request-protocol.md) | JIT request protocol |
| [C-0007](docs/contracts/C-0007-steam-integration.md) | Steam integration |
| [C-0008](docs/contracts/C-0008-compatibility-database.md) | Compatibility database |
| [C-0009](docs/contracts/C-0009-build-signing-release.md) | Build, signing and release |
| [C-0010](docs/contracts/C-0010-languages-and-style.md) | Languages and code style |
| [C-0011](docs/contracts/C-0011-testing-review-quality.md) | Testing, review and quality tools |
| [C-0012](docs/contracts/C-0012-acceptance-process.md) | Acceptance process |

## Development plan

Development is split into Large, Medium and Small stages that can each be verified. The plan, the stage map and one brief per Large stage are in [docs/design](docs/design/README.md).

## Research

The research behind the design, including the implementation roadmap, is in [docs/research](docs/research/README.md).

## License

Original code in this repository is released under the [MIT License](LICENSE). Upstream components such as Wine and DXMT keep their own licenses; see [C-0003](docs/contracts/C-0003-licensing.md).

## Disclaimer

This project is not affiliated with Microsoft, Valve or Apple. Windows, Steam and iPhone are trademarks of their respective owners.

This project does not distribute any games or any binaries from Microsoft, Valve or game publishers, and it does not bypass any DRM.

# Development Environment

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-31T02:56Z |

Back to the [design index](README.md).

This document records where each part of Paneport is built and how a machine is set up for it: the Windows workstation, the Mac that builds the iOS side, the CI job that stands in for that Mac, and the iPhone. It covers the toolchain pins that the iOS build needs and why they were chosen. Stage M1.1 wrote it (see the [L1 brief](stages/L1-app-on-iphone.md)). It builds on [solution-and-build.md](solution-and-build.md) and [repository-checks.md](repository-checks.md). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. The machines

| Machine | Builds and runs | Set up with |
|---|---|---|
| Windows workstation | The .NET libraries, the desktop head, the tests and the tools in `tools/` (C-0009 section 1) | The SDK that `global.json` pins and an IDE (section 3) |
| macOS build host | Paneport.iOS and the native host: everything that needs Xcode | A local Mac (section 4), or the `ios` and `native` CI jobs (section 5) |
| iPhone | Paneport, installed by a sideloading tool | Developer Mode and AltStore (section 6) |

There is no local Mac (decision D1 in [plan section 4.2](development-plan.md), 2026-10-29), so every Mac step runs in CI for now. The same script, `eng/mac/bootstrap.sh`, prepares both kinds of Mac, so a Mac that joins later needs nothing new.

## 2. The toolchain pins

C-0009 section 2 pins every tool of the iOS build. The pins form one chain: the SDK selects the workload sets it can install, the workload set fixes the iOS workload, the iOS workload accepts exactly one Xcode version, and only some runner images carry that Xcode.

| Pin | Value | Where it lives | Checked by |
|---|---|---|---|
| .NET SDK | 10.0.403 | `global.json` | `dotnet --version` (every run of `tools/CheckToolchain.cs`) |
| iOS workload set | 10.0.403, which installs the iOS workload 27.1.10018 | `eng/toolchain.json`, as `ios-workload-set` | `dotnet workload --version`, and the `ios` row of `dotnet workload list` (`--ios-workload`) |
| Xcode | 27.1 | `eng/toolchain.json`, as `xcode` | `xcodebuild -version` (`--xcode`) |
| macOS runner image | `xcode-27` | `eng/toolchain.json`, as `macos-runner-image` | The `runs-on` value of every macOS job in `.github/workflows/` (every run) |
| CMake | 4.4.5 | `eng/toolchain.json`, as `cmake`, with the SHA-256 of its macOS download | `cmake --version` (`--cmake`) |
| clang-format and clang-tidy | LLVM 23.1.5 | `eng/toolchain.json`, as `llvm`, with the SHA-256 of its macOS download | `clang-format --version` and `clang-tidy --version` (`--llvm`) |
| Build tools of the forks | Ninja 1.13.2, llvm-mingw 20261104, Meson 1.12.1, Python 3.14.10, GNU Bison 3.8.2 and flex 2.6.4 | `eng/toolchain.json`, one entry each; all but flex, which comes with Xcode, with the SHA-256 of a download | Each program's version (`--fork-tools`), as [forks.md](forks.md) section 6 says |
| FreeType | 2.15.0 | `eng/toolchain.json`, as `freetype`, a source release that `eng/mac/build-freetype.sh` builds, with its SHA-256 | The script checks the archive ([fonts.md](fonts.md)) |

CMake, the LLVM release and the build tools of the forks stand apart from that chain: they build and check the native host, whose compiler is Apple's clang from the pinned Xcode, and the forks, and each moves on its own, in a reviewed change ([repository-checks.md](repository-checks.md) section 5). The bootstrap installs them outside the repository (section 4).

**How the pair was found** (checked on 2026-10-31):

- SDK 10.0.403, released on 2026-10-25, is still the newest .NET 10 SDK ([releases.json](https://github.com/dotnet/core/blob/main/release-notes/10.0/releases.json)). Its matching workload set, 10.0.403, was published on the same day as version 10.403.0 of the package `Microsoft.NET.Workloads.10.0.400` ([NuGet](https://www.nuget.org/packages/Microsoft.NET.Workloads.10.0.400/10.403.0)). The repository that builds the workload sets pinned iOS 27.1.10018 from 2026-10-19 to 2026-10-30 ([Version.Details.xml at that time](https://github.com/dotnet/workload-versions/blob/316cdd3ba797b902bcbfbee2280ca714eb76447c/eng/Version.Details.xml)), and the `ios` job confirmed it: `dotnet workload install ios --version 10.0.403` installs manifest 27.1.10018/10.0.100.
- That answers the open question of M0.1 ([solution-and-build.md](solution-and-build.md) section 1): a workload set of the 10.0.400 band installs the iOS manifests that Microsoft publishes only for the 10.0.100 band. A workload set names each manifest with its band, as in `27.1.10018/10.0.100`.
- The release notes of iOS 27.1.10018 say that it requires Xcode 27.1, which requires macOS 26.6 or later ([dotnet/macios release](https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode27.1-10018)). Its build compares the major and minor version of the selected Xcode with 27.1 and stops with error E0191 on any other ([the check](https://github.com/dotnet/macios/blob/dotnet-10.0.1xx-xcode27.1-10018/dotnet/targets/Xamarin.Shared.Sdk.targets)). The pin here is exact, so a later Xcode 27.1.x also needs a reviewed change.
- The `macos-26` image carries Xcode 26.0.1 to 26.6 only ([its README](https://github.com/actions/runner-images/blob/main/images/macos/macos-26-arm64-Readme.md)). The `xcode-27` image runs macOS 27.0.1 on Apple silicon and carries Xcode 27.0, 27.1, which is its default, and a release candidate of 27.2. Its README, for the image of 2026-10-26, also lists SDK 10.0.403 ([its README](https://github.com/actions/runner-images/blob/main/images/macos/xcode-27-arm64-Readme.md)), so the brief's concern that the job must install the SDK itself no longer holds; the job still runs `actions/setup-dotnet`, which keeps it working when the image changes.
- GitHub's changelog calls the `xcode-27` image generally available since 2026-10-15 ([changelog](https://github.blog/changelog/2026-10-15-xcode-27-runner-image-generally-available)), while the list of images still marks it as a preview ([runner-images](https://github.com/actions/runner-images)). The pins follow the changelog. If GitHub withdraws the image, the fallback is an older workload set whose Xcode a `macos-*` image carries, such as 10.0.401 with Xcode 26.6; recelilious decides, because there is no local Mac.

**Why the workload set is not in `global.json`.** Version 1.0 of C-0009 put it there, and the SDK reads one key for it, `sdk.workloadVersion`. With SDK 10.0.403 and `"workloadVersion": "10.0.403"`, every build failed on the workstation, which has no workload set installed, also for projects that use no workload: `dotnet build` of Paneport.Core stopped with MSB4242, "Workload version 10.0.403, which was specified in global.json, was not found", and `dotnet run` of the tools stopped the same way. The pin would break the workstation and the `dotnet` and `checks` jobs, or make each of them install the workload set first. So the workload set is pinned in `eng/toolchain.json`, next to the Xcode version it needs, and the bootstrap installs it with `dotnet workload install ios --version`. C-0009 section 2 says so since version 1.1, which recelilious accepted on 2026-10-31.

**Changing the pins.** The four pins move together, in one reviewed change (C-0009 section 2):

1. Find the newest workload set for the SDK pin, and the iOS workload it names: its NuGet package, or the dotnet/macios release that names the workload set.
2. Read the Xcode version that the iOS workload requires in its release notes, and find a runner image that carries it. Check that the image's folder for that version, `/Applications/Xcode_<version>.app`, holds the final release and is no link to a release candidate or a beta: the bootstrap compares only the version number, and the `ios` job's Xcode step refuses such a link.
3. Update `eng/toolchain.json`, the `runs-on` value of the `ios` job, and the SDK pin if it moves. The lock file of Paneport.iOS names the iOS SDK version in its target framework (`net10.0-ios27.1`), so it changes with the workload: renew it as section 5 says.
4. Register any new tool under C-0003 first.

The next move is already visible: on 2026-10-30 the workload set repository took iOS 27.2.10000, for Xcode 27.2, into the next workload set.

## 3. Windows

- **SDK.** The version that `global.json` pins, from <https://dotnet.microsoft.com/download/dotnet/10.0>. `dotnet --version` at the repository root prints it.
- **IDE.** Visual Studio 2026, or Rider 2026.1 or later. Visual Studio 2022 17.14 cannot target `net10.0` (NETSDK1233, [dotnet/sdk#51678](https://github.com/dotnet/sdk/issues/51678)).
- **What builds here.** Everything in `eng/ci.slnf`: the libraries, the desktop head, the tests and the trimmed test app, and the tools. [solution-and-build.md](solution-and-build.md) and [CONTRIBUTING.md](../../CONTRIBUTING.md) list the commands.
- **Paneport.iOS.** It does not build on Windows alone, because Mono's ahead-of-time compiler for iOS and Apple's linker run only on macOS ([avalonia_ui_layer.md](../research/avalonia_ui_layer.md) section 2.2). Without the iOS workload:
  - Always name `eng/ci.slnf` in `dotnet build`, `dotnet test`, `dotnet restore` and `dotnet format`. A bare command at the repository root picks up `Paneport.slnx`, which holds Paneport.iOS, and fails with NETSDK1147.
  - Open `eng/ci.slnf` in an IDE rather than `Paneport.slnx`, which it cannot fully load.
  - Do not run the `dotnet workload restore` that the SDK then suggests: it installs workloads without regard to the pinned workload set.

  Installing the iOS workload on Windows lets the IDE load the project. It is the workstation owner's choice, and it is done with the pinned workload set, as the bootstrap does on a Mac.
- **Pair to Mac.** With a Mac on the network, Visual Studio 2026 builds the iOS project on it over SSH ([Pair to Mac](https://learn.microsoft.com/en-us/dotnet/maui/ios/pair-to-mac)). From the command line the same works with `dotnet build` or `dotnet publish` and the properties `ServerAddress`, `ServerUser`, `TcpPort` and `_DotNetRootRemoteDirectory` ([publishing from the command line](https://learn.microsoft.com/en-us/dotnet/maui/ios/deployment/publish-cli); [avalonia_ui_layer.md](../research/avalonia_ui_layer.md) section 3.2). The Mac needs the setup of section 4. Without a Mac, CI builds the app (section 5).

## 4. A local Mac

A Mac with Apple silicon and macOS 26.6 or later, which Xcode 27.1 requires.

1. Install Xcode 27.1 and select it: `sudo xcode-select --switch /Applications/Xcode.app`, or set `DEVELOPER_DIR` for one shell. A local Mac usually holds Xcode at `/Applications/Xcode.app`; the version-named folders such as `/Applications/Xcode_27.1.app` are how GitHub's runner images keep several releases side by side. Start Xcode once to accept its license and install its components.
2. Install the SDK that `global.json` pins. If it lives in a folder that only an administrator can write, such as the one the official installer uses, the bootstrap cannot install the workload into it; the script then says so and prints the exact command, with `--version` and `--configfile`, for the owner to run. Once the owner has run it, the bootstrap finds the pinned workload set and the `ios` workload in place and skips the install. An SDK installed for the user, as `dotnet-install.sh` does, avoids that.
3. From the repository root, run the bootstrap:

   ```bash
   eng/mac/bootstrap.sh
   ```

   It stops unless the Mac has Apple silicon, checks the SDK and Xcode against their pins with `tools/CheckToolchain.cs -- --xcode`, installs the iOS workload from the pinned workload set with the package source of `eng/nuget.config`, installs CMake, the LLVM release of clang-format and clang-tidy, and the build tools of the forks, and checks everything with `--xcode --ios-workload --cmake --llvm --fork-tools`. With `--ios` it prepares only the iOS build (the workload and CMake), with `--native` only the native checks (CMake and LLVM), and with `--forks` only the builds of the forks (CMake and the tools of [forks.md](forks.md) section 6); the options combine, as the CI jobs use them. The tools come from the downloads that `eng/toolchain.json` pins: each is checked against its SHA-256 before it is unpacked, into `~/Library/Caches/paneport-tools/<tool>-<version>/`, or under `PANEPORT_TOOLS_DIR` when that is set, which must be an absolute path, and a second run finds a finished install there and skips it. GNU Bison is built there from its source, once. The script ends by printing the `export PATH=...` line that puts the tools first on the PATH of the shell, and, with the forks, the `export LLVM_MINGW=...` line that names llvm-mingw's folder, which stays off the PATH. Every comparison happens in the tool, so the pins are read in one place. On any mismatch it exits non-zero after naming both versions and saying what to do. It never touches certificates, provisioning profiles or pairing files, and it changes no system setting. `dotnet workload install --version` does change that SDK installation: it switches it to workload-set update mode and pins its install command to the workload set ([workload sets](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-workload-sets)). For an SDK in a folder that an administrator owns, that holds for every user of the Mac.
4. Build the app:

   ```bash
   dotnet build src/Paneport.iOS/Paneport.iOS.csproj -c Release
   ```

   The result is `src/Paneport.iOS/bin/Release/net10.0-ios/ios-arm64/Paneport.iOS.app`, unsigned; it needs the host framework of the `ios-device` preset first (step 5). `tools/GenerateNotices.cs` places its third-party notices in it before signing, once the license texts that no package ships are fetched into `build/upstream/` as the `ios` job fetches them, with `eng/release/fetch-upstream-texts.sh` ([release-engineering.md](release-engineering.md) sections 1 and 3), and `eng/mac/sign-adhoc.sh`, `eng/mac/check-app.sh` and `eng/mac/package-ipa.sh` sign, check and package it as the `ios` job does, and section 6 says how to install it. With a development profile of one's own, `-p:EnableCodeSigning=true` lets the build sign it instead (C-0009 section 5).
5. Build and check the native host, with the bootstrap's `export PATH=...` line run in the shell. From `src/native`, `cmake --preset <name>` and `cmake --build --preset <name>` build a preset, and `ctest --preset asan-ubsan` and `ctest --preset tsan` run the tests; [repository-checks.md](repository-checks.md) section 8 lists the format, analysis, conformance and framework checks, and [native-host.md](native-host.md) section 10 the presets.
6. Build the forks, with both of the bootstrap's `export` lines run in the shell: fetch them as [forks.md](forks.md) section 5.2 says, then run `eng/mac/build-wine.sh`, `eng/mac/build-fex.sh`, `eng/mac/build-llvm.sh --platform macos` and `eng/mac/build-dxmt.sh`, in this order, as the `builds` job does.

## 5. CI only

The `ios` and `native` jobs in `.github/workflows/ci.yml` are the macOS build host while there is no local Mac. [The workflows' README](../../.github/workflows/README.md) lists their steps, and [repository-checks.md](repository-checks.md) section 6 describes them. The `native` job runs on every push and every pull request, like the jobs of Windows and Linux; it checks the format and the analysis of the native host, runs its CTest suite with both sanitizer presets, and runs `tests/Paneport.Interop.Tests` against the host test library. The rest of this section is about the `ios` job.

- **When it runs.** For every pull request, on every push to it (D7, 2026-11-01), and for every push to `main` (D7, 2026-11-04). C-0011 section 3 requires the job to pass on the last commit before a merge, and a job that runs only with a label would be skipped without it, which GitHub counts as passed. A build of `main` catches two pull requests that pass alone and break together, and commits made directly on `main`. A push to another branch skips the job, because the `pull_request` run of the same commit builds the merge result. C-0011 section 4 leaves the job's triggers to recelilious, and plan section 4.2 records the decision. A newer push cancels the job's run for the same pull request; each push to `main` gets a run of its own.
- **What it checks.** The job first selects the pinned Xcode through `DEVELOPER_DIR`, because the image's default can move past the pin. The bootstrap with the pinned Xcode passes, and the bootstrap against another Xcode on the image fails and names both versions. Both builds of the host framework pass `eng/mac/check-framework.sh`. The bootstrap's check of the build tools of the forks passes, and the same check with Xcode's Python first on the PATH and without llvm-mingw fails and names both. Both flavors of the app, Paneport.iOS and the device test flavor of `tests/device`, restore from their lock files and build for `ios-arm64` in Release without signing, and their formatting passes. `tools/GenerateNotices.cs` places the third-party notices in each app ([release-engineering.md](release-engineering.md)). Each app is then signed ad hoc, with no Apple identity, and `eng/mac/check-app.sh` checks its Info.plist, its executable, its host framework, its signatures and its entitlements; each is packaged as an `.ipa`, `tools/ScanPackage.cs` finds no provisioning profile, team identifier or application-identifier prefix in either, and each `.ipa` holds the notices ([ios-app-head.md](ios-app-head.md) section 11).
- **What it leaves.** Two `.ipa` files, the main app and the device test flavor, as the artifacts `Paneport-main-<commit>` and `Paneport-test-<commit>`, named by the pull request's commit, or on a push by the pushed commit, and only when every step before the upload passed. Both are ad-hoc-signed: the signature holds no Apple identity and embeds the entitlements that the sideloading tool requests when it re-signs the app (C-0009 sections 5 and 6). CI holds no Apple certificate or profile.
- **How long it takes.** Its first green run, on 2026-10-31, took 2 min 39 s: 40 s for the bootstrap, which installs the workload, 90 s for the Release build with full ahead-of-time compilation, and the rest for the checks and the upload. M1.2 added the two framework builds and CMake's download, M4.1 the build tools of the forks and their first targets, and M1.3 two full builds of the app, so the job now takes 16 to 18 minutes: 18 minutes on M1.3's pull request on 2026-11-15, and 16.5 minutes on `main` on 2026-11-16. recelilious kept D7 unchanged at that length on 2026-11-16 (plan section 4.2). Since then the job has taken in the runtime's packaging, the walk through the pages and their pictures, and the `runtime` and `builds` jobs have come beside it. On 2026-12-30 and 31 a whole run took 86 to 104 minutes, with 82 to 99 for `ios` and 72 to 79 for `runtime`. With steps that use all cores of the runner, and these two jobs in parts on more Macs (C-0011 1.14), it took 54 ([run 52903072719](https://github.com/recelilious/Paneport/actions/runs/52903072719), 2026-12-31): 51 for `pages`, 47 and 26 for the parts of `runtime`, 33 for `ios`, and 7 for `builds`, for which `runtime` and `ios` wait.
- **A lock file without a Mac.** Restoring Paneport.iOS or `tests/device` needs the iOS workload, so their lock files cannot be made on a workstation without it. The job makes it instead, because a locked restore writes a lock file that is missing. A lock file that is there but stale fails the restore with NU1004 and writes nothing, so a change that needs a new one, such as a new package or a new workload pin, goes like this:
  1. Delete `src/Paneport.iOS/packages.lock.json`, or `tests/device/packages.lock.json`, in the change, and push it to a pull request.
  2. The job's step "Check that no lock file was written" fails and prints the file that the restore wrote.
  3. Commit exactly that file and push again.

  On the commit without the file, the `checks` job fails once as well, because the license check rejects a project without a lock file. The lock file of M1.1, and the two of M1.3, were made this way.
- **Cost.** macOS runners are free while the repository is public (C-0011 section 4).

## 6. The iPhone

- **Device.** An iPhone 17 Pro, 17 Pro Max, 18 Pro or 18 Pro Max on iOS 26 or 27 (C-0001 section 2), with Developer Mode on, in Settings, Privacy & Security ([Apple](https://developer.apple.com/documentation/xcode/enabling-developer-mode-on-a-device)).
- **Free or paid account.** recelilious uses a free account (D2, 2026-10-29). A free account keeps at most three sideloaded apps active on a device, the sideloading tool among them, and its profiles expire after seven days, so the tool re-signs Paneport within a week. AltStore, StikDebug and Paneport already use the three apps, which is why the device test flavor shares the main app's bundle identifier (D12). A paid account removes the limit and gives one-year profiles.
- **Installing from Windows.** AltServer on Windows, which needs iTunes, and AltStore 2.2 or later on the iPhone re-sign Paneport with the user's own Apple ID and install it (C-0009 section 5). AltStore 2.2 states support for apps with the increased memory limit entitlement, which Paneport needs ([avalonia_ui_layer.md](../research/avalonia_ui_layer.md) section 2.2), and the re-signing profile provides `get-task-allow`. The install route below gives the steps.
- **Installing from a Mac.** Xcode, `xcrun devicectl device install app` or Apple Configurator, with a development profile of the user's own (C-0009 section 5). The CI `.ipa` is signed ad hoc and carries no provisioning profile (section 5), and iOS installs no such app as it is. So on a Mac it is first re-signed with the user's own development certificate and profile, or the app is built there with `-p:EnableCodeSigning=true` (section 4), before Xcode or `devicectl` installs it; AltStore and AltServer re-sign it themselves. The bootstrap signs nothing, and nothing from the user's account enters the repository. There is no local Mac (D1), so L1 installs from Windows.
- **Routes that are not supported yet.** SideStore 0.7.0 is reported to drop `increased-memory-limit` for free accounts ([SideStore issue 1616](https://github.com/SideStore/SideStore/issues/1616), open), and Sideloadly is untested. Neither is supported until a device test measures the memory limit after installing with it (C-0009 section 5, C-0012). AltServer's Sideload .ipa is not used either: on L1's first device run, on 2026-11-24, it installed Paneport without `increased-memory-limit`, in the code signature and in the profile alike, and the memory limit stayed somewhat over 3,000 MB.
- **JIT.** StikDebug, a pairing file and LocalDevVPN come with L3 (C-0006). On 2026-12-31 StikDebug's own guide named another app for the VPN, Clash Mi with a profile that StikDebug hands it ([README](https://github.com/StikDebug/StikDebug)). Our runs have used LocalDevVPN, and nobody has tried Paneport with Clash Mi yet.

**The install route from Windows (S1.0.2).** It comes from AltStore's documentation and the documents of M1.1 and M1.3, and L1's first device run, on 2026-11-24, settled its path: AltStore's My Apps keeps `increased-memory-limit`, and with Game Mode the memory limit rose above 8,000 MB, while AltServer's Sideload .ipa dropped the entitlement. recelilious keeps this route during development. L1's acceptance run, on 2026-11-30, used it in its second pass, and section 8 says what is still open. L2 and L6 install through the route recorded here ([L1 brief](stages/L1-app-on-iphone.md), S1.0.2).

| Item | Value |
|---|---|
| Tools | AltStore Classic 2.2 or later on the iPhone, the first release whose notes state support for sideloading apps with the increased memory limit entitlement, and AltServer for Windows. The newest releases on 2026-12-31 were AltStore 2.3.5 ([AltStore's own list](https://cdn.altstore.io/file/altstore/apps.json)) and AltServer 1.8.8, both of 2026-12-30. By AltStore's announcement they repair the sign-in with an Apple account, which had failed with the errors -20970 and -29004 since late December. The release notes come later than the releases: on that day they ended with 2.3.4 ([AltStore](https://faq.altstore.io/release-notes/altstore)) and 1.8.6 ([AltServer](https://faq.altstore.io/release-notes/altserver)). L1's acceptance run, on 2026-11-30, used AltStore 2.3.3. |
| Account | A free Apple account, which signs as a Personal Team (D2). Its Apple ID is entered only into iTunes, AltServer and AltStore, and never into this repository, a record or a chat. |
| Limits of the free account | Three active sideloaded apps, AltStore among them; ten App IDs, each held for a week; and profiles that expire after seven days ([activating apps](https://faq.altstore.io/altstore-classic/activating-apps), [App IDs](https://faq.altstore.io/altstore-classic/app-ids)). Both flavors share one bundle identifier, so they use one App ID and one app slot (D12). |

Once per Windows machine and iPhone, as AltStore's [guide for Windows](https://faq.altstore.io/altstore-classic/how-to-install-altstore-windows) describes:

1. Install iTunes from the Microsoft Store and sign in to it with the Apple ID. Until late 2026 the guide asked for iTunes and iCloud from Apple's website instead. It says now that iCloud is no longer needed.
2. Connect the iPhone by cable, unlock it, trust the computer, and turn on Wi-Fi sync for the iPhone in iTunes.
3. Start AltServer as administrator, and allow it on private networks when Windows asks.
4. From AltServer's icon in the notification area, choose Install AltStore and then the iPhone, and enter the Apple ID when AltServer asks for it.
5. On the iPhone, trust the developer in Settings, General, VPN & Device Management, and turn on Developer Mode in Settings, Privacy & Security, which iOS 16 and later need for apps signed this way; the iPhone restarts once.
6. In AltStore's settings, leave Randomize Bundle IDs off. AltStore 2.3.1 added it as an experiment; turned on, it would give the two flavors different bundle identifiers, and the test flavor would take a second app slot instead of replacing the main app (D12).

For each `.ipa` that an acceptance step installs:

1. The `ios` job of a pull request leaves two `.ipa` files (section 5). On the pull request's page, open the Checks tab and then the CI run triggered by `pull_request` (the one whose `ios` job ran; the push run of the same commit skips `ios` and has no artifacts), and download `Paneport-main-<commit>` or `Paneport-test-<commit>` from the artifacts listed on the run's summary page, which needs a signed-in GitHub account. Each artifact is a zip around the `.ipa`; unpack it. Take artifacts only from runs of a branch of this repository or of `main`: a pull request from someone else's fork builds that fork's code, so its artifacts are installed only after its diff has been read.
2. Install the `.ipa` from AltStore's My Apps tab, choosing it in the Files app, where iCloud Drive can bring it from Windows. AltStore re-signs the app with the Apple ID and installs it, and keeps `increased-memory-limit`, as AltStore 2.2's release notes state and L1's first device run confirmed.
3. Do not use AltServer's Sideload .ipa, which Shift and a click on AltServer's icon offer since AltServer 1.5 ([AltServer release notes](https://faq.altstore.io/release-notes/altserver)): on that run it installed the app without the entitlement, and the Entitlements row of Diagnostics read "absent in the code signature; absent in the profile".
4. Open Paneport. iOS asks to trust a developer once per certificate, and installing AltStore already did that; if iOS asks again, trust the developer in Settings, General, VPN & Device Management.

An app installed over another with the same bundle identifier replaces it and keeps its data and its keychain items. So the device test flavor replaces the main app, and installing the main app again replaces it back (D12).

**The seven-day re-sign.** The free account's profile expires seven days after an install or a refresh, and then the app no longer opens, while its data stays ([AltStore's getting started](https://faq.altstore.io/altstore-classic/your-altstore)). With its Background Refresh setting on, AltStore refreshes the apps it installed while AltServer runs on the same Wi-Fi network, and Refresh All in My Apps refreshes them at once ([AltServer](https://faq.altstore.io/altstore-classic/altserver)). An app sideloaded with AltServer's Sideload .ipa is not refreshed that way: AltServer's release notes say to install it again every seven days, which installing each new CI build over the previous one does as well.

**Without a computer.** Since AltStore 2.3, of 2026-09-14, the iPhone can install and refresh apps by itself once it is set up with a computer, which AltStore calls [Remote AltServer](https://faq.altstore.io/altstore-classic/remote-altservers). It needs Wi-Fi and LocalDevVPN. C-0009 section 5 does not name this route, and no record says which memory limit an app has that was installed this way.

**Never in a record.** What AltStore, AltServer, iTunes, iCloud and Settings show: the Apple ID, the developer's name under VPN & Device Management, the device's name, its UDID or serial number, and the re-signed bundle identifier. Never attach a screenshot of those apps, and never name the download path of an `.ipa` (C-0012 section 4). Paneport's own pages show none of these values ([ios-app-head.md](ios-app-head.md) section 8).

## 7. Never in the repository

- Certificates, provisioning profiles and pairing files, and any Apple ID, Steam account, password or token (C-0002 section 6). `.gitignore` keeps out their file types, and the personal-data check fails on them (repository-checks.md section 3). CI never holds an Apple-issued certificate or profile (C-0009 section 5).
- Paths and names of the developer's own machines. The documents name tools and folders relative to the repository or by their documented install locations.
- Hot Restart is not used (C-0009 section 1). Visual Studio 2026 does not support it, it needs a paid account, and it applies no custom entitlements, so it could not run Paneport ([Hot Restart](https://learn.microsoft.com/en-us/dotnet/maui/ios/hot-restart)).

## 8. Open items

- **The preview mark of `xcode-27`.** The image list still marks the image as a preview after GitHub's changelog announced it as generally available (section 2). If GitHub changes the image or its label, the pins move in a reviewed change.
- **The install route of section 6.** L1's device runs of 2026-11-24 and 2026-11-30 settled it: AltStore's My Apps. AltServer's version was not noted on either run; a later run through this route notes it, which completes S1.0.2.

## 9. Sources

Public material consulted (C-0001 section 6):

- AltStore's guides and release notes, linked in section 6, and the README of StikDebug, read on 2026-12-31.
- .NET 10 release metadata: <https://github.com/dotnet/core/blob/main/release-notes/10.0/releases.json>
- Workload sets, and `sdk.workloadVersion` in `global.json`: <https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-workload-sets>
- `dotnet workload install`: <https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-workload-install>
- The workload set 10.0.403: <https://www.nuget.org/packages/Microsoft.NET.Workloads.10.0.400/10.403.0>
- The manifests that the workload sets of .NET 10 pinned on 2026-10-27: <https://github.com/dotnet/workload-versions/blob/316cdd3ba797b902bcbfbee2280ca714eb76447c/eng/Version.Details.xml>
- iOS workload 27.1.10018 and its Xcode requirement: <https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode27.1-10018>
- The Xcode check of .NET for iOS, error E0191: <https://github.com/dotnet/macios/blob/dotnet-10.0.1xx-xcode27.1-10018/dotnet/targets/Xamarin.Shared.Sdk.targets>
- Build properties of .NET for iOS, among them `EnableCodeSigning`, `UseInterpreter` and `TrimMode`: <https://github.com/dotnet/macios/blob/dotnet-10.0.1xx-xcode27.1-10018/docs/building-apps/build-properties.md>
- Xcode 27.1 release notes: <https://developer.apple.com/documentation/xcode-release-notes/xcode-27_1-release-notes>
- GitHub-hosted runner images: <https://github.com/actions/runner-images>
- The `xcode-27` image: <https://github.com/actions/runner-images/blob/main/images/macos/xcode-27-arm64-Readme.md>
- The `macos-26` image: <https://github.com/actions/runner-images/blob/main/images/macos/macos-26-arm64-Readme.md>
- The `xcode-27` image announced as generally available: <https://github.blog/changelog/2026-10-15-xcode-27-runner-image-generally-available>
- Events that trigger workflows, among them `pull_request` and the merge result it checks out: <https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows>
- actions/upload-artifact: <https://github.com/actions/upload-artifact>
- Visual Studio 2022 and `net10.0`: <https://github.com/dotnet/sdk/issues/51678>
- Pair to Mac: <https://learn.microsoft.com/en-us/dotnet/maui/ios/pair-to-mac>
- Publishing an iOS app from the command line: <https://learn.microsoft.com/en-us/dotnet/maui/ios/deployment/publish-cli>
- Hot Restart: <https://learn.microsoft.com/en-us/dotnet/maui/ios/hot-restart>
- Developer Mode: <https://developer.apple.com/documentation/xcode/enabling-developer-mode-on-a-device>
- SideStore issue 1616: <https://github.com/SideStore/SideStore/issues/1616>
- AltStore's release notes, with 2.2's support for the increased memory limit entitlement and 2.3.1's Randomize Bundle IDs: <https://faq.altstore.io/release-notes/altstore>
- AltServer's release notes, with Sideload .ipa in version 1.5: <https://faq.altstore.io/release-notes/altserver>
- Installing AltStore from Windows, trusting the developer and Developer Mode: <https://faq.altstore.io/altstore-classic/how-to-install-altstore-windows>
- The free account's active apps and App IDs: <https://faq.altstore.io/altstore-classic/activating-apps> and <https://faq.altstore.io/altstore-classic/app-ids>
- Expiry, Background Refresh and Refresh All: <https://faq.altstore.io/altstore-classic/your-altstore> and <https://faq.altstore.io/altstore-classic/altserver>
- Research note `avalonia_ui_layer.md`, sections 2.2 and 3.2: [avalonia_ui_layer.md](../research/avalonia_ui_layer.md)
- Research note `ios_platform_constraints.md`, section 4: [ios_platform_constraints.md](../research/ios_platform_constraints.md)

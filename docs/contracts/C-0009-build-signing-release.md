# C-0009 Build, Signing and Release

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.6 |
| Date | 2026-12-15 |
| Owner | recelilious |

This contract defines the environments, the pinned toolchain, the build stages, the app bundle, signing and installation, and what a release contains.

## 1. Environments

| Environment | Used for |
|---|---|
| Windows 11 workstation | Writing code, .NET builds and tests, the Avalonia desktop head, signing and sideloading from Windows. |
| macOS build host | Native builds, linking and packaging the iOS app. A local Apple silicon Mac, or a GitHub-hosted macOS runner whose image has the Xcode version the pinned workload needs. |
| Test device | An iPhone 17 Pro, 17 Pro Max, 18 Pro or 18 Pro Max (C-0001 section 2) with Developer Mode enabled. |

Linking and packaging an iOS app needs macOS, because every official toolchain depends on Xcode. Hot Restart is not used.

## 2. Pinned toolchain

Every version below is recorded in the repository, and changing one is a reviewed change of its own. A tool in `tools/` checks the installed versions against the pins before a build.

| Tool | Where the pin lives |
|---|---|
| .NET 10 SDK | `global.json` |
| The iOS workload set: the workload set version that the iOS workload is installed from, such as `10.0.403` | `eng/toolchain.json`, installed with `dotnet workload install ios --version` and checked against `dotnet workload --version` |
| The Xcode version that workload set needs | `eng/toolchain.json`, checked against `xcodebuild -version` |
| llvm-mingw release | `eng/toolchain.json` |
| CMake, and the LLVM release of clang-format and clang-tidy | `eng/toolchain.json` |
| Build tools the forks need, such as Meson for DXMT | `eng/toolchain.json` |
| macOS runner image | `eng/toolchain.json` |
| gitleaks, lychee and the REUSE tool | `eng/toolchain.json` |
| NuGet packages | `Directory.Packages.props` (central package management) with lock files |
| Fork and upstream revisions | The commits recorded for the submodules in `external/` |

`global.json` does not name the workload set (`sdk.workloadVersion`), because the SDK then fails every build on a machine without that workload set, even for projects that use no workload. The macOS build host installs it from the pin in `eng/toolchain.json`.

The runtime libraries that llvm-mingw links into shipped binaries (the mingw-w64 runtime, libc++, libc++abi, libunwind and compiler-rt) are registered under C-0003 before the first Windows-side build.

## 3. Build stages

| Stage | Runs on | Produces |
|---|---|---|
| 1. Native, Mach-O side | macOS | The native host, and the Unix sides of the Wine and DXMT forks for `arm64-apple-ios`, as frameworks. |
| 2. Native, Windows side | macOS, with llvm-mingw | Wine's PE modules (ARM64EC, AArch64 and i386), FEX's emulation modules, DXMT's PE modules and the Dock host (x86-64). |
| 3. .NET app | macOS, through Pair to Mac or CI | The app on the Mono runtime with full ahead-of-time compilation. The interpreter stays off unless the phase 0 SteamKit2 gate shows it is needed (C-0012); then it is enabled only for the assemblies listed in `eng/toolchain.json`, for example `MtouchInterpreter=-all,protobuf-net`. |
| 4. Package | macOS | The `.ipa`. |
| 5. Sign and install | Windows or macOS | The app installed on the test device. |

Development builds may come from a local Mac. Release builds always come from the `release` CI workflow (C-0011 section 4).

## 4. App bundle

| Location in the bundle | Holds |
|---|---|
| `Frameworks/` | The native host and the Mach-O sides of the Wine and DXMT forks, as dynamic frameworks that a user can replace (C-0003 section 3). Each Unix module of the Wine fork is a framework of its own, named `wine_<module>.framework`, such as `wine_ntdll.framework`. |
| `wine/aarch64-windows/`, `wine/i386-windows/` | The PE modules of Wine, FEX and DXMT, as plain files that Wine's loader maps. The 64-bit modules are hybrid ARM64X files, which hold their ARM64 and ARM64EC code together, so there is no folder for ARM64EC alone. A user can replace them in the same way. |
| `wine/nls/` | Wine's NLS files: code pages, sort tables and normalization tables, which ntdll and the in-process wineserver read by name. |
| `wine/prefix-template/` | The template prefix: a folder tree that CI generates on the macOS harness for the same Wine revision as the bundled PE modules, with a fixed generic user name and no host name or absolute host path, and a version marker. The app copies it into `Library/Application Support/Paneport/prefixes/` (C-0004 section 4) on first launch, and again in part when a newer template ships. |
| `test-programs/` | Only in the device test flavor: the Windows test programs of `tests/win32/` and a list of their SHA-256 hashes. The main app holds none. |
| `dockhost/` | The Dock host. |
| `compat/` | The snapshot of the compatibility database (C-0008). |

- Every embedded framework is signed with the same identity as the app.
- `tools/CheckBundle.cs` checks each built app against `eng/bundle-layout.json`: every framework and PE module in its folder with its architecture, nothing missing or misplaced, test programs only in the device test flavor, and a template prefix free of host names and absolute host paths.
- The .NET bindings import the native host as `@rpath/paneport_host.framework/paneport_host`, and the framework is embedded with a `NativeReference` of kind `Framework`. The phase 1 gate checks on a device that this resolves under Mono; if it does not, the bindings use `__Internal`.
- Neither the bundle nor a release contains anything listed in C-0003 section 8 (Microsoft's Windows runtimes, Valve's client components, Wine Mono, Wine Gecko, game files), or anything C-0003 section 5 marks as under review, such as Apple's Metal Shader Converter, until its review is recorded. The MIT-licensed .NET runtime and .NET for iOS assemblies are part of the app and are listed in `THIRD_PARTY_NOTICES.md`.

**Entitlements**

| Entitlement | Rule |
|---|---|
| `get-task-allow` | Comes from the development provisioning profile when the app is signed. Needed for debugger-based JIT (C-0006). |
| `com.apple.developer.kernel.increased-memory-limit` | Declared explicitly in `Entitlements.plist`, because the .NET build does not copy it from the profile. |
| `com.apple.developer.kernel.extended-virtual-addressing` | Reported, but not confirmed by Apple, to need a paid developer account. Declared only when the build property `PaneportExtendedVirtualAddressing` is `true`. |

**Info.plist keys**

| Key | Value | Why |
|---|---|---|
| `LSApplicationCategoryType` | `public.app-category.games` | Identifies the app as a game. |
| `LSSupportsGameMode` | `true` | Apple's Game Mode opt-in on iOS 18.6 and later. A third party measured the memory limit rising from 6,144 MB to 8,192 MB once Game Mode was active. |
| `GCSupportsGameMode` | `true` | The Game Mode opt-in on iOS 18.0 to 18.5. |
| `CADisableMinimumFrameDurationOnPhone` | `true` | Allows 120 Hz presentation on ProMotion iPhones. |
| `UIFileSharingEnabled`, `LSSupportsOpeningDocumentsInPlace` | `true` | Lets the user import files through the Files app. |
| `BGTaskSchedulerPermittedIdentifiers` | The bundle identifier followed by `.*` | Required for the background download task (C-0007 section 4). A sideloading tool may add to the bundle identifier when it installs the app, so the app builds the task's identifier at run time from the installed bundle identifier, and Apple asks for an entry that ends with `.*` to cover the identifier of a continued processing task. |

The bundle identifier is chosen by recelilious.

## 5. Signing and installation

- Development builds are signed with an Apple Development certificate and a development profile. A free Personal Team works, with a re-sign every 7 days; a paid account adds a one-year profile.
- Installation goes through the Mac (Xcode, `devicectl` or Apple Configurator), or from Windows through AltServer with AltStore 2.2 or later, whose release notes state support for apps with the increased memory limit entitlement when it re-signs with the user's own Apple ID.
- SideStore 0.7.0 is reported to drop `increased-memory-limit` for free accounts (SideStore issue 1616, open and not confirmed by its maintainers), and Sideloadly is untested. Neither is a supported route until a device test measures the memory limit after installing with it (C-0012).
- Certificates, profiles and pairing files are never committed (C-0002 section 6). CI never holds or uses an Apple-issued certificate or profile.

## 6. Releases

- recelilious decides when to release, creates the `v<version>` tag on `main` and publishes the GitHub release. Claude prepares the release notes on a branch. The `release` workflow builds the `.ipa` and the source archives, generates the third-party notices, runs the scan, computes the checksums and attaches all of them to a draft release that recelilious publishes. The first public binary release waits for recelilious's decision on the repository's visibility (C-0002 section 1) and, where possible, for the professional license review that C-0003 recommends.
- Versions follow Semantic Versioning, starting at `0.1.0`. `CFBundleShortVersionString` carries only `MAJOR.MINOR.PATCH`, and `CFBundleVersion` is an integer that grows with every published build.
- Before tagging, every submodule revision in `external/` is pushed to its repository, and this repository and every fork are public.
- The `release` workflow builds the release from the tag on a GitHub-hosted macOS runner. The `.app` inside the `.ipa` is **ad-hoc signed**: each embedded framework with `codesign --force --sign -`, then the app with `codesign --force --sign - --entitlements Entitlements.plist`. Its entitlements are embedded, so the user's sideloading tool can read the ones it must request when it re-signs, and it carries no Apple identity and no provisioning profile.
- Native builds map source paths to relative ones. .NET builds set `ContinuousIntegrationBuild` with `Deterministic`, which maps source roots in compiler output. Release device builds are stripped of symbols. Before publishing, a tool in `tools/` scans the `.ipa` for provisioning profiles, team identifiers, UDIDs, ECIDs, serial numbers, e-mail addresses and local paths left by any build step, and fails if it finds any. Device model identifiers, such as those in the bundled `compat/` snapshot, are allowed.
- A GitHub release contains:
  - the ad-hoc-signed `.ipa`;
  - SHA-256 checksums;
  - `THIRD_PARTY_NOTICES.md` and the full license texts, generated from the register in C-0003 section 6 (they are also placed in the app bundle and are not committed to the repository);
  - source archives of this repository and of every fork at exactly the released revisions, and an archive of the exact corresponding source of each LGPL component that is neither this repository nor a fork, such as SteamKit2 (C-0003 section 3), with release notes that link to the tag, to each fork revision and to each such component's upstream commit, so the source of every LGPL component is offered from the same place as the `.ipa` (LGPL-2.1 section 6).
- CI makes the archive of each such component itself, with `git archive`, from the upstream's repository at the commit that the build used, and from each submodule whose files the archive holds, at the commit that the upstream's tree records. For a package, such as SteamKit2, that commit is the one of the upstream's release tag for the package's version, pinned in the repository; moving the pin is a reviewed change of its own, as for the pins of section 2, and when the package names the commit that it was built from, as SteamKit2's does, CI fails if the two differ. GitHub's generated archives of a tag are not used, because they are not guaranteed to stay byte-identical. `THIRD_PARTY_NOTICES.md` names each such commit and says where the archive is.
- The `ios` CI job uploads the same archives as artifacts of the run that builds the apps, kept as long as the apps, so that every build of the app that CI makes public offers the source of these components from the same place.
- Release acceptance follows C-0012 section 5.

## Proposed changes for 1.7

**Not yet accepted.** Version 1.6 above stays binding until recelilious approves these changes, together with C-0005 1.5, C-0010 1.4 and C-0012 1.2. They come from stage M10.1: from the survey of stage S10.1.1, [coreclr-signals.md](../design/coreclr-signals.md) sections 9 and 14 (pull request #136), and from stage S10.1.2, which words them.

Sections 2 to 4 name the .NET 10 SDK and Mono. The build moves to .NET 11 and CoreCLR in one change (stage M10.2, C-0010 section 1 as proposed for 1.4), and until then `main` builds with the .NET 10 SDK on Mono. Each change below therefore names both states, and `main` agrees with it before that change and after it. Item 2 can be accepted or dropped apart from the others.

1. **Section 2, the row ".NET 10 SDK".** Replace the tool with "The .NET SDK: a .NET 10 SDK while the app runs on Mono, and a .NET 11 SDK from the change that moves it to CoreCLR (C-0010 section 1)". The pin stays in `global.json`.
2. **Section 2, a row after the .NET SDK.** Add: "| While `global.json` pins a .NET 10 SDK: the .NET 11 runtime that the long run of the signal interplay suite uses on macOS, installed beside that SDK where that run happens | `eng/toolchain.json` |". The survey found that this run needs the .NET 11 runtime beside the pinned .NET 10 SDK, selected with `DOTNET_ROLL_FORWARD=LatestMajor`, which section 2 does not list today. The row goes when `global.json` pins a .NET 11 SDK. The tool of section 2 checks this pin only where that run happens, which is a job that runs on macOS or a local Mac; no other job or machine needs that runtime, and the check passes there without it. This item is accepted only after recelilious has answered question D1 of the L10 brief, whether a local Mac runs the long run before stage M10.2. It is dropped if that run moves to stage M10.2's verification, which has the .NET 11 SDK.
3. **Section 3, the row of stage 3, ".NET app".** Replace what it produces with "On Mono: the app with full ahead-of-time compilation. The interpreter stays off unless the phase 0 SteamKit2 gate shows it is needed (C-0012); then it is enabled only for the assemblies listed in `eng/toolchain.json`, for example `MtouchInterpreter=-all,protobuf-net`. On CoreCLR: the app compiled ahead of time in the way that .NET for iOS 11 uses by default for a Release build for the device, composite ReadyToRun, with the runtime's interpreter for code that is not precompiled. Mono's interpreter settings have no effect there, and the list of assemblies leaves `eng/toolchain.json`."
4. **Section 4, the item on the native host import.** Replace "The phase 1 gate checks on a device that this resolves under Mono; if it does not, the bindings use `__Internal`." with "The phase 1 gate checks on a device that this resolves under Mono, and the Runtime migration gate checks it again under CoreCLR (C-0012 section 3); on a runtime where it does not, the bindings use `__Internal`. The app's executable links the framework, so that the host's library is loaded before the .NET runtime starts (C-0005 section 4)."
5. **Change log.** On acceptance, set the version to 1.7 and the date to the day of acceptance, change the index row in the same way, and add a row for 1.7 with the notes "Accepted by recelilious, together with C-0005 1.5, C-0010 1.4 and C-0012 1.2. Comes from stage M10.1: the survey of stage S10.1.1, `docs/design/coreclr-signals.md` sections 9 and 14 (pull request #136), and the proposal of stage S10.1.2. Section 2 pins a .NET 10 SDK while the app runs on Mono and a .NET 11 SDK from the change that moves it to CoreCLR, and until then the .NET 11 runtime of the signal interplay suite's long run. Section 3 says what stage 3 produces on each runtime. Section 4 has the Runtime migration gate check the native host import under CoreCLR, and says that the executable links the host framework so that it is loaded before the runtime starts." If item 2 is dropped, its sentence leaves the notes.

Three things stay as they are. Stage M10.2 proposes two of them once its build shows them: which frameworks of the .NET runtime the `Frameworks/` folder of section 4 holds under CoreCLR, and the example of a workload set version in section 2. The third is in another contract: C-0003 section 3 says that SteamKit2 is compiled statically into the executable by .NET AOT, and item 3 has the CoreCLR build compile the app as composite ReadyToRun, which may put that code in a framework of its own. This proposal does not change C-0003. Its sentence stays true while the app runs on Mono, and stage S10.2.3 confirms on the CoreCLR build how SteamKit2 is compiled. If the sentence no longer holds there, that stage proposes the change to C-0003 section 3, for recelilious to approve before that build merges.

## Change log

| Version | Date | Notes |
|---|---|---|
| 0.1 | 2026-10-28 | First draft |
| 1.0 | 2026-10-28 | Accepted by recelilious |
| 1.1 | 2026-10-31 | Accepted by recelilious. Section 2 pins the iOS workload set in `eng/toolchain.json` instead of `global.json`, because `sdk.workloadVersion` in `global.json` makes every build fail on a machine without that workload set, even for projects that use no workload, as stage M1.1 found. |
| 1.2 | 2026-11-23 | Accepted by recelilious, together with C-0003 1.8. Comes from stage M2.3 and from recelilious's decision of 2026-11-22 on how the app offers the source of SteamKit2. Section 6 adds to each release an archive of the exact corresponding source of every LGPL component that is neither this repository nor a fork, which CI makes itself with `git archive` at the commit that the build used, for a package the commit of the upstream's release tag, pinned in the repository and checked against the commit that the package names. The `ios` CI job uploads the same archives beside its apps. |
| 1.3 | 2026-11-23 | Accepted by recelilious, together with C-0003 1.9, C-0004 1.2, C-0006 1.1 and C-0010 1.2. Comes from stage M3.1 and from recelilious's decision of 2026-11-23 that Paneport names StikDebug's built-in `universal.js` in its JIT request and writes no broker script of its own (C-0006 1.1). Section 4 drops `jit-broker/` from the app bundle. |
| 1.4 | 2026-11-27 | Accepted by recelilious. Comes from stage M4.4. Section 4 adds the bundle locations of the template prefix, `wine/prefix-template/`, and of the device test flavor's test programs, `test-programs/`, and the bundle check. |
| 1.5 | 2026-11-30 | Accepted by recelilious. Comes from stage M4.4. Section 4 drops `wine/arm64ec-windows/`, because the 64-bit PE modules are ARM64X files in `wine/aarch64-windows/`, adds `wine/nls/` for Wine's NLS files, and names the Wine frameworks `wine_<module>.framework`. |
| 1.6 | 2026-12-15 | Accepted by recelilious. Comes from stage M7.1. Section 4 sets the value of `BGTaskSchedulerPermittedIdentifiers` to the bundle identifier followed by `.*` instead of one fixed identifier, because a sideloading tool may add to the bundle identifier when it installs the app, the app builds the background download task's identifier from the installed bundle identifier, and Apple asks for an entry that ends with `.*` to cover the identifier of a continued processing task. |

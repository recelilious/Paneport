# Build and runtime migration: .NET 11 and CoreCLR

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-18T19:29Z |

Back to the [design index](README.md).

This document records stage M10.2 of the [L10 brief](stages/L10-coreclr-migration.md): the move of the solution to .NET 11 and of the iOS app from Mono to CoreCLR. It names the versions and settings and why, what changed in the build, the checks and the notices, the measurements beside the last Mono figures, and the sources (C-0001 section 6). Signals and threads under CoreCLR are in [coreclr-signals.md](coreclr-signals.md) and [signals.md](signals.md).

**Status of this text.** Sub-PRs A to E of M10.2 (toolchain, interop tests, Steam trimming, runtime line, and CI with the notices) are described as they are in the tree. What only a run on the iPhone can show is not written yet: each such place is marked **Filled after the device check** and is the work of sub-PR F. Nothing under such a mark is a result.

## 1. Versions

| Item | Before | After | Source |
|---|---|---|---|
| .NET SDK, `global.json` | 10.0.403 | 11.0.101, `rollForward` `disable` | .NET 11 `releases.json` (2026-12-08) |
| .NET runtime | 10.0 (Mono on iOS) | 11.0.1 | same |
| iOS workload set, `eng/toolchain.json` (`ios-workload-set`) | 10.0.403 | 11.0.101.1 (.NET for iOS 27.2.11078) | dotnet/macios release `dotnet-11.0.1xx-xcode27.2.11078` (2026-12-09) |
| Xcode, `eng/toolchain.json` (`xcode`) | 27.1 | 27.2 | that release; the Xcode 27.2 release notes |
| Runner image, `eng/toolchain.json` (`macos-runner-image`) | `xcode-27` | `xcode-27`, with `eng/mac/select-xcode.sh` choosing Xcode 27.2 | runner-images README for `xcode-27` (2026-12-16) |
| C# and target frameworks | 14, `net10.0` and `net10.0-ios` | 15 (`LangVersion` in `Directory.Build.props`), `net11.0` and `net11.0-ios` | C-0010 section 1 |
| Avalonia, `Directory.Packages.props` | 12.1.4 | 12.2.2; a `net11.0-ios` app uses its `net10.0-ios26.0` assets, since no release has `net11.0-ios` ones | nuget.org (2026-12-15); [dotnet11_ios_readiness.md](../research/dotnet11_ios_readiness.md) |
| Avalonia.BuildServices and MicroCom.Runtime (transitive) | 11.3.2 and 0.11.6 | 12.0.0 and 0.11.7 | `src/Paneport.iOS/packages.lock.json` |
| SteamKit2, protobuf-net, xunit.v3 | 4.0.0-Beta.2, 3.4.40, 3.2.2 | unchanged | recelilious, 2026-12-18; Avalonia.Headless.XUnit 12.2.2 needs xunit.v3 3.2.2 or later and below 4.0.0 |

Every .NET 11 release of .NET for iOS needs Xcode 27.2, so the SDK, the workload set and Xcode moved together; no pin keeps Xcode 27.1 ([dev-environment.md](dev-environment.md) section 2). The workload set stays in `eng/toolchain.json` and not in `global.json`, as C-0009 section 1.7 has it. The workstation keeps SDK 10.0.403 beside SDK 11.0.101, and `global.json` selects one per checkout.

## 2. Settings

- **Removed.**
  - `UseMonoRuntime`: true is NETSDK1242 on .NET 11.
  - `UseInterpreter`: the device build's false and the simulator build's true. CoreCLR warns and ignores it, and warnings are errors here.
  - The simulator build's `EnableAssemblyILStripping`.
  - The `Paneport.Interpreter` runtime option of the build stamp.
- **In effect by default, set nowhere.** Composite ReadyToRun in Release and partial in Debug; the runtime's interpreter for all code that is not precompiled; `DynamicCodeSupport` true. The SDK's own default turns trimming on for a device build.
- **Never set, because a CoreCLR build rejects them.** `PublishReadyToRunComposite=false`, `PublishTrimmed`, `RunAotCompilation`, `AotAssemblies`, and `MarshalManagedExceptionMode=UnwindNativeCode` (MX0185).
- **Kept.** `ios-arm64` for the device build and `iossimulator-arm64` for the simulator walk, iOS 26.0 as the oldest version (C-0001 section 2), the unsigned build and its ad-hoc signing afterwards, the simulator build's entitlements section in the test flavor's project (`MtouchExtraArgs --gcc_flags -sectcreate`), and the trimming hooks of section 6. `MtouchLink` is `SdkOnly` unless a build names its own, so that the simulator build is trimmed too.
- **The shared file.** `src/Paneport.iOS/AppHead.props` holds these for both flavors; the file-level comments there say why each is set.
- **Decided here.** **Filled after the device check:** whether `EnableCrashReport` stays false and `DOTNET_EnableDiagnostics` keeps its default (section 9).

## 3. The bundle on CoreCLR

A CoreCLR bundle differs from the Mono one in four ways, which the `ios` job's checks and the notices mapping follow:

- The runtime is a framework of its own, `Frameworks/libcoreclr.framework`, which the executable links as `@rpath/libcoreclr.framework/libcoreclr`. The runtime pack's native libraries come as `Frameworks/libSystem.*.framework`.
- The precompiled code of every assembly that the app ships is one composite ReadyToRun image in `Frameworks/<app>.r2r.framework` (`Paneport.iOS.r2r.framework` and `Paneport.DeviceTest.r2r.framework`). There is no `aot-instances.aotdata.arm64` and no per-assembly `.aotdata` file.
- The managed assemblies still ship at the bundle's root, because the runtime reads their metadata and runs the code that was not precompiled.
- .NET for iOS adds type map assemblies at the root, `_Microsoft.iOS.TypeMap.dll` and `_Microsoft.iOS.TypeMaps.dll`, `_Avalonia.iOS.TypeMap.dll`, and one for each flavor, `_Paneport.iOS.TypeMap.dll` and `_Paneport.DeviceTest.TypeMap.dll`.

| File or folder | Size on the device build |
|---|---|
| `Frameworks/libcoreclr.framework` | **Filled after the device check** (the table comes from the `ios` job's size report of the run that the device check uses) |
| `Frameworks/libSystem.*.framework` | same |
| `Frameworks/Paneport.iOS.r2r.framework` and `Frameworks/Paneport.DeviceTest.r2r.framework` | same |
| The type map assemblies | same |
| The managed assemblies at the root | same |
| The executable | same |

The size figures of dotnet/macios's `iOS-CoreCLR-R2R-size.txt` are the reference to compare with.

## 4. The runtime line

`RuntimeDescription` in `src/Paneport.Core/Diagnostics/RuntimeDescription.cs` reads `RuntimeInformation.FrameworkDescription`, which names Mono on Mono and reads ".NET" on CoreCLR, together with `Environment.Version`, and gives "CoreCLR 11.0.1". It names Mono only when the description starts with "Mono". It is for display only; nothing branches on the runtime. `BuildInfo` in the iOS head and the desktop head's stamp use it, and `tests/Paneport.Core.Tests/Diagnostics/RuntimeDescriptionTests.cs` covers it with fake descriptions. [ios-app-head.md](ios-app-head.md) section 6 describes the three lines of the build stamp (runtime, compilation, interpreter).

## 5. CI

- **The CoreCLR check.** `eng/mac/check-app.sh` tells a CoreCLR build by three facts: the executable links `@rpath/libcoreclr.framework/libcoreclr`, the bundle has `Frameworks/libcoreclr.framework/libcoreclr`, and it has exactly one `*.r2r.framework`. When all three hold it prints `Runtime: CoreCLR, <framework>`; each missing one is a problem that fails the check. It does not test for the absence of `mono_` symbols, because dotnet/macios's CoreCLR bridge defines `mono_*` functions in the executable.
- **Every job prints the SDK version that it used.** The line is `ok .NET SDK 11.0.101 from global.json`, which `tools/CheckToolchain.cs` prints, or `SDK: 11.0.101` where a step echoes `dotnet --version`. Run 50331205059 showed them as follows; no job needed a `dotnet --version` line added.

  | Job | Where the line comes from |
  |---|---|
  | `dotnet` | the toolchain step, `CheckToolchain` |
  | `checks` | the `--ci-tools` step, `CheckToolchain` |
  | `runtime` and `native` | the bootstrap's `CheckToolchain` |
  | `ios` | the bootstrap's `CheckToolchain`, and the step that shows the SDK, the workload set, Xcode and CMake |
  | `release` | through the bootstrap, as `ios` does; **filled after the dry run** |

- **The workflows' comments.** `ci.yml` and `release.yml` describe the Release build as composite ReadyToRun with the runtime's interpreter for code that is not precompiled (C-0009 section 3); neither carries a setting for it.
- **The 60-minute interplay run.** **Filled after the device check:** the summary and the run's link. The script is `eng/run-signal-interplay.sh`; its test app targets .NET 11.
- **The `ios` job's time.** See section 11. Since `main`'s retry of the simulator walk, which reached this branch with the merge of `main` at `9604c100`, the job's limit is 130 minutes and the walk step's 76 ([repository-checks.md](repository-checks.md) section 6, step 23).

## 6. Trimming and SteamKit2

- **What is trimmed.** Every iOS build is trimmed: .NET for iOS 11 trims a device build by default and not a simulator build on CoreCLR, whose default link mode there is `None`, so `AppHead.props` sets `MtouchLink` to `SdkOnly` when no build names one, and `eng/trimming/Substitutions.props` fails a build that the trimmer did not run for.
- **Hooks into the SDK's internals.** Each is an internal name of the SDK that a release may rename; each fails a build when it goes, or has a guard that does:
  - `_ILLinkSuppressions`, which passes the files of `eng/trimming/*.xml` to the trimmer (a rename brings the 127 warnings back).
  - `_ComputeManagedAssemblyToLink`, where `eng/trimming/KeepAvaloniaIOSWhole.props` keeps Avalonia.iOS whole (`TrimMode=copy`). A guard, `PaneportCheckKeepAvaloniaIOSWhole`, errors when the trimmer runs and the hook did not, and the `dotnet` job plants each failure ([repository-checks.md](repository-checks.md) section 7). The `ios` job's build log of each flavor shows whether the guard ran in a real build; CI does not search it.
  - `_DefaultValueAttributeSupport`, the switch for `DefaultValueAttribute` ([steam-service.md](steam-service.md) section 10).
  - `_NativeExecutableFrameworks` and the target `_ComputeLinkNativeExecutableInputs`, from which `PaneportDropDiskArbitration` removes the framework that SteamKit2's macOS provider names.
  - The file and line of each at .NET for iOS 27.2.11078 and runtime 11.0.1 are not recorded here: the iOS targets are not in the repository, and no local Mac reads them.
- **The trimming list.** `eng/trimming/` keeps its 127 entries. The publish of `tests/Paneport.TrimTest` on SDK 11.0.101 and Avalonia 12.2.2 reports no warning outside the list, uses every entry except the two IL2045 entries that only the iOS build uses, and reports three unused suppressions of the SDK's own assemblies, which are not ours to remove ([eng/trimming/README.md](../../eng/trimming/README.md)).
- **Where SteamKit2's code is.** In the composite image in `Frameworks/<app>.r2r.framework`; `SteamKit2.dll` ships at the bundle's root ([steam-service.md](steam-service.md) section 10). The image's content is shown only by a sample on the device. **Filled after the device check:** whether the sample names SteamKit2's own symbols.
- **The C-0003 change.** The LGPL's relinking argument for SteamKit2 does not depend on where its code is, and the change of C-0003 section 3 that words it for the composite image is a proposal that awaits review ([steam-service.md](steam-service.md) section 10).
- **The interpreter list.** There is none: `eng/toolchain.json` lists no assembly, and the build sets no interpreter property.

## 7. Interop

The crash-chaining call and its binding are gone (C-0005 section 4, "What each runtime needs at start"), and the bindings import no function of the runtime ([interop.md](interop.md) section 2). The tests of `tests/Paneport.Interop.Tests` that cover what C-0005 section 1 forbids, all on CoreCLR on macOS:

- `AnExceptionInAHandlerIsCaughtAndReported`, `AnExceptionInTheLogHandlerIsCaughtAndReported` and `AnExceptionInTheFailureHandlerIsSwallowed`: no managed exception reaches the host from an event handler, a log handler or the failure handler itself.
- `AReadThroughANullPointerThrowsANullReferenceException` (`ManagedFaultTests`): the signal gate's read through null becomes a `NullReferenceException` at the offsets that the documentation allows.
- The conformance, binding and interplay tests run unchanged.

C-0005 1.6 (accepted on 2026-12-21, after this document was first written) added to section 4 the rule "The host holds the uncaught-exception handler", marked for both runtimes. Its implementation was not on `main` when `main` was merged into this branch at `9604c100`, so the branch does not have it either; it is not part of M10.2 and reaches the branch only through a later merge of `main`.

**Filled after the device check:** how the host import `@rpath/paneport_host.framework/paneport_host` resolved on the device under CoreCLR, and whether the fallback `__Internal` of C-0009 section 4 was needed.

## 8. Notices and the package scan

`eng/release/bundle-components.json` maps the new bundle ([release-engineering.md](release-engineering.md) section 5):

- **The main executable.** Its `paths` are `Frameworks/*.r2r.framework/**`: the composite image holds the code of the whole app, so it counts as part of the main executable, with the same components (Paneport, the .NET runtime, .NET for iOS) and those of every package in the lock file. The LGPL rule of C-0003 section 3 runs over that one list, and SteamKit2 is the one static LGPL component allowed.
- **New rules.** `Frameworks/libcoreclr.framework/**` and `Frameworks/libSystem.*.framework/**` map to the .NET runtime; `_Microsoft.iOS.TypeMap*.dll` to .NET for iOS; `_Avalonia.iOS.TypeMap.dll` to Avalonia and .NET for iOS, because the build generates it from Avalonia.iOS's types; `_Paneport.*.TypeMap.dll` and `compat/titles/**`, the bundled compatibility data that the `ios` job reported as unattributed, to Paneport.
- **Gone.** `aot-instances.aotdata.*` and every "and its ahead-of-time data" phrase.
- **The upstream texts.** Avalonia's texts moved from the commit of 12.1.4 to `544998ee`, the commit of 12.2.2; only `BiDiAlgorithm.cs` changed its hash. XamlX's `LICENSE` moved to `f28a1415` and Avalonia.BuildServices' to `685c3525`, the commit that its 12.0.0 nuspec names, with their hashes unchanged. The hashes were computed from the files at the new commits through the GitHub API, without saving a file, and the method reproduced the old `BiDiAlgorithm.cs` hash first. The `ios` job's `fetch-upstream-texts.sh` checks them again.
- **The scan of 12.1.4 to 12.2.2.** The compare view returns at most 300 files, so the two commits' file trees were compared as well. No license, notice or third-party file was added. The new sentence-break files come from the Unicode Character Database, whose License V3 text already ships. The new font-table files under `Fonts/Tables` and `CompositionHitTestAabbTree.cs` carry no provenance header, and nothing shows whether they are ported code. **Open:** a person may look at them.
- **The allow-list.** `eng/release/scan-allowlist.json` already cited v11.0.1 for its reasons; its rows follow the strict output of the `ios` job, which **filled after the dry run** confirms.
- **The dry run.** **Filled after the dry run:** the tag, the run, the assets against C-0009 section 6, and the notices' list of the .NET runtime and .NET for iOS.

## 9. Decisions on runtime settings

**Filled after the device check:** `EnableCrashReport` and `DOTNET_EnableDiagnostics` with the device evidence; open questions 4, 6 and 7 of [coreclr-signals.md](coreclr-signals.md) section 15 (question 7 included), each with the run that settled it.

## 10. Known defects

| Defect | Last known status (2026-12-09) | Effect on Paneport |
|---|---|---|
| dotnet/runtime 136472 (GC hole in an interpreted stub) | backport PR 136643 merged 2026-11-16 | **Filled after the device check** |
| dotnet/runtime 138870 (garbage upper bits, interpreter to ReadyToRun, arm64) | closed 2026-12-08; backport not confirmed merged | **Filled after the device check** |
| dotnet/runtime 137837 (launch kill on device) | open on 2026-12-09 | **Filled after the device check** |
| dotnet/macios 26269 (NaN layer position) | closed 2026-08-24 | **Filled after the device check** |

The statuses come from [dotnet11_ios_readiness.md](../research/dotnet11_ios_readiness.md); the last column is for the device check.

## 11. Measurements

| Measure | Mono (last figure) | CoreCLR |
|---|---|---|
| `.ipa` artifact, main and test | 159,605,108 and 161,849,506 bytes (main `bdd50c91`, run 50168999334, 2026-12-17) | **Filled after the device check** |
| Cold start | not recorded | **Filled after the device check** |
| Idle footprint | 165 MB ([L1 evidence](../evidence/2026-11-30-l1-app-on-iphone.md), 2026-11-30) | **Filled after the device check** |
| Peak footprint: signal gate and Steam gate | 233 MB ([L2 signal dispatcher](../evidence/2026-12-05-l2-signal-dispatcher.md)) and 209 MB ([L2 SteamKit2](../evidence/2026-12-05-l2-steamkit2.md)), 2026-12-05 | **Filled after the device check** |
| Steam saved sign-in and manifest download | 5.5 s and 3.4 s ([L2 SteamKit2 evidence](../evidence/2026-12-05-l2-steamkit2.md), 2026-12-05) | **Filled after the device check** |
| `ios` job | 43 to 59 minutes (2026-12-17) | **Filled after the device check** |

The Mono figures are the sizes of the artifacts that the run uploaded, as GitHub lists them.

## 12. Open items

- The four-hour run, and open questions 4 and 5 of [coreclr-signals.md](coreclr-signals.md), belong to L10's integration session.
- If the footprint or the start time changed, a follow-up proposes a new budget for M6.3. **Filled after the device check.**
- Contract sentences about Mono and full ahead-of-time compilation (C-0009 sections 1 and 3, and C-0003 section 3's statement that SteamKit2 is compiled statically into the executable) stay until a contract change after the Runtime migration gate; this stage changes no contract. The release notes' template, which is not a contract, no longer says that the app runs on Mono.
- The file and line of each SDK hook (section 6) at the released versions.
- The code that carries out the rules that C-0005 section 4 marks for Mono stays on this branch: `detect_runtime` in `src/native/host/signals/signal_install.c`, the Mono branch of `SignalGate`, `CrashChainingState`, and their tests. By recelilious's decision of 2026-12-21, M10.2 removes only the call into Mono and the Mono build settings, and S10.0.1 removes that code after the Runtime migration gate has passed and C-0005 has been changed ([L10 brief](stages/L10-coreclr-migration.md), M10.2, "Done when").

## 13. Sources

- The breaking change "CoreCLR replaces Mono" on mobile (updated 2026-12-11): <https://learn.microsoft.com/en-us/dotnet/core/compatibility/maui/11/mobile-runtime-replacement>
- What's new in .NET MAUI for .NET 11 (2026-12-07): <https://learn.microsoft.com/en-us/dotnet/maui/whats-new/dotnet-11>
- .NET for iOS build properties: <https://learn.microsoft.com/en-us/dotnet/ios/building-apps/build-properties>
- dotnet/macios, release `dotnet-11.0.1xx-xcode27.2.11078` (2026-12-09) and its build properties, size file and `runtime/coreclr-bridge.m`: <https://github.com/dotnet/macios/releases>
- dotnet/core, the .NET 11 releases list: <https://github.com/dotnet/core/blob/main/release-notes/11.0/releases.json>
- The `xcode-27` runner image: <https://github.com/actions/runner-images/blob/main/images/macos/xcode-27-arm64-Readme.md>
- Avalonia 12.2.2, the commit `544998ee` and its release notes: <https://github.com/AvaloniaUI/Avalonia/releases/tag/12.2.2>
- The repository's own notes: [dotnet11_ios_readiness.md](../research/dotnet11_ios_readiness.md), [coreclr-signals.md](coreclr-signals.md) section 16.

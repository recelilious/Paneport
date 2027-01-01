# Research

This folder holds the research behind Paneport: an implementation roadmap and fifteen research notes. Claude (Anthropic) produced them between October 2026 and January 2027, working as AI research agents for the project. They are published as a snapshot for anyone who finds them useful, not as maintained documents. The binding project rules are the [contracts](../contracts/README.md); this research is not binding.

## Reading guide

- **Start with the roadmap.** It turns the notes into one plan and is the shortest way in.
- **The notes are raw research.** They were written for the agent that compiled the roadmap, so some of them contain remarks addressed to "the report writer".
- **Check before relying on a claim.** Every claim carries a date and a source link, and facts about iOS, emulators and Steam change quickly.
- **Heed the tag [product source].** Since 2026-12-22 it marks lines that rest on a source or configuration file of an existing product in the roadmap, [roadmap-2026-10.md](roadmap-2026-10.md), and in five notes: [steam_launch_single_process.md](steam_launch_single_process.md), [process_and_memory_model.md](process_and_memory_model.md), [avalonia_ui_layer.md](avalonia_ui_layer.md), [wine_on_ios.md](wine_on_ios.md) and [steam_integration.md](steam_integration.md). Such lines are no basis for code, for a design or for an interface record, and the notice at the top of each of these files says who may not read them. A line without the tag is not proven free of such content.
- **The roadmap's marks.** It links one source file of an existing product and otherwise repeats lines that are marked in the notes, so most of its tags read "no link". It was marked in a change of its own, because roadmap files go through normal review ([C-0012](../contracts/C-0012-acceptance-process.md) section 2).
- **What changed before publishing.** References to the project owner were made neutral and an author and timestamp header was added. Nothing else in the notes was edited.

## Files

All timestamps are UTC.

| File | Timestamp | What it covers |
|---|---|---|
| [roadmap-2026-10.md](roadmap-2026-10.md) | 2026-10-27T14:01Z | The implementation roadmap: architecture, layer choices, phased milestones with acceptance criteria, key risks, build and signing, performance, and the Steam compliance path |
| [ios_platform_constraints.md](ios_platform_constraints.md) | 2026-10-27T07:27Z | What iOS 26 and 27 allow a sideloaded app: JIT under TXM, memory entitlements, 16 KB pages, the ban on child processes, the hypervisor, signing and distribution |
| [x86_to_arm_translation.md](x86_to_arm_translation.md) | 2026-10-27T07:28Z | x86 and x86-64 to ARM64 translators (FEX-Emu, Box64, QEMU, Hangover), how they fit Wine on Apple silicon, and the performance to expect |
| [steam_integration.md](steam_integration.md) | 2026-10-27T07:30Z | Steam integration options: the real client under Wine, protocol libraries such as SteamKit2, the steam_api contract, and the legal tiers |
| [precedents_and_ux_layer.md](precedents_and_ux_layer.md) | 2026-10-27T07:32Z | Prior art on iOS, Android and Apple silicon, plus the iOS-side layer: controllers, touch controls, display, storage and distribution |
| [wine_on_ios.md](wine_on_ios.md) | 2026-10-27T07:33Z | Running Wine inside one iOS app: where Wine's architecture conflicts with iOS, upstream Darwin ARM64 status, the display driver, components and LGPL obligations |
| [graphics_directx_to_metal.md](graphics_directx_to_metal.md) | 2026-10-27T07:35Z | Direct3D 9 to 12 and OpenGL on Metal: MoltenVK, DXVK, DXMT, D3DMetal, vkd3d-proton, shader pipelines, presentation and audio |
| [steam_launch_single_process.md](steam_launch_single_process.md) | 2026-10-27T13:01Z | Launching Steam games from a single iOS process so that steam_api and Steam DRM work: ranked architectures and their legal tiers |
| [process_and_memory_model.md](process_and_memory_model.md) | 2026-10-27T13:10Z | Hosting many Windows processes in one iOS process, extra processes through app extensions, and measured memory ceilings |
| [avalonia_ui_layer.md](avalonia_ui_layer.md) | 2026-10-27T13:21Z | Avalonia and .NET as the UI shell: rendering and overlays on iOS, the .NET iOS toolchain, SteamKit2 under AOT, and a framework comparison, with each key claim checked by an independent verifier |
| [dotnet11_ios_readiness.md](dotnet11_ios_readiness.md) | 2026-12-18T02:19Z | Whether stage M10.2 can start: .NET 11 and Avalonia 12.2 iOS assets, the Xcode 27.2 and runner change, CoreCLR defaults on iOS, known runtime defects, and the SteamKit2 and protobuf-net pins |
| [fex_code_cache_and_jit_pool.md](fex_code_cache_and_jit_pool.md) | 2026-12-19T05:30Z | FEX's two on-disk code caches against the JIT pool rules of C-0006, from the fork's sources: what fits, what would have to change, what it could save, the risks and a recommendation, with each statement marked as read or inferred |
| [upstream_fixes_2026-12.md](upstream_fixes_2026-12.md) | 2026-12-23T12:49Z | Which repairs of Wine, FEX-Emu and DXMT the project's forks lack since their bases of October and November 2026: what to take now, with the next pin or with a stage, what is not needed, and what speaks for and against a new base of each fork |
| [web_engine_games_2027-01.md](web_engine_games_2027-01.md) | 2027-01-01T05:40Z | Whether games that are web pages in a browser engine (NW.js, Electron) can run in the app: what each engine version reserves and starts, what the phone has, how the picture gets to the screen, why the 32-bit build of an engine is the way in, and the steps that would prove it |
| [web_page_games_2027-01.md](web_page_games_2027-01.md) | 2027-01-01T08:07Z | The other way for such games: whether a game that is nothing but a web page can be shown by iOS's own web view, without Windows. Which engines fit, what sound, files, saves and keys need, what it costs the app, how it compares with the 32-bit engine, and the one fact that only a phone can settle |
| [graphics_apis_2026-12.md](graphics_apis_2026-12.md) | 2026-12-31T18:42Z | What it would take to add Vulkan, Direct3D 9, OpenGL and Direct3D 12 beside DXMT's Direct3D 10 and 11, for 64-bit and 32-bit programs: the ways for each, what each API and engine needs, the order that costs least, the first tests, and corrections to the graphics note of October |

## Authorship

Every file in this folder was written by Claude (Anthropic) for the Paneport project and carries its author and timestamp at the top. The notes come from separate research agents that searched the web and read primary sources. The roadmap was compiled from those notes and then checked against them.

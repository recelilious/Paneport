# C-0003 Open-Source Licensing

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.18 |
| Date | 2027-01-02 |
| Owner | recelilious |

These are engineering rules for managing licenses, not legal advice. Before a formal public release, have a professional review them if possible. That review must cover the provenance of the AI-written code in the forks (section 10).

## 1. Decision

| Code | License | Where it lives |
|---|---|---|
| Paneport's own code | MIT | This repository |
| Changes to LGPL upstreams such as Wine and DXMT | Stays LGPL-2.1-or-later | That upstream's fork repository |
| Changes to MIT upstreams such as FEX-Emu and Box64 | Stays MIT | That upstream's fork repository |

Every line we write ourselves is MIT. The app package as a whole cannot be released under MIT because it contains LGPL components. Within the upstream licenses, this is as close to MIT as the project can get.

## 2. Why not MIT everywhere

Wine and DXMT are both LGPL-2.1-or-later. Code that modifies them is a derivative of the library and must stay LGPL. That includes the iOS display driver written inside the Wine source tree and the changes that make Wine run in a single process.

DXMT was MIT up to and including 0.80 and has been LGPL-2.1-or-later since. We follow current versions and treat it as LGPL.

## 3. Why MIT code and LGPL components can ship in one app

Section 6 of LGPL-2.1 allows a library to be combined and distributed with "a work that uses the Library" under three conditions:

1. The terms of the combined work allow modification for the user's own use and reverse engineering to debug such modifications. MIT meets this.
2. The complete source of the library accompanies it.
3. The user can relink the work with a modified library to produce a new executable.

How we meet them:

- **Dynamic packaging:** the Unix-side code of Wine and similar components ships inside the .app as dynamic libraries or frameworks that the user can replace.
- **Public source:** SteamKit2 (LGPL-2.1-only) is compiled statically into the executable by .NET AOT. All source code and build scripts in this repository are public, so a user can swap SteamKit2 and rebuild, which satisfies the relinking requirement.
- **Source of other LGPL components:** CI makes an archive of the exact corresponding source of each LGPL component that is neither this repository nor one of our forks, today SteamKit2, which comes as a package that the build compiles into the app. The archive comes from the upstream's repository at the commit that the shipped binaries were built from, and each release and the public artifacts of the `ios` CI job carry it beside the builds that contain the component (C-0009 section 6). It holds the library's complete source as LGPL-2.1 section 0 defines it: the source of all its modules, the interface definitions that its generated code comes from, with the tools that generate that code, and the scripts that build it, also where the upstream keeps them in a submodule. It leaves out the upstream's other programs, samples and tests, which are not part of the library and may hold what section 5 forbids, such as the headers from the Steamworks SDK in SteamKit2's NetHook2 tool. An LGPL component that has code of another project linked into it needs the source of that code too, since LGPL-2.1 section 0 counts all the modules that the library contains. `winemetal.so`, DXMT's Unix side, contains static libraries of LLVM 15, so each release and the public artifacts of the `ios` CI job also carry the LLVM source archive that `eng/toolchain.json` pins, unchanged, and the build script `eng/mac/build-llvm.sh` is in the source archive of this repository.
- **User installability:** sideloading already means the user signs the app with their own Apple ID, so the user can install a rebuilt version.
- **Shipped with every release:** each release includes `THIRD_PARTY_NOTICES.md` and the full text of every license. The app has an open-source licenses screen. Each release attaches source archives of this repository and of every fork at exactly the released revisions, and the archive of each other LGPL component, and its notes link to them (C-0009 section 6).

## 4. Repository layout

- `src/` in this repository holds only original code, all MIT.
- Code derived from an upstream always lives in its own fork repository named `Paneport-<upstream>`, for example `Paneport-wine`, attached under `external/` as a git submodule.
- Fork repositories keep the upstream license files and copyright notices.
- Code of other projects that a fork carries, in its own tree or as a submodule, such as the submodules of FEX-Emu that its build may fetch, gets a row of its own in section 6 before a build compiles it into a binary that ships; a fork's row covers the fork's own code. A submodule of a fork that no build of Paneport needs and that holds content that section 5 forbids is marked `update = none` and never fetched, such as FEX-Emu's test programs without a license, its copy of Linux's DRM headers, Catch2 and the glibc build of jemalloc.
- A fork repository, and a submodule of a fork that a build needs, may keep upstream files under GPL-2.0 or GPL-3.0, with or without an exception such as the Autoconf exception, as long as no build of Paneport compiles, links or copies them into anything that ships, their notices stay, and no shipped binary contains such code. These are files that the upstream keeps beside the code that we build: build scripts under the GPL with the Autoconf exception, such as `config.guess` and `config.sub` in Wine, tests, command-line tools and scripts, such as the GPL-2.0 command-line tool and tests of xxHash in FEX-Emu. The source archives that a release attaches (section 3, C-0009 section 6) may hold them as part of a fork's source. FFmpeg's `libavutil/aarch64/crc.S` in Wine's `libs/ffmpeg` is such a file, under GPL-2.0-or-later. No build compiles it: the Wine fork leaves it, and `libavutil/arm64ec/crc.S` that includes it, out of `libs/ffmpeg/Makefile.in` and sets `HAVE_ARM_CRC` to 0 in `libs/ffmpeg/config.h`, and CI fails if `ff_crc32_aarch64` appears in any object or module that the build makes.
- A file that we change in a fork under the LGPL, or a file under the LGPL that we change in any fork, must carry a prominent notice that we changed it, with the date of each change (LGPL-2.1 section 2(b)). C-0010 section 4 says how we mark it, and which other licenses ask for such a notice.
- Original source files start with `SPDX-License-Identifier: MIT`. New files inside a fork use that upstream's identifier, for example `SPDX-License-Identifier: LGPL-2.1-or-later`.
- `LICENSES/` holds the texts of the licenses that files in this repository use. It is created with `MIT.txt` together with the first file that carries the SPDX lines of C-0010 section 6. Files that cannot carry a header are covered by `REUSE.toml` (C-0010 section 6). The license texts of third-party components are generated from the register in section 6 into each release and into the app bundle, not into `LICENSES/`.

## 5. Intake rules

Before adding any dependency, register it in the table in section 6.

| Category | Licenses | Rule |
|---|---|---|
| Allowed | MIT, MIT-Modern-Variant, BSD-2-Clause, BSD-3-Clause, ISC, Zlib, 0BSD, BSL-1.0, Apache-2.0, Apache-2.0 WITH LLVM-exception, CC0-1.0, FTL, OFL-1.1, Bitstream-Vera, ZPL-2.1, NCSA, TU-Berlin-2.0, Unicode-DFS-2016, ICU, IJG, OLDAP-2.8, libpng-2.0, libtiff, BSD-4.3TAHOE, X11, ISC-Veillard, MIT-Khronos-old, Spencer-94, the gdtoa notice of Lucent Technologies and David M. Gay, Sun Microsystems' SunPro notice, Unicode, Inc.'s notice of 2001 to 2004 in LLVM's `ConvertUTF`, code that its authors placed in the public domain, the Cephes math code in FEX-Emu's `External/cephes` under its author's permission of BSD terms (decision of 2026-11-21) | Keep the copyright notices. Apache-2.0 also requires keeping the NOTICE file. FTL requires crediting FreeType in the documentation. OFL-1.1 is only for fonts: keep the copyright notice and the license with the font, never sell the font by itself, and never give a modified font the original's Reserved Font Names. Bitstream-Vera is only for fonts too: keep the copyright, trademark and permission notices with the font, never sell the font by itself, give a modified font a name without "Bitstream" and "Vera", and do not use the names of Gnome, the Gnome Foundation and Bitstream Inc. in advertising. ZPL-2.1 also requires that a file we change says so, with the date of the change. The twelve licenses that version 1.11 adds are permissive. Each asks that its copyright and permission notice stay with the code, which the notices and license texts that every release carries (section 3) meet. NCSA (the 28 files of Capstone that come from LLVM), TU-Berlin-2.0 (GSM), Unicode-DFS-2016 and ICU (ICU), IJG (libjpeg), OLDAP-2.8 (OpenLDAP), libpng-2.0 (libpng), libtiff and BSD-4.3TAHOE (libtiff), X11 (libxslt), ISC-Veillard (libxml2) and MIT-Khronos-old (vkd3d) ask for more as follows. NCSA: the notice and its disclaimers go into the documentation that comes with a binary, and the names of the LLVM Team, the University of Illinois and the contributors are not used to promote the product. TU-Berlin-2.0: the notice is not removed, and the authors and the Technische Universitaet Berlin make no representation about the software. Unicode-DFS-2016: the notice appears with all copies or in the associated documentation, and the copyright holder's name is not used in advertising or to promote the software. ICU: the notice appears in all copies and in the supporting documentation, with the same limit on the holder's name. IJG: if source is distributed, the README text with its notice stays unaltered, and additions, deletions and changes to the files are marked in the accompanying documentation; if only executables are distributed, the documentation states that the software is based in part on the work of the Independent JPEG Group; no author's or company's name is used in advertising or publicity, and the software is referred to only as the Independent JPEG Group's software. OLDAP-2.8: source keeps the copyright statements; a binary reproduces the applicable statements, the list of conditions and the disclaimer in its documentation; every redistribution contains a verbatim copy of the license; the names of the authors and holders are not used in advertising or to promote the software. libpng-2.0: the origin is not misrepresented, an altered source version is plainly marked as altered, and the copyright notice is not removed or altered in source. libtiff: the notices appear in all copies and in the related documentation, and the names of Sam Leffler and Silicon Graphics, and in a few files of Pixar and Greg Ward Larson, are not used in advertising or publicity. BSD-4.3TAHOE: the notice paragraph is duplicated in all forms, documentation, advertising materials and other materials related to the distribution and use acknowledge that the University of California, Berkeley developed the software, and its name is not used to endorse the product. X11: the notice stays in all copies, and the holder's name (Daniel Veillard in libxslt) is not used in advertising or to promote the software. ISC-Veillard and MIT-Khronos-old: the notice stays in all copies. Four more notices must be reproduced. The three that range-v3 carries, of Hewlett-Packard, of Silicon Graphics and of Stepanov and McJones, ask that the copyright notice appear in all copies and that it and the permission notice appear in the supporting documentation, and each disclaims any claim about the software's suitability. The University of Michigan's notice that OpenLDAP carries asks that the notice is preserved and that due credit is given to the University of Michigan at Ann Arbor, and forbids using the University's name to endorse the product. Cephes, in FEX-Emu's copy only, is licensed by its author's e-mailed permission of BSD terms without a named variant, which recelilious accepted as its license on 2026-11-21: keep its copyright lines and the text of the permission with the readme that it quotes, which allows free use without support or guarantee, and which FEX-Emu's `External/cephes/LICENSE` holds. The Cephes code that mingw-w64 carries is a different copy and stays as its row says. Version 1.12 adds one license and one notice, both in LLVM's Support library. Spencer-94 (the regular expression code, in `COPYRIGHT.regex`): the origin is not misrepresented, credits appear in the documentation, altered versions are plainly marked as such and not misrepresented as the original, and the notice is not removed or altered. Unicode, Inc.'s notice (`ConvertUTF.h` and `ConvertUTF.cpp`), which has no SPDX identifier that we know of, allows use in products that support the Unicode Standard and copies in any form for internal or external distribution, as long as the notice remains attached. |
| Conditional | LGPL-2.1-only, LGPL-2.1-or-later, LGPL-3.0, MPL-2.0 | Only as separately identifiable components. Changes are published under the same license. Relinking must stay possible. LGPL-3.0 also requires installation information. |
| Forbidden | GPL-2.0, GPL-3.0, AGPL-3.0, SSPL, non-commercial-only licenses, code with no license | Never enters this repository or the app package. A fork repository or a submodule of a fork holds GPL-2.0 or GPL-3.0 files only as section 4 allows, as upstream files that no build ships; AGPL-3.0, SSPL, non-commercial-only code and code with no license never enter a fork repository or a submodule of a fork. |
| Forbidden | Vendor SDK headers, decompiled code | For example the Steamworks SDK and Windows SDK headers. Write the needed interface definitions ourselves and record their basis in a design document. |
| Under review | Proprietary components such as Apple's Metal Shader Converter | No redistribution terms were found publicly. Read its license and record the conclusion before using it, and never put it in the repository. |
| Build and CI tool | Any license, including GPL | Only for tools that build or check the repository and are never copied into the repository, a fork or the app package. Registered in section 6 with the category Tool. |

Code that a vendor publishes under an allowed license and that an upstream embeds, such as the MIT-licensed `d3d12tokenizedprogramformat.hpp` from Microsoft that DXMT carries, is part of that upstream, not a vendor SDK header that we use; our own code still writes its own interface definitions. A vendor SDK that a fork names as a submodule, such as NVIDIA's NVAPI in DXMT, is never fetched or built, whatever its license.

For dual-licensed components, choose the less restrictive option. For example, FreeType is used under FTL rather than GPL-2.0.

## 6. Component register

Checked on 2026-10-28, on 2026-10-29 for the rows that version 1.2 added, on 2026-10-31 for the rows that version 1.3 added, on 2026-11-10 for the rows that version 1.4 added or changed, on 2026-11-15 for the row that version 1.6 added, on 2026-11-21 for the rows that version 1.7 added or changed, on 2026-11-27 for the rows that version 1.11 adds, from the survey of M4.2 and the texts in the forks' sources, on 2026-12-03 for the rows that version 1.12 adds, on 2026-12-16 for the row that version 1.13 adds, on 2026-12-22 for the row that version 1.15 adds, on 2026-12-31 for the row that version 1.16 adds, and on 2027-01-02 for the rows that version 1.18 adds. Licenses are taken from each repository's license file.

| Component | Purpose | License | Category |
|---|---|---|---|
| Wine | Windows compatibility layer | LGPL-2.1-or-later | Conditional |
| FEX-Emu | x86-64 translation | MIT | Allowed |
| Box64 | Fallback x86 translation | MIT | Allowed |
| DXMT | Direct3D 10/11 to Metal | LGPL-2.1-or-later | Conditional |
| mingw-w64 DirectX headers (misyltoad/mingw-directx-headers) | The DirectX headers that DXMT's build compiles against, a submodule of the DXMT fork | LGPL-2.1, as its README says: mingw-w64's headers, generated by WIDL from IDL files largely from Wine | Conditional |
| MoltenVK | Vulkan to Metal, optional | Apache-2.0 | Allowed |
| SPIRV-Cross | Shader translation, a MoltenVK dependency | Apache-2.0 | Allowed |
| DXVK | Direct3D to Vulkan, probably unused on iOS | Zlib | Allowed |
| vkd3d-proton | Direct3D 12 to Vulkan, probably unused on iOS | LGPL-2.1 | Conditional |
| SteamKit2 | Steam network protocol | LGPL-2.1-only. It carries part of the LZMA SDK, which its author placed in the public domain. | Conditional |
| protobuf-net | SteamKit2 dependency, in two packages: protobuf-net, which also carries a build-time code generator and analyzers, and protobuf-net.Core | Apache-2.0 | Allowed |
| ZstdSharp (ZstdSharp.Port) | Zstandard decompression, a SteamKit2 dependency that unpacks depot chunks | MIT, for the port. It is a C# port of Zstandard, which is BSD-3-Clause or GPL-2.0-only; the ported code is used under BSD-3-Clause (section 5), and Zstandard's notice is kept beside the port's. | Allowed |
| QR code generator (Net.Codecrete.QrCodeGenerator) | Draws the Steam sign-in QR code (C-0007 section 3) | MIT. It began as a C# port of Project Nayuki's QR Code generator library, also MIT, whose notice is kept beside it. | Allowed |
| Avalonia | UI shell | MIT | Allowed |
| SkiaSharp | Avalonia's rendering library | MIT. Its native-asset packages contain the Skia library (BSD-3-Clause) and list the further third-party components they contain in their `THIRD-PARTY-NOTICES.txt`. | Allowed |
| Avalonia.BuildServices | Usage statistics that Avalonia's packages collect at build time; CI turns them off with `AVALONIA_TELEMETRY_OPTOUT` | MIT | Allowed |
| MicroCom.Runtime | COM-style interop runtime, an Avalonia dependency | MIT | Allowed |
| HarfBuzzSharp | Text shaping for Avalonia, with native HarfBuzz libraries | MIT. The native HarfBuzz library is under HarfBuzz's "Old MIT" license (MIT-Modern-Variant), and the native-asset packages list further components in their `THIRD-PARTY-NOTICES.txt`. | Allowed |
| ANGLE (Avalonia.Angle.Windows.Natives) | OpenGL ES on Direct3D for Avalonia on Windows; desktop head only, not shipped | BSD-3-Clause | Allowed |
| Tmds.DBus.Protocol | D-Bus client for Avalonia on Linux; desktop head only, not shipped | MIT | Allowed |
| Inter font (Avalonia.Fonts.Inter) | Default font of Avalonia's headless platform; tests only, not shipped | OFL-1.1 | Allowed |
| .NET runtime | Managed runtime | MIT | Allowed |
| .NET for iOS (dotnet/macios) | iOS bindings | MIT | Allowed |
| SDL | Input and audio helpers | Zlib | Allowed |
| FAudio | XAudio2 implementation | Zlib | Allowed |
| FreeType | Font rendering, a Wine dependency | FTL or GPL-2.0 | Allowed, under FTL |
| GStreamer | Media decoding, an optional Wine dependency | LGPL-2.1-or-later | Conditional, no GPL plugins |
| idevice (jkcoxson) | Device protocol, optional | MIT | Allowed |
| LLVM runtime libraries (compiler-rt, libunwind, libc++, libc++abi) | Linked by llvm-mingw into Windows-side binaries that ship | Apache-2.0 WITH LLVM-exception; parts not yet relicensed remain under LLVM's legacy NCSA-or-MIT dual license, used under MIT | Allowed |
| mingw-w64 runtime | Linked by llvm-mingw into Windows-side binaries that ship | Public domain for most files; ZPL-2.1 for the files without a notice of their own; the gdtoa notice of Lucent Technologies and David M. Gay; for other parts, the notices in its `COPYING.MinGW-w64-runtime.txt`: Sun's SunPro notice, MIT (musl), ISC and BSD-2-Clause (getopt); Cephes math code without a clear license | Allowed; reviewed on 2026-11-10 for llvm-mingw 20261104. Releases carry the "Overall copyright notice" and "gdtoa" sections of `COPYING.MinGW-w64-runtime.txt`, and the notice of any other part that a build links. The Cephes code is never linked into binaries that ship. A move of the llvm-mingw pin repeats the review. |
| LLVM's libc++, libc++abi, libunwind and compiler-rt as Wine bundles them | Runtime libraries of the PE modules, in Wine's `libs/c++`, `libs/c++abi`, `libs/unwind` and `libs/compiler-rt` | MIT OR NCSA, used under MIT | Allowed |
| Bitstream Vera Sans (Wine's Tahoma) | The outlines that Wine's two Tahoma fonts, `fonts/tahoma.ttf` and `fonts/tahomabd.ttf`, are based on; the app carries both as fonts of the Windows side | Bitstream-Vera, with Wine's changes under LGPL-2.1-or-later | Allowed; Wine's part as in the row of Wine |
| Noto Sans CJK | The Chinese, Japanese and Korean letters of the Windows side: `NotoSansCJK-Regular.ttc` of notofonts/noto-cjk, one weight with the faces of all five regions, which the app carries unchanged beside Wine's fonts | OFL-1.1. Its license file names no Reserved Font Name. The copyright line, Adobe's, is in the font's name table and is kept in the notices. Noto is a trademark of Google | Allowed |
| Capstone | Disassembly library, in Wine's `libs/capstone` | BSD-3-Clause, and NCSA for 28 files that come from LLVM | Allowed |
| FFmpeg 8.1.1 | Media decoding for Wine's quartz and related modules, in Wine's `libs/ffmpeg` | LGPL-2.1-or-later. Its file `libavutil/aarch64/crc.S` is GPL-2.0-or-later and must be left out of the build (section 4). A few other files keep the notices of their authors, which a release reproduces: MIT for `avsscanf.c` (musl), BSD-3-Clause for `fixed_dsp.c` and `fixed_dsp.h` (MIPS Technologies) and BSD-3-Clause-style terms for `uuid.c` (Theodore Ts'o), Zlib for `adler32.c`, ISC for `x86/x86inc.asm` and BSL-1.0 for the code in `libm.h` and `mathematics.c`. | Conditional, covered under section 3 like Wine's own LGPL code |
| FluidSynth | MIDI synthesis, in Wine's `libs/fluidsynth` | LGPL-2.1-or-later | Conditional, covered under section 3 like Wine's own LGPL code |
| GSM | GSM speech codec, in Wine's `libs/gsm` | TU-Berlin-2.0 | Allowed |
| ICU | Unicode support, in Wine's `libs/icucommon` and `libs/icui18n` | Unicode-DFS-2016 AND ICU; double-conversion in `libs/icui18n` is BSD-3-Clause (Google) | Allowed |
| libjpeg | JPEG decoding, in Wine's `libs/jpeg` | IJG | Allowed |
| jxrlib | JPEG XR decoding, in Wine's `libs/jxr` | BSD-2-Clause | Allowed |
| Little CMS | Color management, in Wine's `libs/lcms2` | MIT | Allowed |
| OpenLDAP | LDAP client, in Wine's `libs/ldap` | OLDAP-2.8, with the notices in `libs/ldap/COPYRIGHT` (the University of Michigan's, and others that ask for the notice to be preserved), Juan C. Gomez's permission in `libldap/modrdn.c` to use the code freely if his notice is kept, and Novell's notices, which name version 2.0.1 of the OpenLDAP Public License. `include/ldap_queue.h`, which `liblber/lber-int.h` includes, carries the University of California's four-clause BSD text with its advertising clause, beside a reference to the University's withdrawal of that clause, under which Paneport uses the file (recelilious's decision of 2026-11-30). | Allowed; `ldap_queue.h` under the University of California's withdrawal of its advertising clause, with its notice kept in the notices (decision of 2026-11-30) |
| mpg123 | MP3 decoding, in Wine's `libs/mpg123` | LGPL-2.1-only | Conditional, covered under section 3 like Wine's own LGPL code |
| musl's libm and C library code | Math functions, in Wine's `libs/musl` and FEX-Emu's `Source/Windows/Common/CRT/Musl`, the latter with Arm's C library code | MIT AND SunPro AND BSD-2-Clause for Wine's copy, whose `COPYRIGHT` holds musl's MIT text; MIT for FEX-Emu's, whose files carry only the SPDX line and the copyright line, so a release takes the MIT text from musl's | Allowed |
| libpng | PNG decoding, in Wine's `libs/png` | libpng-2.0 | Allowed |
| SQLite 3.53.2 | Database library, in Wine's `libs/sqlite3` | The blessing, a public-domain dedication | Allowed, as public domain |
| SymCrypt | Cryptography, in Wine's `libs/symcrypt` | MIT | Allowed |
| libtiff | TIFF decoding, in Wine's `libs/tiff` | libtiff AND BSD-4.3TAHOE AND MIT. libtiff is the Sam Leffler and Silicon Graphics license, with Pixar and Greg Ward Larson added to the names in two files; BSD-4.3TAHOE is the Berkeley notice in `libtiff/tif_lzw.c`; MIT is `tif_hash_set.c` and `tif_hash_set.h`. The fax decoder in `tif_fax3.c` says that it derives, with permission, from Frank Cringle's code, with no license text. | Allowed; BSD-4.3TAHOE's acknowledgment of the University of California, Berkeley is kept in the notices that every release carries, and for advertising materials Paneport relies on the University's withdrawal of its advertising clause (decision of 2026-11-30) |
| vkd3d | Direct3D shader and Direct3D 12 support, in Wine's `libs/vkd3d`; not vkd3d-proton | LGPL-2.1-or-later AND MIT-Khronos-old (Khronos's SPIR-V headers and grammar) AND MIT (Intel's notice in `libs/vkd3d-shader/hlsl.h`) | Conditional, covered under section 3 like Wine's own LGPL code |
| libxml2 | XML parsing, in Wine's `libs/xml2` | MIT AND ISC-Veillard (`list.c`, `dict.c` and others); `timsort.h` is MIT (Christopher Swenson and others) | Allowed |
| libxslt | XSLT processing, in Wine's `libs/xslt` | X11, with Daniel Veillard's name in place of the X Consortium's; `trio.h` and `triodef.h` carry the ISC-style notice of Bjorn Reese and Daniel Stenberg | Allowed |
| zlib | Compression, in Wine's `libs/zlib` | Zlib | Allowed |
| fmt 12.2.1 | Text formatting, in FEX-Emu's `External/fmt` | MIT | Allowed |
| xxHash | Hashing, in FEX-Emu's `External/xxhash` | BSD-2-Clause for the library; its `cli/` is GPL-2.0-or-later and its `tests/` GPL-2.0-only, not built and not shipped (section 4) | Allowed |
| range-v3 | Range library, in FEX-Emu's `External/range-v3` | BSL-1.0 AND (MIT OR NCSA), used under MIT, as its `LICENSE.txt` says (the libc++ text); with the notices of Hewlett-Packard, Silicon Graphics and Stepanov and McJones | Allowed |
| unordered_dense | Hash containers, in FEX-Emu's `External/unordered_dense` | MIT | Allowed |
| rpmalloc | Memory allocator, in FEX-Emu's `External/rpmalloc` | 0BSD OR Unlicense, used under 0BSD | Allowed |
| cpp-optparse | Option parsing, in FEX-Emu's `Source/Common/cpp-optparse` | MIT | Allowed |
| tiny-json | JSON parsing, in FEX-Emu's `External/tiny-json` | MIT | Allowed |
| `LoadConfig.S` from mingw-w64 | A file of FEX-Emu's Windows module, in `Source/Windows/Common` | Public domain | Allowed |
| VIXL's utilities | Helpers of FEX-Emu's code emitter, in `CodeEmitter/CodeEmitter/VixlUtils.inl` | BSD-3-Clause | Allowed |
| SplitMix64 | Random number generator, in FEX-Emu's `FEXCore/Source/Interface/Core/JIT/JIT.cpp` | CC0-1.0 | Allowed |
| SoftFloat 3e | Floating-point emulation, in FEX-Emu's `External/SoftFloat-3e` | BSD-3-Clause | Allowed |
| Cephes (FEX-Emu's copy) | Math functions, in FEX-Emu's `External/cephes` | BSD terms without a named variant, by its author's e-mailed permission, which recelilious accepted as its license on 2026-11-21 (decision A of the review of PR #22) | Allowed, under that permission (section 5) |
| LLVM 15.0.7 | Static libraries that DXMT's shader converter links into `winemetal.so`, built from the pinned source release by `eng/mac/build-llvm.sh` | Apache-2.0 WITH LLVM-exception; parts not yet relicensed remain under LLVM's legacy NCSA license in `llvm/LICENSE.TXT`. Its Support library carries files with notices of their own, which a release reproduces: Spencer-94 and BSD-3-Clause (University of California) for the regular expression code, ISC (Todd C. Miller) for `regstrlcpy.c`, CC0-1.0 OR Apache-2.0, used under CC0-1.0, for BLAKE3, BSD-2-Clause for `xxhash.cpp` and `xxhash.h`, public domain for `MD5.cpp`, `MD5.h` and `SHA1.cpp`, and public-domain code from NaCl in `SHA256.cpp`, Unicode, Inc.'s notice for `ConvertUTF.h` and `ConvertUTF.cpp`, and Unicode-DFS-2016 for the table in `UnicodeNameToCodepointGenerated.cpp` | Allowed |
| DXVK-derived utilities in DXMT | Reference counting, configuration, logging, hashing and window helpers in the fork's `src/util`; the display mode functions in `src/dxgi/dxgi_output.cpp`; and the Windows type headers in `include/native/windows`, but for the packing headers below | Zlib. For `src/util`, Philip Rebohle and Joshua Ashton, as `src/util/dxvk.LICENSE` says; the other files hold no notice, so a release also takes DXVK's own `LICENSE`, which names Robin Kertels and Jeffrey Ellison as well | Allowed |
| dxbc-spirv's MD5 and small vector in DXMT | Hash and container code in the fork's `src/util/util_md5.*` and `util_svector.hpp` | MIT (Philip Rebohle) | Allowed |
| GUID parser of Alexander Bessonov | Part of `src/util/com/com_guid.hpp` in the DXMT fork | MIT, as the file says; the file holds no license text, so a release takes the MIT text with the name that the file gives | Allowed |
| SHA-1 of Steve Reid | `src/util/sha1/sha1.c` and `sha1.h` in the DXMT fork | Public domain | Allowed |
| tl::generator | `include/tl/generator.hpp` in the DXMT fork | CC0-1.0 (Sy Brand) | Allowed |
| DXBCParser | Reads DXBC shader containers, in the DXMT fork's `libs/DXBCParser`, with `d3d12tokenizedprogramformat.hpp` | MIT (Microsoft) | Allowed |
| Mesa (KosmicKrisp) | Mesa's Vulkan driver on Metal 4, for one test of whether Direct3D 9 can go through Vulkan on the iPhone. CI builds it unchanged from a pinned commit, and it goes into the package of that test alone. No file of Mesa enters the repository. | MIT. Some files have notices of their own, which the package reproduces: BSD-2-Clause for xxHash, BSD-3-Clause for Berkeley SoftFloat, CC0-1.0 OR Apache-2.0, used under CC0-1.0, for BLAKE3, BSL-1.0 for the C11 thread and time files, Apache-2.0 OR MIT, used under MIT, for the Vulkan headers, MIT for the SPIR-V and OpenGL headers, Apache-2.0 for three platform headers of OpenGL ES, and MIT-Khronos-old for `GLSL.ext.AMD.h`. Three short pieces in `src/util/u_math.h` and `src/util/format_srgb.h` name posts on the web as their source, and no license of those posts; Mesa publishes both files under MIT. | Allowed, for that test alone. On 2027-01-02 recelilious accepted Mesa's MIT statement for the three pieces in this test. Before Mesa becomes a part of the app, their origin is settled or they are replaced, and this row changes |
| Packing headers from mingw-w64 in DXMT | `include/native/windows/pshpack1.h`, `pshpack4.h` and `poppack.h` in the DXMT fork | Public domain | Allowed |
| xunit.v3 | Test framework, not shipped | Apache-2.0 | Allowed |
| Avalonia.Headless.XUnit | Headless UI tests, not shipped | MIT | Allowed |
| Microsoft.Testing.Platform | Runs the xunit.v3 tests under `dotnet test`, with its MSBuild, report and telemetry extensions; not shipped | MIT | Allowed |
| Application Insights SDK (Microsoft.ApplicationInsights) | Sends the test platform's telemetry; not shipped; CI turns it off | MIT | Allowed |
| CommunityToolkit.Mvvm | MVVM source generators | MIT | Allowed |
| llvm-mingw | Windows-side toolchain | ISC for its build scripts and wrappers. The toolchain it assembles is LLVM, under Apache-2.0 WITH LLVM-exception, with mingw-w64's headers and tools; the runtime libraries it links into binaries have their own rows. | Tool |
| LLVM 15.0.7 as a build tool | `llvm-tblgen`, built from the same pinned source as the libraries, which the build of the libraries for iOS runs | Apache-2.0 WITH LLVM-exception | Tool |
| LLVM 23, SPIRV-LLVM-Translator, SPIRV-Tools, glslang, Z3 and SPIRV-Headers | Homebrew's ready builds on the CI Mac, for the same test. They compile Mesa's own shaders and those of the test; not shipped | Apache-2.0 WITH LLVM-exception for LLVM, NCSA for SPIRV-LLVM-Translator, Apache-2.0 for SPIRV-Tools, MIT for Z3, MIT-Khronos-old for SPIRV-Headers, and for glslang BSD-3-Clause, BSD-2-Clause, MIT, Apache-2.0 and GPL-3.0-or-later with the Bison exception | Tool |
| Homebrew | Installs those builds on the CI Mac, for the same test; not shipped | BSD-2-Clause | Tool |
| Mako, MarkupSafe, PyYAML and packaging | Python modules that Mesa's build runs, for the same test; not shipped | MIT for Mako and PyYAML, BSD-3-Clause for MarkupSafe, Apache-2.0 OR BSD-2-Clause for packaging | Tool |
| CMake | Native build configuration | BSD-3-Clause | Tool |
| Meson, Ninja | Build systems the forks need | Apache-2.0 | Tool |
| Python (python-build-standalone) | Runs FEX-Emu's build scripts and Meson on the macOS build host | CPython under PSF-2.0, built with libraries under permissive licenses whose texts the archive holds; the scripts that build it are MPL-2.0 | Tool |
| GNU Bison | Generates the parsers of Wine's build | GPL-3.0-or-later. The parser skeleton that it copies into each parser it generates is under GPL-3.0-or-later WITH Bison-exception-2.2, so the generated parsers ship under Wine's license. | Tool |
| flex | Generates the scanners of Wine's build; comes with Xcode | flex's own BSD-style license; the scanners it generates are under no license | Tool |
| GNU Autoconf | Regenerates Wine's `configure` script when the fork changes `configure.ac` | GPL-3.0-or-later. The scripts it generates are under GPL-3.0-or-later WITH Autoconf-exception-3.0 and may be distributed under any terms. | Tool |
| Xcode | Apple's toolchain | Apple proprietary | Tool |
| clang-format, clang-tidy | Native formatting and analysis | Apache-2.0 WITH LLVM-exception | Tool |
| gitleaks (command-line tool) | Secret scanning | MIT | Tool |
| REUSE tool | License header checks | GPL-3.0-or-later | Tool |
| lychee | Link checks | MIT OR Apache-2.0 | Tool |
| actions/checkout | GitHub Action that checks out the repository in CI | MIT | Tool |
| actions/setup-dotnet | GitHub Action that installs the SDK that `global.json` pins in CI | MIT | Tool |
| actions/upload-artifact | GitHub Action that uploads what a CI job built, such as the app of the `ios` job | MIT | Tool |
| actions/download-artifact | GitHub Action that downloads what an earlier job of the same run uploaded, such as the release's assets for the job that creates the draft | MIT | Tool |
| actions/cache | GitHub Action that saves what CI jobs reuse between runs, such as the builds of the forks, the build tools of the Mac and NuGet packages, and restores it | MIT | Tool |
| actions/deploy-pages | GitHub Action that publishes the web site, which a CI job built, on GitHub Pages | MIT | Tool |
| GitHub-hosted runner images (actions/runner-images) | The virtual machine images that the CI jobs run on, with the tools installed on them; `eng/toolchain.json` pins the macOS image of the `ios` job (C-0009 section 2) | MIT, for the scripts and documentation that define the images; each installed tool keeps its own license, and Xcode has its own row | Tool |

Media decoding prefers Apple's system frameworks, which avoids GStreamer's GPL plugins and codec patent issues.

## 7. Reference-only projects whose code must not be reused

These projects are existing products, covered by section 6 of C-0001, projects whose code comes from an existing product, or projects licensed incompatibly with this project.

| Project | License |
|---|---|
| Madeira | GPL-3.0 |
| madeira-dock | GPL-3.0-or-later with the Madeira Converter Exception |
| BCD, WiniOS, Playport, iDeck (Madeira forks) | GPL-3.0 family, per each repository |
| GameNative | GPL-3.0 |
| Winlator | LGPL-2.1 |
| DepotDownloader | GPL-2.0 |
| iSH | GPL-3.0 |
| LiveContainer | AGPL-3.0 |
| StikDebug | AGPL-3.0 |
| UTM | Apache-2.0 |
| SteamARM (LukeOkk) | MIT |
| SteamRE/open-steamworks | No license, archived |
| OpenSteamClient/OpenSteamworks | MIT in the folders `OpenSteamworks` and `OpenSteamworks.Data`, no license at the root. Interface facts may be read under C-0007 section 6; no code is taken |
| Apple D3DMetal (Game Porting Toolkit) | Proprietary, non-commercial use only, macOS only |
| GameHub | Closed source |
| FEX-darwin (dbc-hbin) | MIT, with patches imported from Hadron (MIT) and from Arknights-MacOS-Runtime (MPL-2.0), and a companion patch to Wine's ntdll that states no license |
| Hadron (Broyojo/hadron) | BSD-3-Clause for its own code; each folder of its `patches/` under the license of the project it changes: MIT for the FEX patches that FEX-darwin imported, LGPL-2.1-or-later for its Wine patches |
| Arknights-MacOS-Runtime (LuMiSxh/Arknights-MacOS-Runtime) | MPL-2.0 |

UTM and SteamARM have permissive licenses, but they are existing products, so they are reference-only as well.

FEX-darwin's macOS support rests on five patches imported from Hadron, a Mac app that plays Windows games from a Steam library; they come first in its patch series, and its own patches build on them. Hadron, and Arknights-MacOS-Runtime, a Wine and DXMT runtime for the game Arknights on macOS, are existing products under C-0001 section 6. recelilious decided on 2026-11-15, and confirmed on 2026-11-17, that Paneport takes no code from FEX-darwin, its Wine patch and scripts included, from Hadron or from Arknights-MacOS-Runtime: their READMEs and published results are read as evidence, and the changes in the forks are written from the upstream projects' own code and Apple's documentation, without opening any of their patches.

## 8. Components downloaded at run time, never in the repository or package

| Component | Source |
|---|---|
| Microsoft VC++ and DirectX runtimes | Downloaded by the user's device from Microsoft, or provided by the user |
| Valve Steam client components | Downloaded by the user's device from Valve's official CDN |
| Wine Mono and Wine Gecko | Downloaded from their official locations when first needed, under their own licenses |
| Game files | Downloaded with the user's own Steam account |

## 9. Boundary with AGPL programs

StikDebug is a separate app under AGPL-3.0. Paneport cooperates with it only through the JIT request convention and the URL scheme documented in `INTEGRATION.md` of StikDebug/StikJIT (MPL-2.0), naming StikDebug's own built-in script, `universal.js`, in that URL (C-0006). Naming the script links, embeds and copies nothing: StikDebug runs its own script in its own app. Paneport never links, embeds or copies StikDebug's code or scripts, and nobody writing Paneport's side reads their source.

If the app ever enables JIT by itself, that code will be our own, built on the MIT-licensed idevice.

## 10. Contributing upstream

Upstream projects treat AI-assisted contributions differently.

| Project | Policy |
|---|---|
| FEX-Emu | Forbids AI-generated code in contributions, stated in its AGENTS.md, CLAUDE.md and CONTRIBUTING.md |
| QEMU | Explicitly declines AI-generated code since 2025 |
| Gentoo, NetBSD | Ban or tightly restrict it |
| GNU Binutils | Requires LLM-generated content to be labeled |
| GCC | Still under discussion as of April 2026 |
| Wine | Its Clean Room Guidelines tell contributors not to use an LLM tool to generate code, since 2026-04-14 at the latest |
| DXMT | Refuses contributions made or co-authored by AI, in its AGENTS.md and CONTRIBUTING.md, since 2026-07-27 |

Rules:

1. Before submitting anything upstream, check that project's current policy and follow it.
2. Never remove AI attribution to get around a policy.
3. Our changes to FEX-Emu, Wine and DXMT stay in our forks and are never proposed upstream, because all three refuse AI-generated code.
4. Wine's guidelines refuse LLM-generated code because its provenance cannot be guaranteed: it may reproduce Microsoft source code, disassembly or ReactOS code. The same risk applies to our own AI-written changes in the forks. So those changes stay integration code, written from public documentation only, and nobody writing them reads Microsoft or ReactOS source code or disassembly. The professional review before a formal public release (preamble) covers this risk as a required item.

## 11. Alternative

If an explicit patent grant becomes necessary, our own code can move to `MIT OR Apache-2.0` dual licensing. MIT stays the default.

## 12. Sources

- Wine license: <https://github.com/wine-mirror/wine/blob/HEAD/LICENSE>
- DXMT license: <https://github.com/3Shain/dxmt/blob/HEAD/LICENSE>
- FEX-Emu license: <https://github.com/FEX-Emu/FEX/blob/HEAD/LICENSE>
- FEX-Emu contribution policy: <https://github.com/FEX-Emu/FEX/blob/HEAD/CONTRIBUTING.md>
- SteamKit2 license: <https://github.com/SteamRE/SteamKit/blob/HEAD/LICENSE>
- protobuf-net license: <https://github.com/protobuf-net/protobuf-net/blob/HEAD/Licence.txt>
- ZstdSharp license: <https://github.com/oleg-st/ZstdSharp/blob/HEAD/LICENSE>
- Zstandard licenses: <https://github.com/facebook/zstd/blob/HEAD/LICENSE> and <https://github.com/facebook/zstd/blob/HEAD/COPYING>
- LZMA SDK license: <https://www.7-zip.org/sdk.html>
- Noto Sans CJK license: <https://github.com/notofonts/noto-cjk/blob/523d033d6cb47f4a80c58a35753646f5c3608a78/LICENSE>
- QR code generator license: <https://github.com/manuelbl/QrCodeGenerator/blob/HEAD/LICENSE>
- Project Nayuki's QR Code generator: <https://github.com/nayuki/QR-Code-generator>
- Madeira: <https://github.com/willfaust/Madeira>
- madeira-dock: <https://github.com/125hz/madeira-dock>
- FEX-darwin: <https://github.com/dbc-hbin/FEX-darwin>
- Hadron licenses: <https://github.com/Broyojo/hadron/blob/HEAD/LICENSE> and <https://github.com/Broyojo/hadron/blob/HEAD/LICENSE.hadron>
- Arknights-MacOS-Runtime: <https://github.com/LuMiSxh/Arknights-MacOS-Runtime>
- Metal Shader Converter: <https://developer.apple.com/metal/shader-converter/>
- Unanswered question about shipping Metal Shader Converter inside an app: <https://developer.apple.com/forums/thread/829379>
- QEMU AI code policy patch: <https://patchew.org/QEMU/20250616092241.212898-1-armbru@redhat.com>
- GCC discussion: <https://gcc.gnu.org/pipermail/gcc/2026-April/247958.html>
- GNU Binutils statement: <https://gnu.googlesource.com/binutils-gdb/+/c0316a54b489d68e30de718aee69ab441799aad2%5E%21>
- Survey of open-source AI policies: <https://www.ssdnodes.com/learn/lang/pcm/ai-assisted-code-open-source-policies>
- Avalonia.BuildServices license: <https://github.com/AvaloniaUI/Avalonia.BuildServices/blob/HEAD/LICENSE>
- MicroCom license: <https://github.com/kekekeks/MicroCom/blob/HEAD/LICENSE>
- SkiaSharp and HarfBuzzSharp license: <https://github.com/mono/SkiaSharp/blob/HEAD/LICENSE.md>
- Skia license: <https://github.com/google/skia/blob/HEAD/LICENSE>
- HarfBuzz license: <https://github.com/harfbuzz/harfbuzz/blob/HEAD/COPYING>
- ANGLE license, Avalonia's build: <https://github.com/AvaloniaUI/angle/blob/HEAD/LICENSE>
- Tmds.DBus license: <https://github.com/tmds/Tmds.DBus/blob/HEAD/COPYING>
- Inter font license: <https://github.com/rsms/inter/blob/HEAD/LICENSE.txt>
- Microsoft.Testing.Platform license: <https://github.com/microsoft/testfx/blob/HEAD/LICENSE>
- Application Insights SDK license: <https://github.com/microsoft/ApplicationInsights-dotnet/blob/HEAD/LICENSE>
- actions/checkout license: <https://github.com/actions/checkout/blob/HEAD/LICENSE>
- actions/setup-dotnet license: <https://github.com/actions/setup-dotnet/blob/HEAD/LICENSE>
- actions/upload-artifact license: <https://github.com/actions/upload-artifact/blob/HEAD/LICENSE>
- actions/download-artifact license: <https://github.com/actions/download-artifact/blob/HEAD/LICENSE>
- actions/cache license: <https://github.com/actions/cache/blob/HEAD/LICENSE>
- actions/deploy-pages license: <https://github.com/actions/deploy-pages/blob/HEAD/LICENSE>
- GitHub-hosted runner images license: <https://github.com/actions/runner-images/blob/HEAD/LICENSE>
- Mesa's license page: <https://docs.mesa3d.org/license.html>
- SPIRV-LLVM-Translator license: <https://github.com/KhronosGroup/SPIRV-LLVM-Translator/blob/HEAD/LICENSE.TXT>
- SPIRV-Tools license: <https://github.com/KhronosGroup/SPIRV-Tools/blob/HEAD/LICENSE>
- glslang license: <https://github.com/KhronosGroup/glslang/blob/HEAD/LICENSE.txt>
- Z3 license: <https://github.com/Z3Prover/z3/blob/HEAD/LICENSE.txt>
- SPIRV-Headers license: <https://github.com/KhronosGroup/SPIRV-Headers/blob/HEAD/LICENSE>
- Homebrew license: <https://github.com/Homebrew/brew/blob/HEAD/LICENSE.txt>
- Mako license: <https://github.com/sqlalchemy/mako/blob/HEAD/LICENSE>
- MarkupSafe license: <https://github.com/pallets/markupsafe/blob/HEAD/LICENSE.txt>
- PyYAML license: <https://github.com/yaml/pyyaml/blob/HEAD/LICENSE>
- packaging license: <https://github.com/pypa/packaging/blob/HEAD/LICENSE>
- MIT-Modern-Variant: <https://spdx.org/licenses/MIT-Modern-Variant.html>
- OFL-1.1: <https://spdx.org/licenses/OFL-1.1.html>
- Bitstream-Vera: <https://spdx.org/licenses/Bitstream-Vera.html>
- llvm-mingw license: <https://github.com/mstorsjo/llvm-mingw/blob/HEAD/LICENSE.txt>
- mingw-w64 license: <https://github.com/mingw-w64/mingw-w64/blob/HEAD/COPYING>
- mingw-w64 runtime notices, at the commit that llvm-mingw 20261104 builds: <https://raw.githubusercontent.com/mingw-w64/mingw-w64/ee9bd87644156c41072a11ad957d1e11831a72df/COPYING.MinGW-w64-runtime/COPYING.MinGW-w64-runtime.txt>
- ZPL-2.1: <https://spdx.org/licenses/ZPL-2.1.html>
- python-build-standalone license: <https://github.com/astral-sh/python-build-standalone/blob/HEAD/LICENSE>
- CPython license: <https://docs.python.org/3/license.html>
- GNU Bison: <https://github.com/akimd/bison>
- Bison exception: <https://spdx.org/licenses/Bison-exception-2.2.html>
- flex license: <https://github.com/westes/flex/blob/HEAD/COPYING>
- Autoconf exception: <https://spdx.org/licenses/Autoconf-exception-3.0.html>
- The DirectX headers that DXMT uses: <https://github.com/misyltoad/mingw-directx-headers>
- FEX-darwin's MPL-2.0 patch: <https://github.com/dbc-hbin/FEX-darwin/tree/main/Darwin/patches/arknights-macos-runtime>
- Wine's Clean Room Guidelines: <https://gitlab.winehq.org/wine/wine/-/wikis/Clean-Room-Guidelines>
- DXMT's AI policy: <https://github.com/3Shain/dxmt/blob/HEAD/AGENTS.md> and <https://github.com/3Shain/dxmt/blob/HEAD/CONTRIBUTING.md>
- LGPL-2.1, whose section 0 defines a library's complete source: <https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html>
- SteamKit2's NetHook2 headers at 4.0.0-Beta.2: <https://github.com/SteamRE/SteamKit/tree/4.0.0-Beta.2/Resources/NetHook2/NetHook2/steam>
- SPDX pages of the licenses that version 1.11 adds: <https://spdx.org/licenses/NCSA.html>, <https://spdx.org/licenses/TU-Berlin-2.0.html>, <https://spdx.org/licenses/Unicode-DFS-2016.html>, <https://spdx.org/licenses/ICU.html>, <https://spdx.org/licenses/IJG.html>, <https://spdx.org/licenses/OLDAP-2.8.html>, <https://spdx.org/licenses/libpng-2.0.html>, <https://spdx.org/licenses/libtiff.html>, <https://spdx.org/licenses/BSD-4.3TAHOE.html>, <https://spdx.org/licenses/X11.html>, <https://spdx.org/licenses/ISC-Veillard.html> and <https://spdx.org/licenses/MIT-Khronos-old.html>
- LLVM 15.0.7 and its license files: <https://github.com/llvm/llvm-project/tree/llvmorg-15.0.7>, <https://github.com/llvm/llvm-project/blob/llvmorg-15.0.7/llvm/LICENSE.TXT> and <https://github.com/llvm/llvm-project/blob/llvmorg-15.0.7/llvm/lib/Support/COPYRIGHT.regex>
- Spencer-94: <https://spdx.org/licenses/Spencer-94.html>
- DXVK's license: <https://github.com/doitsujin/dxvk/blob/736e80bedeb48a74c882fef0f96745eacd694b4e/LICENSE>
- The Free Software Foundation on Apache-2.0: <https://www.gnu.org/licenses/license-list.html#apache2>

## Change log

| Version | Date | Notes |
|---|---|---|
| 0.1 | 2026-10-28 | First draft |
| 1.0 | 2026-10-28 | Accepted by recelilious; translated to English; corrected the FEX-Emu entry in section 10, since FEX-Emu forbids AI-generated contributions |
| 1.1 | 2026-10-28 | Accepted by recelilious. Adds the Build and CI tool category, LGPL-2.1-only and Apache-2.0 WITH LLVM-exception to section 5. Registers the llvm-mingw runtime libraries, test libraries and CI tools in section 6, and corrects SteamKit2 to LGPL-2.1-only. Creates `LICENSES/` with the first SPDX header and generates third-party license texts into releases (section 4). Releases attach source archives (section 3). Section 9 allows the convention and URL scheme documented in StikJIT's `INTEGRATION.md`. |
| 1.2 | 2026-10-29 | Accepted by recelilious. Adds MIT-Modern-Variant, and OFL-1.1 for fonts only, to section 5. Registers in section 6 the components that stage M0.1's packages and CI workflow bring in: Avalonia.BuildServices, MicroCom.Runtime, HarfBuzzSharp, ANGLE, Tmds.DBus.Protocol, the Inter font, Microsoft.Testing.Platform, the Application Insights SDK, and the actions/checkout and actions/setup-dotnet actions. The SkiaSharp row names the Skia library and the third-party notices of its native-asset packages. |
| 1.3 | 2026-10-31 | Accepted by recelilious. Registers in section 6 the two components that stage M1.1's `ios` CI job brings in: the actions/upload-artifact action and the GitHub-hosted runner images, whose macOS image C-0009 section 2 pins in `eng/toolchain.json`. |
| 1.4 | 2026-11-10 | Accepted by recelilious. Comes from stage M4.1, which sets up the forks of Wine, FEX-Emu and DXMT, and from recelilious's decision on the provenance of AI-written fork code. The preamble makes that provenance a required item of the review before a public release. Section 4 requires a row for third-party code that a fork carries before a build ships it, keeps forbidden submodules of forks unfetched, and records that no rule marks changed LGPL files yet. Section 5 allows ZPL-2.1, gdtoa's and Sun's notices and public-domain code, and says how vendor code that an upstream embeds and a vendor SDK submodule of a fork are treated. Section 6 moves the mingw-w64 runtime to Allowed after its review, records llvm-mingw's license, corrects FEX-darwin's row for its MPL-2.0 patch, and registers Python, GNU Bison, flex, GNU Autoconf and the mingw-w64 DirectX headers. Section 10 lists the AI policies of Wine and DXMT, keeps all fork changes in the forks, and adds the provenance rule. |
| 1.5 | 2026-11-11 | Accepted by recelilious, narrowed to the GPL. Comes from a check of stage M4.1's forks, which found upstream files under licenses that section 5 forbids where no build ships them, and from recelilious's decision of 2026-11-11 to allow GPL-2.0 and GPL-3.0 files there. Section 4 lets a fork, and a submodule of a fork that a build needs, keep upstream files under GPL-2.0 or GPL-3.0, with or without an exception such as the Autoconf exception, as long as nothing that ships compiles, links or copies them, their notices stay and no shipped binary contains them, and lets the source archives of a release hold them; a submodule of a fork that no build needs and that holds content that section 5 forbids stays unfetched, and section 4 no longer counts FEX-Emu's submodules. Section 5's Forbidden row points to that rule for GPL-2.0 and GPL-3.0 files and keeps AGPL-3.0, SSPL, non-commercial-only code and code with no license out of the forks and their submodules entirely. |
| 1.6 | 2026-11-17 | Accepted by recelilious, together with C-0010 1.1. Comes from stage M4.2, which caches the builds of the forks in its `runtime` CI job and makes the first changes to files of the Wine fork, and from recelilious's decisions of 2026-11-15, confirmed on 2026-11-17, on FEX-darwin, Hadron and Arknights-MacOS-Runtime. Section 6 registers actions/cache. Section 4 asks for the notice in a file under the LGPL that we change in any fork as well, with the date of each change, and points to C-0010 section 4 for how it is marked. FEX-darwin's row moves from section 6 to the reference-only list of section 7, which now also covers projects whose code comes from an existing product, gains rows for Hadron and Arknights-MacOS-Runtime, and records that Paneport takes no code from the three. |
| 1.7 | 2026-11-21 | Accepted by recelilious. Comes from stage M2.3, which builds the Steam service on SteamKit2, and from recelilious's decision D13 of 2026-11-21 on how the sign-in QR code is drawn. Section 6 registers ZstdSharp (ZstdSharp.Port), whose ported Zstandard code is used under BSD-3-Clause with Zstandard's notice kept, and the QR code generator Net.Codecrete.QrCodeGenerator, which keeps Project Nayuki's notice beside its own; the row of protobuf-net names protobuf-net.Core and the build-time code generator and analyzers of its package, and the row of SteamKit2 records the part of the LZMA SDK that it carries, which is in the public domain. Section 12 adds the sources of these licenses. |
| 1.8 | 2026-11-23 | Accepted by recelilious, together with C-0009 1.2. Comes from stage M2.3 and from recelilious's decision of 2026-11-22 on how the app offers the source of SteamKit2. Section 3 has each release and the public artifacts of the `ios` CI job carry the exact corresponding source of every LGPL component that is neither this repository nor a fork, today SteamKit2: the library's complete source as LGPL-2.1 section 0 defines it, without the upstream's other programs, samples and tests. Section 12 adds two sources: the text of LGPL-2.1 and the headers of SteamKit2's NetHook2 tool. |
| 1.9 | 2026-11-23 | Accepted by recelilious, together with C-0004 1.2, C-0006 1.1, C-0009 1.3 and C-0010 1.2. Comes from stage M3.1 and from recelilious's decision of 2026-11-23 that Paneport names StikDebug's built-in `universal.js` in its JIT request and writes no broker script of its own (C-0006 1.1). Section 9 says that Paneport names StikDebug's script in the URL, which links, embeds and copies nothing. |
| 1.10 | 2026-11-26 | Accepted by recelilious, together with C-0004 1.3 and C-0011 1.5. Comes from stage M8.3 and from recelilious's decision D8 of 2026-11-23 that the compatibility check validates with a small JSON Schema validator of our own. Section 6 drops the row of JsonSchema.Net, which was under review for the check and is not used. |
| 1.11 | 2026-11-30 | Accepted by recelilious. Comes from stage M4.4, the first stage that ships Wine's PE modules and FEX-Emu's module in the app, and from the survey of their third-party code in `docs/design/runtime-macos-harness.md` section 10. Section 5 allows twelve more permissive licenses that ask for a notice, NCSA, TU-Berlin-2.0, Unicode-DFS-2016, ICU, IJG, OLDAP-2.8, libpng-2.0, libtiff, BSD-4.3TAHOE, X11, ISC-Veillard and MIT-Khronos-old, with the notices of range-v3 and OpenLDAP that releases reproduce, and names FEX-Emu's Cephes under its author's permission of BSD terms, which recelilious accepted on 2026-11-21. Section 4 records that FFmpeg's GPL-2.0-or-later file `libavutil/aarch64/crc.S` is left out of the build, and CI fails if its symbol appears in a module. Section 6 registers every component of the PE modules' third-party code. Section 12 adds the SPDX sources. recelilious decided on 2026-11-30 that the LGPL libraries inside the Wine fork are covered under section 3 like Wine's own LGPL code, and that the University of California's advertising clauses in libtiff's `tif_lzw.c` and OpenLDAP's `include/ldap_queue.h` are handled under the University's withdrawal of that clause, with the acknowledgments kept in the notices; BSD-4-Clause is not added to section 5. |
| 1.12 | 2026-12-04 | Accepted by recelilious. Comes from stage M5.2, the first stage that builds and ships the DXMT fork. Section 3 has releases and the public artifacts of the `ios` CI job carry the source of LLVM 15, whose static libraries are linked into DXMT's `winemetal.so`. Section 5 allows Spencer-94 and Unicode, Inc.'s notice of 2001 to 2004, both in LLVM's Support library. Section 6 registers LLVM 15.0.7, also as a build tool, and the code of other projects that the DXMT fork carries and that ships. Section 12 adds the sources. |
| 1.13 | 2026-12-17 | Accepted by recelilious, together with C-0011 1.8. Registers in section 6 actions/download-artifact, which the `publish` job of C-0011 section 4 uses to take the release's assets from the `release` job. |
| 1.14 | 2026-12-22 | Accepted by recelilious, together with C-0007 1.5. Section 7 adds OpenSteamClient/OpenSteamworks, from which C-0007 section 6 lets one separate session read interface facts and from which Paneport takes no code. |
| 1.15 | 2026-12-23 | Accepted by recelilious. Comes from the work that lets Windows programs draw text, the first that ships Wine's fonts. Section 5 allows Bitstream-Vera for fonts only. Section 6 registers the Bitstream Vera Sans outlines in Wine's two Tahoma fonts. Wine's other fonts fall under Wine's row, and FreeType has its row since version 1.0. |
| 1.16 | 2026-12-31 | Accepted by recelilious, together with C-0009 1.9 and C-0011 1.16. Comes from stage S8.4.8, which gives Windows programs Chinese, Japanese and Korean letters. Section 6 registers Noto Sans CJK, the font with which Windows programs show Chinese, Japanese and Korean letters. Section 5 allows OFL-1.1 for fonts since version 1.2. Section 12 adds the source. |
| 1.17 | 2026-12-31 | Accepted by recelilious, together with C-0004 1.14, C-0011 1.17 and C-0012 1.3. Comes from recelilious's request of 2026-12-31 for a web site for players. Section 6 registers actions/deploy-pages, with which the `deploy` job of C-0011 section 4 publishes the site. Section 12 adds the source. |
| 1.18 | 2027-01-02 | Accepted by recelilious. Comes from a small test that recelilious allowed on 2027-01-02, before Direct3D 11 is finished: whether Mesa's Vulkan driver KosmicKrisp runs on the iPhone, so that Direct3D 9 can go through Vulkan. Section 6 registers Mesa, for that test alone, and the tools that only CI uses to build it. Section 12 adds the sources. |

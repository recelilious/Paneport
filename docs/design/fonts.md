# Fonts and text

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-22T21:26Z |

How a Windows program's text gets onto the screen: the FreeType that the Unix side of Wine links, the fonts that the app carries, how a prefix gets them, and what proves it. It belongs to stage L8 ([brief](stages/L8-dock-alpha.md)), whose launcher a player must be able to read.

## 1. What was missing

Wine draws the outlines of a font with FreeType, in two places that share no code: `dwrite.so` for DirectWrite, and `win32u.so` for GDI. Until this change both builds of the Wine fork passed `--without-freetype`, so neither library could open a font, and the app carried no font. The calls of a program mostly still succeed in that state, and nothing appears: a launcher, a settings window or an error box shows its frames and no words.

This change brings the DirectWrite half. **GDI text still does not appear.** `win32u.so` keeps its lists of fonts in `dlls/win32u/font.c`, which M8.1 rewrites for several processes ([pseudo-processes.md](pseudo-processes.md) appendix A.3), so its half follows that change (section 7).

## 2. FreeType

`eng/mac/build-freetype.sh --platform macos|ios` builds a static library from FreeType's release, which `eng/toolchain.json` pins as `freetype` by its URL and SHA-256. FreeType is used under the FTL (C-0003 section 5). `eng/mac/build-wine.sh` and `eng/mac/build-wine-ios.sh` call the script, and their cache keys cover its pin, the script and `eng/freetype/`.

**Static, not a framework.** C-0009 section 2 lists the frameworks of the app, and FreeType is not one of them. Wine's usual way, `dlopen` of a shared FreeType, would need one. The library is linked with `-load_hidden`, so none of its symbols leaves `dwrite.so`, and both build scripts fail when one does.

**The source goes with it.** `dwrite.so` is under the LGPL, and an LGPL library that has another project's code linked into it needs the source of that code too (C-0003 section 3). So `eng/mac/stage-source-releases.sh` puts FreeType's pinned release beside the builds, as it does LLVM's for `winemetal.so` ([release-engineering.md](release-engineering.md) section 6).

**What is in it.** FreeType's build takes a list of modules and a list of options, `eng/freetype/paneport-ftmodule.h` and `paneport-ftoption.h`:

| Part | In | Why |
|---|---|---|
| TrueType, CFF, Type 1 and Windows bitmap drivers, with their helpers | Yes | The formats that Windows programs ship and that Wine's own fonts have. The bitmap driver is for the `.fon` and `.fnt` files that a program brings. |
| The smooth and the monochrome renderer | Yes | Wine asks for both. |
| The automatic hinter | No | Windows has none; a font is drawn by its own instructions or without any. |
| zlib, LZW, bzip2, Brotli, PNG, HarfBuzz, SVG | No | Each adds another project's code or needs it. Compressed bitmap fonts of X11 and WOFF files are not Windows fonts. Color bitmap glyphs stay out as well. |
| Properties from the environment | No | A variable of the host must not change how a font looks. |

The library has about 0.5 MB of code (503,882 bytes in a build for Linux on x86-64) and no writable data. In the iOS app `wine_dwrite.framework`, which did not exist before, takes 498,772 bytes, FreeType included, and 255,679 in the .ipa.

## 3. dwrite.so

The Wine fork's configure takes `--with-freetype=static` with `FREETYPE_CFLAGS` and `FREETYPE_LIBS`, and defines `HAVE_STATIC_FREETYPE` in place of `SONAME_LIBFREETYPE`. `win32u` looks at the second name only, so its FreeType code stays out of the build until its half lands.

**Each font object has a FreeType library of its own.** Upstream has one library for the process, made at the attach and destroyed at the detach. In the app every Windows process shares the one `dwrite.so`, so the detach of one process would destroy the fonts of the others, and FreeType allows one thread at a time to open or close a face of a library. With a library for each object the Unix side has no state at file scope, needs no lock, and a process's end touches nobody else. It costs little: a library and an open Tahoma with 95 drawn letters take 28,080 bytes together (measured on Linux with FreeType's default allocator), of which the library is 1,680. The font file itself is mapped by the PE side, as before.

## 4. The fonts

The app carries the fonts that Wine's build makes, in `wine/fonts/`: six TrueType files of 327,708 bytes together, and the 50 bitmap fonts (`.fon`) that `sfnt2fon` makes of the other seven, 483,152 bytes. In the .ipa all of them take 325,219 bytes, so text costs the app 1.3 MB installed and 0.6 MB to download, next to a .ipa of 164 MB (the build of [#233](https://github.com/recelilious/Paneport/pull/233), run 51276327220). They are Wine's, under the LGPL-2.1-or-later; `eng/release/texts/Wine-fonts.txt` holds the copyright line of each for the notices, and `eng/mac/build-wine.sh` fails when a line is missing. The outlines of its Tahoma and Tahoma Bold are based on Bitstream Vera Sans, whose license the notices carry (C-0003 sections 5 and 6). No font of Microsoft's is in the app.

**In the prefix.** DirectWrite's system collection holds the files that the registry names under `HKLM\Software\Microsoft\Windows NT\CurrentVersion\Fonts`, and nothing else; a name without a path is a file of `C:\windows\Fonts`. Wine fills that key from `win32u`, which has no fonts yet. So `eng/mac/make-template-prefix.sh` puts the six TrueType fonts, which have outlines, into `C:\windows\Fonts` and writes their values: Tahoma, Tahoma Bold, Marlett, Symbol, Webdings and Wingdings. The bitmap fonts are for GDI; DirectWrite cannot draw them. Like the PE modules, the fonts are not in the template twice: the marker lists each with its source in the bundle's `wine/fonts/`, and the installer copies it ([runtime-ios.md](runtime-ios.md) section 7).

**A font that is not there.** Most programs ask for Segoe UI or Arial. When a text layout names a family that the collection lacks, Wine's fallback takes Tahoma for Latin and Cyrillic letters, and as a last resort for letters that its table has no family for, so the words appear in another shape.

## 5. The test

`text.exe` ([tests/win32](../../tests/win32/README.md)) draws one word in Tahoma into memory and needs no display. With the argument `directwrite` it checks what came out and not what the calls returned: that the system's collection has the family, that a layout gives `WWWW` more than twice the width of `iiii`, that a layout in a family that no system has does the same, that the outlines of the word have as many contours as its letters do, and that a drawn glyph run changes a plausible number of pixels. With `gdi` it checks the extents and the pixels of `TextOutW`. The numbers depend on the version of the font, so the program prints them only when a check on them fails.

The case `text_directwrite` runs it in every mode, in single and pool mode from the tree of the app's shape, so that `dwrite.so`, the fonts and the marker's list come as the app has them ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.5). There is no case for `gdi` yet, because it would fail.

## 6. Limits

- **No Chinese, Japanese or Korean letters, and no Arabic, Hebrew, Thai or emoji.** Wine's fonts have none, and its fallback names families that the app does not carry. A program that ships its own fonts draws what they hold.
- **A program that looks for a family by name** and takes no fallback finds only the six above.
- **A prefix that is already installed gets the fonts but not their registry values,** because an update of the template leaves the registry alone ([runtime-ios.md](runtime-ios.md) section 7). Its DirectWrite text stays missing until a rule of the marker can add values.
- **Not yet verified on device:** all of it. CI proves the macOS build, and that the iOS library links and is in the bundle.
- **The memory that text takes in a running game is not measured.** The harness reads no footprint of the process, so only the figures of section 3 are known.

## 7. What is left

GDI: `win32u.so` with the same static library, on top of M8.1's change of `font.c`; then the case `text_gdi`. Its FreeType library is one for the app, under its own lock, which fits because the fonts of GDI are shared there. After that `win32u` can fill the registry's list itself, and the values of the template are only what a session finds before it has run.

## 8. Sources

- FreeType 2.15.0, `docs/INSTALL.ANY` and `docs/FTL.TXT`: <https://github.com/freetype/freetype/tree/VER-2-15-0/docs>
- FreeType's note on threads, in the reference of `FT_Library`: <https://freetype.org/freetype2/docs/reference/ft2-library_setup.html>
- Wine 11.20, `dlls/dwrite/freetype.c`, `dlls/dwrite/main.c`, `dlls/dwrite/layout.c`, `dlls/dwrite/analyzer.c` and `fonts/`, in the Wine fork.

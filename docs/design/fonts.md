# Fonts and text

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-24T05:26Z |

How a Windows program's text gets onto the screen: the FreeType that the Unix side of Wine links, the fonts that the app carries, how a prefix gets them, how GDI finds and draws them, and what proves it. It belongs to stage L8 ([brief](stages/L8-dock-alpha.md)), whose launcher a player must be able to read.

## 1. What was missing

Wine draws the outlines of a font with FreeType, in two places that share no code: `dwrite.so` for DirectWrite, and `win32u.so` for GDI. At first both builds of the Wine fork passed `--without-freetype`, so neither library could open a font, and the app carried no font. The calls of a program mostly still succeeded in that state, and nothing appeared: a launcher, a settings window or an error box showed its frames and no words.

The DirectWrite half came first. **GDI text did not appear at all** after it, because `win32u.so` keeps its lists of fonts in `dlls/win32u/font.c`, which M8.1 had to rewrite for several processes ([pseudo-processes.md](pseudo-processes.md) appendix A.3). The GDI half followed that change, and this document describes both.

## 2. FreeType

`eng/mac/build-freetype.sh --platform macos|ios` builds a static library from FreeType's release, which `eng/toolchain.json` pins as `freetype` by its URL and SHA-256. FreeType is used under the FTL (C-0003 section 5). `eng/mac/build-wine.sh` and `eng/mac/build-wine-ios.sh` call the script, and their cache keys cover its pin, the script and `eng/freetype/`.

**Static, not a framework.** C-0009 section 2 lists the frameworks of the app, and FreeType is not one of them. Wine's usual way, `dlopen` of a shared FreeType, would need one. The library is linked with `-load_hidden` into `dwrite.so` and into `win32u.so`, so each has a copy of its own and none of its symbols leaves either. Both build scripts fail when one does, and when a library does not hold FreeType at all, which Wine's build allows.

**The source goes with it.** `dwrite.so` and `win32u.so` are under the LGPL, and an LGPL library that has another project's code linked into it needs the source of that code too (C-0003 section 3). So `eng/mac/stage-source-releases.sh` puts FreeType's pinned release beside the builds, as it does LLVM's for `winemetal.so` ([release-engineering.md](release-engineering.md) section 6).

**What is in it.** FreeType's build takes a list of modules and a list of options, `eng/freetype/paneport-ftmodule.h` and `paneport-ftoption.h`:

| Part | In | Why |
|---|---|---|
| TrueType, CFF, Type 1 and Windows bitmap drivers, with their helpers | Yes | The formats that Windows programs ship and that Wine's own fonts have. The bitmap driver is for the `.fon` and `.fnt` files of Wine and of a program. |
| The smooth and the monochrome renderer | Yes | Wine asks for both. |
| The automatic hinter | No | Windows has none; a font is drawn by its own instructions or without any. |
| zlib, LZW, bzip2, Brotli, PNG, HarfBuzz, SVG | No | Each adds another project's code or needs it. Compressed bitmap fonts of X11 and WOFF files are not Windows fonts. Color bitmap glyphs stay out as well. |
| Properties from the environment | No | A variable of the host must not change how a font looks. |

The library has about 0.5 MB of code (503,882 bytes in a build for Linux on x86-64) and no writable data. In the iOS app `wine_dwrite.framework`, which did not exist before DirectWrite's half, takes 498,772 bytes, FreeType included, and 255,679 in the .ipa. `win32u.so` gets the same code, so these figures are an estimate of what it grows by; its own size with FreeType has not been measured.

## 3. dwrite.so

The Wine fork's configure takes `--with-freetype=static` with `FREETYPE_CFLAGS` and `FREETYPE_LIBS`, and defines `HAVE_STATIC_FREETYPE` in place of `SONAME_LIBFREETYPE`. The FreeType code of `dwrite` and of `win32u` builds with either of the two names.

**Each font object has a FreeType library of its own.** Upstream has one library for the process, made at the attach and destroyed at the detach. In the app every Windows process shares the one `dwrite.so`, so the detach of one process would destroy the fonts of the others, and FreeType allows one thread at a time to open or close a face of a library. With a library for each object the Unix side has no state at file scope, needs no lock, and a process's end touches nobody else. It costs little: a library and an open Tahoma with 95 drawn letters take 28,080 bytes together (measured on Linux with FreeType's default allocator), of which the library is 1,680. The font file itself is mapped by the PE side, as before.

## 4. The fonts, and GDI

The app carries the fonts that Wine's build makes, in `wine/fonts/`: six TrueType files of 327,708 bytes together, and the 50 bitmap fonts (`.fon`) that `sfnt2fon` makes of the other seven, 483,152 bytes. In the .ipa all of them take 325,219 bytes, next to a .ipa of 164 MB (the build of [#233](https://github.com/recelilious/Paneport/pull/233), run 51276327220). They are Wine's, under the LGPL-2.1-or-later; `eng/release/texts/Wine-fonts.txt` holds the copyright line of each for the notices, and `eng/mac/build-wine.sh` fails when a line is missing. The outlines of its Tahoma and Tahoma Bold are based on Bitstream Vera Sans, whose license the notices carry (C-0003 sections 5 and 6). No font of Microsoft's is in the app.

**In the prefix.** `eng/mac/make-template-prefix.sh` puts the six TrueType fonts, which have outlines, into `C:\windows\Fonts` and writes their values under `HKLM\Software\Microsoft\Windows NT\CurrentVersion\Fonts`: Tahoma, Tahoma Bold, Marlett, Symbol, Webdings and Wingdings. DirectWrite's system collection holds the files that this key names, and nothing else; a name without a path is a file of `C:\windows\Fonts`. DirectWrite cannot draw the bitmap fonts. Like the PE modules, the fonts are not in the template twice: the marker lists each with its source in the bundle's `wine/fonts/`, and the installer copies it ([runtime-ios.md](runtime-ios.md) section 7).

**What GDI's list holds.** Every process builds its list at its start from:

- the files of `C:\windows\Fonts`, which are the six above and whatever a program puts there;
- the folders of the registry value `Path` under `HKCU\Software\Wine\Fonts`, which the app does not set;
- the bitmap fonts that the registry names (`FONTS.FON` and its two companions, and the values that `win32u` writes under the key above for the code page and the resolution), each taken by its name from `wine/fonts/`.

It does **not** list the fonts of the system that the runtime runs on. macOS and iOS have hundreds, which are not the fonts of Windows, and a program's look would depend on the device. It does not scan `wine/fonts/` as upstream does either: every process would open some 56 files at its start, and upstream writes each file it finds there to the registry with its path, which on the phone is the path of the bundle and changes with each install. `win32u` therefore writes no value for the TrueType fonts, and the template's own values stay what DirectWrite reads.

**What processes share.** Since M8.1 each process has its own lists, realized fonts and font handles. All of them use one FreeType library, one set of mapped font files and one lock, `font_lock`, under which `font.c` calls the backend, also for the three calls that upstream makes without it (`GetCharWidthInfo`, `GetFontData` and `GetFontUnicodeRanges`), because FreeType allows one thread at a time on a face. The options of smoothing are read once for the session. At the end of a process the reaper frees its faces under `font_lock`; while another thread holds the lock it comes back later.

**Smoothing.** When the registry has no `FontSmoothing` value, text is smoothed with 17 levels of gray, as `SPI_GETFONTSMOOTHING` already answers that it is; `0` turns it off, and `FontSmoothingType` 2 still asks for ClearType. A request for `CLEARTYPE_QUALITY` comes out gray too, unless the registry names a `FontSmoothingOrientation`. `NONANTIALIASED_QUALITY` gives hard edges. Gray and not colored edges, because the picture is scaled on the phone and colored edges would show.

**The font's gasp table is not asked.** Wine's Tahoma asks for no smoothing up to 16 ppem (up to 8: nothing, up to 16: hinting only), which covers the text of most buttons. Measured natively on Windows 11 on 2026-12-24, with smoothing of the type ClearType, which is the default: Microsoft's Tahoma, whose table asks for no gray smoothing from 9 to 16 pixels, gets colored edges at 11 to 16 pixels for `DEFAULT_QUALITY` and `CLEARTYPE_QUALITY`, and hard ones for `ANTIALIASED_QUALITY`. So Windows ignores the table for what a program gets that asks for nothing, and we draw gray there in place of ClearType. For an explicit `ANTIALIASED_QUALITY` we differ on purpose: Windows would draw hard edges at 9 to 16 pixels, we draw smooth, for one rule and because the picture is scaled. A gray glyph is always drawn from the outline: Wine loads no embedded one-bit strike for it, only for unsmoothed text.

**A font that is not there.** Most programs ask for Segoe UI or Arial. When a text layout names a family that DirectWrite's collection lacks, Wine's fallback takes Tahoma for Latin and Cyrillic letters, and as a last resort for letters that its table has no family for, so the words appear in another shape. A game that ships its own letters adds them with `AddFontResourceEx` or `AddFontMemResourceEx`, and both engines read the file that it gives.

**What GDI takes instead.** For a face that is not there, and for one that lacks the charset that the program asks for, `win32u` takes Tahoma when it has the charset, else another font with outlines that has it, such as one of the game's own, and Tahoma again when no font has it. Upstream would go on with an empty charset and the first name of the list, which is Marlett, whose letters are the signs of window buttons: upstream's list has the fonts of the system, and ours has not. In a session with a Chinese, Japanese or Korean code page it would take a bitmap font even before that. A program that asks for `SYMBOL_CHARSET` still gets Marlett.

**The charset of the font** that stands in is the one that the program asked for, or that of the session for `DEFAULT_CHARSET`, although Tahoma may not cover it. The A functions, such as `TextOutA`, read the program's text with the code page of that charset. With another one, two bytes of Chinese text would become two wrong letters; so they are one letter, for which Tahoma has an empty box. A font that is there and does not cover the session's code page reports the session's charset too, unless it is a symbol font. Windows 11 with code page 936 reads the text of the A functions in the same way in all these cases, measured natively on 2026-12-24. It then still reports the charset 0 for some fonts, such as Arial, where we report 134.

## 5. The tests

`text.exe` ([tests/win32](../../tests/win32/README.md)) draws into memory and needs no display. With the argument `directwrite` it checks what came out and not what the calls returned: that the system's collection has Tahoma, that a layout gives `WWWW` more than twice the width of `iiii`, that a layout in a family that no system has does the same, that the outlines of the word have as many contours as its letters do, and that a drawn glyph run changes a plausible number of pixels. With `gdi` it checks the face, the extents and the pixels of `TextOutW`; that text of 11 pixels has pixels that are neither black nor white, and none with `NONANTIALIASED_QUALITY`; that GDI lists Tahoma and, under Wine, no family but those of Wine's own fonts; that a face which is not there is replaced by a font with letters, under Wine by Tahoma, for nine charsets that Tahoma does not cover and for the default one, and that the font has the charset asked for; and that a font which the program writes itself, with one square glyph, is the chosen one and draws four squares after `AddFontMemResourceEx`. The numbers depend on the version of the font, so the program prints them only when a check on them fails.

`proc_text.exe` draws with GDI in three processes at once: the program and two children of it, one of which ends by itself while the other is terminated as it draws. Each process compares every picture with its first one, pixel for pixel, in 16 sizes of Tahoma and a bitmap font, and the program goes on after each end.

The cases `text_directwrite` and `text_gdi` run `text.exe`, in single and pool mode from the tree of the app's shape, so that the libraries, the fonts and the marker's list come as the app has them ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.5). A run by hand in multi mode takes the plain install; CI runs only those cases there that name multi mode, and these do not. `text_gdi_pair` runs `proc_text.exe`, in multi mode too. Each has a twin `x86_` for the i686 build. `text_gdi_chinese` runs `text_gdi` in a session with the locale `zh_CN.UTF-8` and checks that the code page is 936. The other three East Asian locales of the settings page have no case.

## 6. Limits

- **No Chinese, Japanese or Korean letters, and no Arabic, Hebrew, Thai or emoji.** Wine's fonts have none, and its fallback names families that the app does not carry. A program that ships its own fonts draws what they hold.
- **A program that looks for a family by name** and takes no fallback finds only Wine's: the six above, and for GDI also the bitmap families, such as System, MS Sans Serif, Courier and Small Fonts.
- **No ClearType and no smoothing by the font's wish**, as section 4 says.
- **`RemoveFontMemResourceEx` does nothing,** as in upstream Wine; the font goes with its process.
- **A prefix that is already installed gets the fonts but not their registry values,** because an update of the template leaves the registry alone ([runtime-ios.md](runtime-ios.md) section 7). GDI scans `C:\windows\Fonts` and draws there all the same; DirectWrite's text stays missing until a rule of the marker can add values.
- **Not yet verified:** the GDI half on a phone. On a Mac it passed `text_gdi` and `text_gdi_pair`, with their twins, in the trial [#267](https://github.com/recelilious/Paneport/pull/267) of 2026-12-24, whose Wine fork stood at `ee63c8c`. The choice of Tahoma for a missing font, the case `text_gdi_chinese` and the build for iOS came after it, and first run in the pull request that joins them. On a workstation, `text.exe` and `proc_text.exe` passed on Windows for x86-64 and i686, the fork's `freetype.c` rendered Wine's Tahoma and the test's font in a small harness on Linux, `font.c` and `freetype.c` compile for syntax, and the code of `font.c` that looks for a font chose Tahoma in a second harness on Linux, for each of the charsets and for code page 936, with a list like that of the app. DirectWrite's half is proven on macOS by CI and not on a device.
- **The memory that text takes in a running game is not measured.** The harness reads no footprint of the process, so only the figures of section 3 are known.

## 7. What is left

The run on a phone. DirectWrite's collection still takes its files from the values that the template writes, since `win32u` writes none for the fonts of `C:\windows\Fonts`.

## 8. Sources

- FreeType 2.15.0, `docs/INSTALL.ANY` and `docs/FTL.TXT`: <https://github.com/freetype/freetype/tree/VER-2-15-0/docs>
- FreeType's note on threads, in the reference of `FT_Library`: <https://freetype.org/freetype2/docs/reference/ft2-library_setup.html>
- Wine 11.20, `dlls/dwrite/freetype.c`, `dlls/dwrite/main.c`, `dlls/dwrite/layout.c`, `dlls/dwrite/analyzer.c`, `dlls/win32u/font.c`, `dlls/win32u/freetype.c` and `fonts/`, in the Wine fork.

# Fonts and text

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-24T05:26Z |

How a Windows program's text gets onto the screen: the FreeType that the Unix side of Wine links, the fonts that the app carries, how a prefix gets them, how GDI finds and draws them, the font and the names for Chinese, Japanese and Korean letters (stage S8.4.8), and what proves it. It belongs to stage L8 ([brief](stages/L8-dock-alpha.md)), whose launcher a player must be able to read.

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

The app carries the fonts that Wine's build makes, and since S8.4.8 one font more, for East Asian letters (below), all in `wine/fonts/`. Wine's are six TrueType files of 327,708 bytes together, and the 50 bitmap fonts (`.fon`) that `sfnt2fon` makes of the other seven, 483,152 bytes. In the .ipa all of Wine's take 325,219 bytes, next to a .ipa of 164 MB (the build of [#233](https://github.com/recelilious/Paneport/pull/233), run 51276327220). They are Wine's, under the LGPL-2.1-or-later; `eng/release/texts/Wine-fonts.txt` holds the copyright line of each for the notices, and `eng/mac/build-wine.sh` fails when a line is missing. The outlines of its Tahoma and Tahoma Bold are based on Bitstream Vera Sans, whose license the notices carry (C-0003 sections 5 and 6). No font of Microsoft's is in the app.

**In the prefix.** `eng/mac/make-template-prefix.sh` puts the fonts that have outlines, Wine's six and `NotoSansCJK-Regular.ttc`, into `C:\windows\Fonts` and writes their values under `HKLM\Software\Microsoft\Windows NT\CurrentVersion\Fonts`: Tahoma, Tahoma Bold, Marlett, Symbol, Webdings, Wingdings and Noto Sans CJK. DirectWrite's system collection holds the files that this key names, and nothing else; a name without a path is a file of `C:\windows\Fonts`. DirectWrite cannot draw the bitmap fonts. Like the PE modules, the fonts are not in the template twice: the marker lists each with its source in the bundle's `wine/fonts/`, and the installer copies it ([runtime-ios.md](runtime-ios.md) section 7).

**What GDI's list holds.** Every process builds its list at its start from:

- the files of `C:\windows\Fonts`, which are the seven above, with every face of the collection among them, and whatever a program puts there;
- the folders of the registry value `Path` under `HKCU\Software\Wine\Fonts`, which the app does not set;
- the bitmap fonts that the registry names (`FONTS.FON` and its two companions, and the values that `win32u` writes under the key above for the code page and the resolution), each taken by its name from `wine/fonts/`.

It does **not** list the fonts of the system that the runtime runs on. macOS and iOS have hundreds, which are not the fonts of Windows, and a program's look would depend on the device. It does not scan `wine/fonts/` as upstream does either: every process would open some 56 files at its start, and upstream writes each file it finds there to the registry with its path, which on the phone is the path of the bundle and changes with each install. `win32u` therefore writes no value for the TrueType fonts, and the template's own values stay what DirectWrite reads.

**What processes share.** Since M8.1 each process has its own lists, realized fonts and font handles. All of them use one FreeType library, one set of mapped font files and one lock, `font_lock`, under which `font.c` calls the backend, also for the three calls that upstream makes without it (`GetCharWidthInfo`, `GetFontData` and `GetFontUnicodeRanges`), because FreeType allows one thread at a time on a face. The options of smoothing are read once for the session. At the end of a process the reaper frees its faces under `font_lock`; while another thread holds the lock it comes back later.

**Smoothing.** When the registry has no `FontSmoothing` value, text is smoothed with 17 levels of gray, as `SPI_GETFONTSMOOTHING` already answers that it is; `0` turns it off, and `FontSmoothingType` 2 still asks for ClearType. A request for `CLEARTYPE_QUALITY` comes out gray too, unless the registry names a `FontSmoothingOrientation`. `NONANTIALIASED_QUALITY` gives hard edges. Gray and not colored edges, because the picture is scaled on the phone and colored edges would show.

**The font's gasp table is not asked.** Wine's Tahoma asks for no smoothing up to 16 ppem (up to 8: nothing, up to 16: hinting only), which covers the text of most buttons. Measured natively on Windows 11 on 2026-12-24, with smoothing of the type ClearType, which is the default: Microsoft's Tahoma, whose table asks for no gray smoothing from 9 to 16 pixels, gets colored edges at 11 to 16 pixels for `DEFAULT_QUALITY` and `CLEARTYPE_QUALITY`, and hard ones for `ANTIALIASED_QUALITY`. So Windows ignores the table for what a program gets that asks for nothing, and we draw gray there in place of ClearType. For an explicit `ANTIALIASED_QUALITY` we differ on purpose: Windows would draw hard edges at 9 to 16 pixels, we draw smooth, for one rule and because the picture is scaled. A gray glyph is always drawn from the outline: Wine loads no embedded one-bit strike for it, only for unsmoothed text.

**A font that is not there.** Most programs ask for Segoe UI or Arial. When a text layout names a family that DirectWrite's collection lacks, Wine's fallback takes Tahoma for Latin and Cyrillic letters, and as a last resort for letters that its table has no family for, so the words appear in another shape. A game that ships its own letters adds them with `AddFontResourceEx` or `AddFontMemResourceEx`, and both engines read the file that it gives.

**What GDI takes instead.** For a face that is not there, and for one that lacks the charset that the program asks for, `win32u` takes Tahoma when it has the charset, else another font with outlines that has it, such as one of the game's own, and Tahoma again when no font has it. Upstream would go on with an empty charset and the first name of the list, which is Marlett, whose letters are the signs of window buttons: upstream's list has the fonts of the system, and ours has not. In a session with a Chinese, Japanese or Korean code page it would take a bitmap font even before that. A program that asks for `SYMBOL_CHARSET` still gets Marlett.

**The charset of the font** that stands in is the one that the program asked for, or that of the session for `DEFAULT_CHARSET`, although Tahoma may not cover it. The A functions, such as `TextOutA`, read the program's text with the code page of that charset. With another one, two bytes of Chinese text would become two wrong letters; so they are one letter, which Tahoma's links draw (below), or a letter that no font has and an empty box. A font that is there and does not cover the session's code page reports the session's charset too, unless it is a symbol font. Windows 11 with code page 936 reads the text of the A functions in the same way in all these cases, measured natively on 2026-12-24. It then still reports the charset 0 for some fonts, such as Arial, where we report 134.

### Chinese, Japanese and Korean letters

Until S8.4.8 no font of the app had them, so a game or its launcher showed boxes in their place.

**The font** is `NotoSansCJK-Regular.ttc` of [notofonts/noto-cjk](https://github.com/notofonts/noto-cjk) at the commit of its tag Sans2.004, `523d033d6cb47f4a80c58a35753646f5c3608a78`: 19,484,784 bytes under the OFL-1.1, one weight, CFF outlines. One file holds ten faces, proportional ("Noto Sans CJK") and half-width ("Noto Sans Mono CJK"), each for Japan, Korea, mainland China, Taiwan and Hong Kong, with the same letters in each and the shapes of its region; the regions share one table of outlines, so the whole costs about 3 MB over one region's file. It has all of GB 2312, GBK but U+2252, Big5 but two signs, Shift-JIS but U+2252 and KS X 1001 but 34 symbols, and no emoji, Thai, Arabic or Hebrew. `eng/toolchain.json` pins it as `noto-sans-cjk` by its URL and SHA-256, `eng/mac/fetch-cjk-font.sh` fetches it, `eng/mac/build-wine.sh` puts it beside Wine's fonts, and the notices carry its copyright line and license. The package scan finds five chance matches of an e-mail address in its outlines, which `eng/release/scan-allowlist.json` lists; a move of the pin renews them. The phone's own fonts were rejected: they lie in a private framework of iOS, and FreeType cannot read the format of the current ones (not verified on a phone), and a Mac holds others, so CI would not test what the phone runs.

**Which name leads where.** `eng/fonts/windows-font-names.reg` lists 71 names, English and native, under `HKCU\Software\Wine\Fonts\Replacements`, which GDI and DirectWrite both read. Each name becomes a family of its own that shares the faces of its family of the font: `EnumFontFamiliesEx` and DirectWrite's collection list it, and `GetTextFace` gives the name that was asked for. A font of that name, in `C:\windows\Fonts` or added by the program, wins.

| Family of the font | Names (and their native forms) |
|---|---|
| Noto Sans Mono CJK SC | SimSun, NSimSun, SimHei, KaiTi, KaiTi_GB2312, FangSong, FangSong_GB2312 |
| Noto Sans CJK SC | Microsoft YaHei, Microsoft YaHei UI, Microsoft YaHei Light, DengXian |
| Noto Sans Mono CJK TC | MingLiU, PMingLiU, DFKai-SB |
| Noto Sans Mono CJK HK | MingLiU_HKSCS |
| Noto Sans CJK TC | Microsoft JhengHei, Microsoft JhengHei UI |
| Noto Sans Mono CJK JP | MS Gothic, MS PGothic, MS UI Gothic, MS Mincho, MS PMincho, their native names with a full-width or a half-width "MS" |
| Noto Sans CJK JP | Meiryo, Meiryo UI, Yu Gothic, Yu Gothic UI, Yu Mincho |
| Noto Sans Mono CJK KR | Gulim, GulimChe, Dotum, DotumChe, Batang, BatangChe, Gungsuh, GungsuhChe |
| Noto Sans CJK KR | Malgun Gothic |

The classic families, which Windows draws two letters wide in a cell of one em, get the half-width faces, and so do their proportional relatives (MS PGothic, PMingLiU, Gulim, Batang), which need the classic height more than narrow Latin letters. The modern families get the proportional faces. A native name that is wrong fails in silence, so `text.exe` holds its own copy of the list.

**A letter that the program's font lacks.**

- **GDI:** Wine's built-in links, which go by family, work once the names exist: every font that is not a symbol font falls back to Tahoma and its links, ordered by the session's code page: 936 mainland China, Taiwan, Japan, Korea; 932 Japan, Taiwan, China, Korea; 949 Korea, Taiwan, Japan, China; 950 Taiwan, China, Japan, Korea; any other Japan, China, Korea, Taiwan. Each face holds every region's letters, so the first decides the shapes. `MS Shell Dlg` is the dialog font of Windows in such a session, SimSun, MS UI Gothic, Gulim or PMingLiU, and Tahoma in any other.
- **DirectWrite,** system fallback: the text's locale picks the shapes: zh-CN and zh-SG mainland China's, zh-TW, zh-HK and zh-MO Taiwan's, ko Korea's, ja Japan's. A locale of another language takes the session's, and Japan's when the session's is none of these. A sign that no family has goes to Tahoma, then to the region's family, else to Tahoma for that one letter, and the text after it is mapped again.
- **GDI+,** which asks MLang for a font of the letter's code pages: code pages outside East Asia first, so that a Cyrillic letter or an apostrophe, which East Asian code pages have too, keeps a Latin font; then, for East Asia, the session's dialog font, then MS UI Gothic, then any.

**What the fork changes, and why.** The font and the names alone draw the letters; the fork's change makes them right. It is nine commits on `paneport/S8.4.8-cjk-text` ([forks.md](forks.md) section 3), 282 lines added and 33 removed in four files.

- `dlls/win32u/freetype.c`: the outlines of a CFF font have cubic curves, which Wine read as quadratic ones, so text drawn through a path, or taken with `GetGlyphOutline`, came out distorted. They are now cubic in `GGO_BEZIER` and two quadratic curves for each cubic one in `GGO_NATIVE`, as Windows 11 gives them. On Linux, with a stand-in font, filled outlines differed from the drawn letters in 9% of their pixels on average before and 0.64% after.
- The same file: the faces "Noto Sans Mono CJK ..." get the metrics of the classic families: ascent 880 and descent 120 of 1000, fixed pitch, and an average width of half an em plus one unit, so that two Latin letters are as wide as a Chinese one at odd sizes too, with a requested width as well. A selected face of this kind is not clipped to that cell; a linked one is loaded with an em no larger than the ascent of the base font, so that Tahoma's cell holds it.
- `dlls/win32u/font.c`: a font that a program adds under one of the names wins, by its native and English name and the "@" names, and `RemoveFontResource` gives the name back; a walk of `EnumFontFamiliesEx` stays whole while fonts come and go. Without the first, a game's own SimHei would be hidden by the replacement.
- `dlls/dwrite/analyzer.c` and `dlls/mlang/mlang.c`: the two rules above. Before them, a layout in zh-CN got Japanese shapes, one sign that no font had turned the Chinese after it into boxes, and GDI+ took the Korean face for Chinese.

**Prefixes that exist** get the file, its value and the names with template version 15 ([runtime-ios.md](runtime-ios.md) section 7), which also brings the changed `dwrite.dll` and `mlang.dll`. A name that the user gave another family keeps it.

## 5. The tests

`text.exe` ([tests/win32](../../tests/win32/README.md)) draws into memory and needs no display. With the argument `directwrite` it checks what came out and not what the calls returned: that the system's collection has Tahoma, that a layout gives `WWWW` more than twice the width of `iiii`, that a layout in a family that no system has does the same, that the outlines of the word have as many contours as its letters do, and that a drawn glyph run changes a plausible number of pixels. With `gdi` it checks the face, the extents and the pixels of `TextOutW`; that text of 11 pixels has pixels that are neither black nor white, and none with `NONANTIALIASED_QUALITY`; that GDI lists Tahoma and, under Wine, no family but those of Wine's own fonts, of the East Asian font and its names; that a face which is not there is replaced by a font with letters, under Wine by Tahoma, but for `MS Shell Dlg` in an East Asian session, for nine charsets that Tahoma does not cover and for the default one, and that the font has the charset asked for; and that a font which the program writes itself, with one square glyph, is the chosen one and draws four squares after `AddFontMemResourceEx`. The numbers depend on the version of the font, so the program prints them only when a check on them fails.

`proc_text.exe` draws with GDI in three processes at once: the program and two children of it, one of which ends by itself while the other is terminated as it draws. Each process compares every picture with its first one, pixel for pixel, in 16 sizes of Tahoma and a bitmap font, and the program goes on after each end.

The modes `cjk`, `cjk-directwrite` and `cjk-gdiplus` check the East Asian letters ([tests/win32/text](../../tests/win32/text)). `cjk` draws with GDI: a Chinese, a Japanese and a Korean letter and a star in Tahoma, Arial, Segoe UI and each name have shapes of their own, none that of a missing letter; every name is listed and returned; the classic families are two columns at sizes 12 to 24 and with a requested width, with their metrics at 16; CFF outlines filled, or drawn through a path, lie within a pixel of the drawn letters; tails are not cut; a linked letter keeps its rows; the shapes are those of the session's region; a font that the program builds under the name SimHei wins and goes again, also while another thread walks the families. `cjk-directwrite` reads the glyphs of a layout with a renderer of its own, and `cjk-gdiplus` draws with GDI+, with a font of its own in a private collection for a Cyrillic letter. A check that Windows itself does otherwise is judged under Wine only and says so: the names that Windows lacks, `GetTextFace`'s name, the rows of a linked letter, DirectWrite's English text and GDI+'s choice of font. `cjk planted` expects U+E0FF, which no font has, not to be a box, so the planted case `text_cjk_box` shows that the check sees one.

The cases `text_cjk_chinese`, `text_cjk_japanese` and `text_cjk_english` run `cjk`, `text_cjk_directwrite` and `text_cjk_gdiplus` with their `_english` twins run the other two, and `x86_text_cjk_chinese` and `x86_text_cjk_directwrite` run the i686 build, all in single and pool mode from the tree of the app's shape.

The cases `text_directwrite` and `text_gdi` run `text.exe`, in single and pool mode from the tree of the app's shape, so that the libraries, the fonts and the marker's list come as the app has them ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.5). A run by hand in multi mode takes the plain install; CI runs only those cases there that name multi mode, and these do not. `text_gdi_pair` runs `proc_text.exe`, in multi mode too. Each has a twin `x86_` for the i686 build. `text_gdi_chinese` runs `text_gdi` in a session with the locale `zh_CN.UTF-8` and checks that the code page is 936. Of the other three East Asian locales of the settings page, only the Japanese one has a case, among those of the East Asian letters.

## 6. Limits

- **Which letters.** No emoji, Arabic, Hebrew or Thai, and no symbol font such as Segoe UI Symbol; a sign that no font has is a box, and the text after it is drawn. No serif or brush shapes: SimSun, MS Mincho, KaiTi and FangSong all look sans-serif. No bold weight; bold is thickened, as Windows does for a font without one.
- **A program that looks for a family by name** and takes no fallback finds Wine's six above, the East Asian families and their 71 names, and for GDI also the bitmap families, such as System, MS Sans Serif, Courier and Small Fonts. Arial and other Latin families are not there.
- **No files of Windows' names.** `C:\windows\Fonts` has no `simsun.ttc` or `msyh.ttc`, and no font says SimSun in its own name table, so a program that opens a font by path finds none of them.
- **CFF, not TrueType.** GDI reports the East Asian names as a device font with PostScript outlines, while Windows' are TrueType, so a program that lists TrueType fonts only does not see them.
- **Metrics.** The classic cells are one em high, so the tails of g, p and y reach below them, and lines without spacing touch. The modern names get lines of 1.448 em instead of about 1.32 on Windows, so a tight label may cut a line. DirectWrite and GDI+ read the line height from the font file (1160 + 288 of 1000), for the classic names too. `tmMaxCharWidth` comes from the font's bounding box and is larger than Windows'. From 500 pixels per em up, the average width can differ from that of A by a pixel. Hangul is 920 of 1000 wide, so Korean text is not exactly two columns. The rule for the classic metrics goes by the family's name, so a game that ships Noto Sans Mono CJK itself gets it too.
- **A linked Chinese letter** in Tahoma is smaller than SimSun's at the same height, at 16 it is 13 wide where Windows has 15. A few tall signs still lose rows when linked, and negative heights clip as upstream Wine does.
- **Shapes by language.** The programs' language of the app is English by default, and then Japanese shapes are drawn for Chinese text. For Chinese shapes a title's language must be set to Chinese. Taking the phone's language is a choice for later. DirectWrite differs from Windows 11 for an English or unknown locale: it takes the session's shapes, where Windows takes Japan's.
- **What Windows does otherwise.** `MS Shell Dlg` becomes SimSun or its like in an East Asian session, so old dialogs change from Tahoma to a half-width face. GDI+ draws a Greek letter with the East Asian font, because Wine's Tahoma claims no Greek code page, where Windows takes Arial. A text in a vertical font that is missing may fall to "@Batang", in Korean shapes. `IMLangFontLink::MapFont` gives a font named `MS Shell Dlg` or `MS UI Gothic`. A program's own call of `MapCharacters` gets Tahoma for one letter where no font has it, not no font.
- **Upstream faults that stay.** A font that GDI has already realized with the same `LOGFONT` stays cached when a program adds or removes a font. In rare cases `RemoveFontResource` leaves a face behind, and then the name does not return to the replacement.
- **Size and memory.** About 16 MB more to download, about 39 MB more on the phone with one set of Windows files, and likely 20 MB more for each game with a set of its own. GDI and DirectWrite map the file, so its pages can be dropped; FreeType holds perhaps 0.3 MB for each open face. A program that copies a font with `GetFontData`, as visual novel engines do, takes 19.5 MB of memory and address space for each copy. None of this is measured on a phone.
- **Unity** tries the names that a game gives it and a built-in list of its own, which no document names; whether it finds these fonts is open. A game that draws boxes on the phone is the case to look at. Unreal and Ren'Py games bring their own fonts, and Ren'Py searches the system's only when the game asks for it (not verified).
- **No ClearType and no smoothing by the font's wish**, as section 4 says.
- **`RemoveFontMemResourceEx` does nothing,** as in upstream Wine; the font goes with its process.
- **Not yet verified:** the GDI half on a phone. On a Mac it passed `text_gdi` and `text_gdi_pair`, with their twins, in the trial [#267](https://github.com/recelilious/Paneport/pull/267) of 2026-12-24, whose Wine fork stood at `ee63c8c`. The choice of Tahoma for a missing font, the case `text_gdi_chinese` and the build for iOS came after it, and first run in the pull request that joins them. On a workstation, `text.exe` and `proc_text.exe` passed on Windows for x86-64 and i686, the fork's `freetype.c` rendered Wine's Tahoma and the test's font in a small harness on Linux, `font.c` and `freetype.c` compile for syntax, and the code of `font.c` that looks for a font chose Tahoma in a second harness on Linux, for each of the charsets and for code page 936, with a list like that of the app. DirectWrite's half is proven on macOS by CI and not on a device.
- **The memory that text takes in a running game is not measured.** The harness reads no footprint of the process, so only the figures of section 3 are known.
- **Not yet verified:** the East Asian letters on a Mac or a phone. `text.exe`'s new modes passed natively on Windows 11 ([tests/win32](../../tests/win32/README.md#on-windows)), which shows that the checks describe Windows; nothing of the fork's change has run in Wine, and the fork was only tried in harnesses on Linux with a stand-in font.

## 7. What is left

The cases of S8.4.8 on the Macs, and the run on a phone: a launcher and a Chinese game that showed boxes, a Unity game that takes the system's fonts, and the size of "Documents & Data" before and after. DirectWrite's collection still takes its files from the values that the template writes, since `win32u` writes none for the fonts of `C:\windows\Fonts`.

## 8. Sources

- FreeType 2.15.0, `docs/INSTALL.ANY` and `docs/FTL.TXT`: <https://github.com/freetype/freetype/tree/VER-2-15-0/docs>
- FreeType's note on threads, in the reference of `FT_Library`: <https://freetype.org/freetype2/docs/reference/ft2-library_setup.html>
- The license of Noto Sans CJK, at the pinned commit: <https://github.com/notofonts/noto-cjk/blob/523d033d6cb47f4a80c58a35753646f5c3608a78/LICENSE>
- Wine 11.20, `dlls/mlang/mlang.c`, `dlls/dwrite/freetype.c`, `dlls/dwrite/main.c`, `dlls/dwrite/layout.c`, `dlls/dwrite/analyzer.c`, `dlls/win32u/font.c`, `dlls/win32u/freetype.c` and `fonts/`, in the Wine fork.

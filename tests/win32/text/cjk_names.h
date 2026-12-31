// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The names under which Windows programs ask for a font of Chinese, Japanese or Korean, and the
// families of the app's font that stand for them. This is the test's own copy of
// eng/fonts/windows-font-names.reg: a name that is wrong there does not come out here.

#ifndef PP_TEXT_CJK_NAMES_H
#define PP_TEXT_CJK_NAMES_H

#include <stdbool.h>
#include <stddef.h>

#include <windows.h>

extern const WCHAR *const pp_cjk_names[];
extern const size_t pp_cjk_name_count;

// Whether the family is one of the names above or one of the ten of Noto Sans CJK.
bool pp_is_cjk_family(const WCHAR *family);

// Whether EnumFontFamiliesExW gives a family of this name.
bool pp_has_family(HDC context, const WCHAR *family);

// The East Asian dialog font that a session of this ANSI code page takes: the one that 'MS Shell
// Dlg' stands for there, and MS UI Gothic in a session of another code page, whose East Asian
// letters are those of Japan.
const WCHAR *pp_session_dialog_font(unsigned code_page);

#endif

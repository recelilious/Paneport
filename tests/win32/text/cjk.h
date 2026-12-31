// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The modes of text.exe for Chinese, Japanese and Korean letters (docs/design/fonts.md section 5):
// cjk draws with GDI, cjk-directwrite with DirectWrite and cjk-gdiplus with GDI+. Each draws into
// memory. The checks that Windows would not pass run only under Wine, and the lines of a run on
// Windows say which were not judged.

#ifndef PP_TEXT_CJK_H
#define PP_TEXT_CJK_H

#include <stdbool.h>

#include "canvas.h"
#include "check_group.h"
#include "test_output.h"

// With planted, the letters that must not be a box include U+E0FF, which no font has, so that the
// run fails and shows that the check sees a box.
void pp_check_cjk(struct pp_test_run *run, bool planted);
// The checks of the program's own fonts, which pp_check_cjk runs last: a font that the program
// adds under a name of the list wins and goes again, also while another thread lists the fonts.
void pp_check_cjk_added(struct pp_test_run *run, const struct pp_canvas *canvas);
void pp_check_cjk_directwrite(struct pp_test_run *run);
void pp_check_cjk_gdiplus(struct pp_test_run *run);

#endif

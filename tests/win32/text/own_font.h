// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A font of the program's own, as a game brings letters that the system lacks: a TrueType file
// that this program writes, with one glyph, a square, for the letter A. The square is 0.8 em
// wide and high and its advance is one em, so that a picture of the letter shows whether the
// program's font drew it.

#ifndef PP_TEXT_OWN_FONT_H
#define PP_TEXT_OWN_FONT_H

#include <stdbool.h>

#include <windows.h>

#define PP_OWN_FILE_SIZE 1024U

// The code pages that the font says it has, as bits of ulCodePageRange1: Latin 1, and Chinese
// as in mainland China, for which GDI also gives the family a vertical face.
#define PP_OWN_LATIN 0x00000001U
#define PP_OWN_CHINESE 0x00040001U

struct pp_own_font {
    // The family and full name in English, at most 31 characters.
    const WCHAR *family;
    // The family and full name in Chinese as in mainland China, or NULL.
    const WCHAR *native;
    unsigned long code_pages;
};

// Writes the font into a zeroed buffer of PP_OWN_FILE_SIZE bytes and returns its size.
DWORD pp_write_own_font(BYTE *file, const struct pp_own_font *font);

#endif

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "own_font.h"

#include <stdint.h>
#include <string.h>
#include <wchar.h>

#define OWN_TABLES 10U

// The tables are in the units of the format, in big endian words.
// OS/2, version 1: a regular font, 800 units above the baseline and 200 below it. The words of its
// code pages are written by the caller.
static const uint16_t k_os2[] = {
    1,      1000,   400,    5,      0,   650,    600, 0,   75,  650, 600, 0, 350, 50, 260,
    0,      0,      0,      0,      0,   0,      0,   1,   0,   0,   0,   0, 0,   0,  0x504E,
    0x5054, 0x0040, 0x0041, 0x0041, 800, 0xFF38, 0,   800, 200, 0,   1,   0, 0,
};
// Where ulCodePageRange1 stands, in words.
#define OS2_CODE_PAGES 39U
// cmap: Unicode for Windows, format 4, which maps A to glyph 1.
static const uint16_t k_cmap[] = {
    0, 1, 3, 1, 0, 12, 4, 32, 0, 4, 4, 1, 0, 0x0041, 0xFFFF, 0, 0x0041, 0xFFFF, 0xFFC0, 1, 0, 0,
};
// glyf: glyph 1, one contour of four points from (100, 0) to (900, 800). Glyph 0 is empty.
static const uint16_t k_glyf[] = {
    1, 100, 0, 900, 800, 3, 0, 0x0101, 0x0101, 100, 0, 800, 0, 0, 800, 0, 0xFCE0, 0,
};
// head: 1000 units to the em, short offsets in loca. The third and fourth words are the checksum
// of the file, which is written last.
static const uint16_t k_head[] = {
    1, 0, 1, 0, 0,   0, 0x5F0F, 0x3CF5, 0x000B, 1000, 0, 0, 0, 0,
    0, 0, 0, 0, 100, 0, 900,    800,    0,      8,    2, 0, 0,
};
static const uint16_t k_hhea[] = {
    1, 0, 800, 0xFF38, 0, 1000, 100, 100, 900, 1, 0, 0, 0, 0, 0, 0, 0, 2,
};
static const uint16_t k_hmtx[] = {1000, 0, 1000, 100};
static const uint16_t k_loca[] = {0, 0, 18};
static const uint16_t k_maxp[] = {1, 0, 2, 4, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0};
static const uint16_t k_post[] = {3, 0, 0, 0, 0xFF9C, 50, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0};

static void put_word(BYTE *at, unsigned value) {
    at[0] = (BYTE)(value >> 8U);
    at[1] = (BYTE)value;
}

static void put_long(BYTE *at, uint32_t value) {
    put_word(at, value >> 16U);
    put_word(at + 2, value);
}

static uint32_t checksum(const BYTE *data, size_t size) {
    uint32_t sum = 0U;
    for (size_t i = 0U; i < size; i++) {
        sum += (uint32_t)data[i] << (24U - (8U * (i % 4U)));
    }
    return sum;
}

// One record of the name table: which name, in which language, and its text.
struct record {
    unsigned language;
    unsigned name;
    const WCHAR *text;
};

// The name table: family, style, unique name, full name, version and PostScript name in English,
// and the family and full name in Chinese when the font has them. The records are in the order of
// their language and then of their name, as the format wants them.
static size_t write_names(BYTE *table, const struct pp_own_font *font) {
    const struct record records[] = {
        {0x0409U, 1U, font->family},   {0x0409U, 2U, L"Regular"},
        {0x0409U, 3U, font->family},   {0x0409U, 4U, font->family},
        {0x0409U, 5U, L"Version 1.0"}, {0x0409U, 6U, L"PaneportSquare"},
        {0x0804U, 1U, font->native},   {0x0804U, 4U, font->native},
    };
    const unsigned count = font->native != NULL ? 8U : 6U;
    const unsigned strings = 6U + (12U * count);
    unsigned used = 0U;
    put_word(table, 0U);
    put_word(table + 2, count);
    put_word(table + 4, strings);
    for (unsigned i = 0U; i < count; i++) {
        BYTE *record = table + 6U + ((size_t)i * 12U);
        const unsigned length = (unsigned)wcslen(records[i].text);
        put_word(record, 3U);     // Windows
        put_word(record + 2, 1U); // Unicode
        put_word(record + 4, records[i].language);
        put_word(record + 6, records[i].name);
        put_word(record + 8, length * 2U);
        put_word(record + 10, used);
        for (unsigned c = 0U; c < length; c++) {
            put_word(table + strings + used + ((size_t)c * 2U), records[i].text[c]);
        }
        used += length * 2U;
    }
    return (size_t)strings + used;
}

DWORD pp_write_own_font(BYTE *file, const struct pp_own_font *font) {
    // In the order of their tags, as the format wants them.
    const struct {
        const char *tag;
        const uint16_t *words;
        size_t count;
    } tables[OWN_TABLES] = {
#define TABLE(tag, words) {tag, words, sizeof(words) / sizeof((words)[0])}
        TABLE("OS/2", k_os2),  TABLE("cmap", k_cmap), TABLE("glyf", k_glyf), TABLE("head", k_head),
        TABLE("hhea", k_hhea), TABLE("hmtx", k_hmtx), TABLE("loca", k_loca), TABLE("maxp", k_maxp),
        {"name", NULL, 0U},    TABLE("post", k_post),
#undef TABLE
    };
    size_t offset = 12U + (16U * OWN_TABLES);
    size_t head = 0U;
    put_long(file, 0x00010000U);
    put_word(file + 4, OWN_TABLES);
    put_word(file + 6, 128U); // the three numbers of a binary search of ten entries
    put_word(file + 8, 3U);
    put_word(file + 10, 32U);
    for (unsigned i = 0U; i < OWN_TABLES; i++) {
        size_t length = tables[i].count * 2U;
        for (size_t word = 0U; word < tables[i].count; word++) {
            put_word(file + offset + (word * 2U), tables[i].words[word]);
        }
        if (tables[i].words == NULL) {
            length = write_names(file + offset, font);
        } else if (tables[i].words == k_head) {
            head = offset;
        } else if (tables[i].words == k_os2) {
            put_long(file + offset + ((size_t)OS2_CODE_PAGES * 2U), (uint32_t)font->code_pages);
        }
        BYTE *record = file + 12U + ((size_t)i * 16U);
        memcpy(record, tables[i].tag, 4U);
        put_long(record + 4, checksum(file + offset, length));
        put_long(record + 8, (uint32_t)offset);
        put_long(record + 12, (uint32_t)length);
        offset += (length + 3U) & ~(size_t)3U;
    }
    put_long(file + head + 8U, 0xB1B0AFBAU - checksum(file, offset));
    return (DWORD)offset;
}

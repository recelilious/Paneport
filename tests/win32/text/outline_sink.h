// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A sink of DirectWrite's outlines that counts what it gets and hashes the points, so that two
// glyphs of the same shape give the same hash.

#ifndef PP_TEXT_OUTLINE_SINK_H
#define PP_TEXT_OUTLINE_SINK_H

#include <stdint.h>

#define COBJMACROS
#include <windows.h>

#include <d2d1.h>

// The sink lives on the stack of its user, who is the only holder of a reference, so AddRef and
// Release count nothing.
struct pp_outline_sink {
    ID2D1SimplifiedGeometrySink sink;
    unsigned figures;
    unsigned segments;
    uint64_t hash;
};

void pp_outline_sink_init(struct pp_outline_sink *sink);

#endif

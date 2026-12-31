// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "outline_sink.h"

#include <string.h>

static struct pp_outline_sink *sink_of(ID2D1SimplifiedGeometrySink *sink) {
    return CONTAINING_RECORD(sink, struct pp_outline_sink, sink);
}

// FNV-1a over the bytes of the points.
static void add_points(struct pp_outline_sink *sink, const void *points, size_t size) {
    const unsigned char *bytes = points;
    for (size_t i = 0U; i < size; i++) {
        sink->hash ^= bytes[i];
        sink->hash *= 1099511628211ULL;
    }
}

static HRESULT STDMETHODCALLTYPE sink_query(IUnknown *sink, REFIID interface_id, void **object) {
    if (IsEqualIID(interface_id, &IID_IUnknown) ||
        IsEqualIID(interface_id, &IID_ID2D1SimplifiedGeometrySink)) {
        *object = sink;
        return S_OK;
    }
    *object = NULL;
    return E_NOINTERFACE;
}

static ULONG STDMETHODCALLTYPE sink_reference(IUnknown *sink) {
    (void)sink;
    return 1U;
}

static void STDMETHODCALLTYPE sink_fill_mode(ID2D1SimplifiedGeometrySink *sink,
                                             D2D1_FILL_MODE mode) {
    (void)sink;
    (void)mode;
}

static void STDMETHODCALLTYPE sink_segment_flags(ID2D1SimplifiedGeometrySink *sink,
                                                 D2D1_PATH_SEGMENT flags) {
    (void)sink;
    (void)flags;
}

static void STDMETHODCALLTYPE sink_begin_figure(ID2D1SimplifiedGeometrySink *sink,
                                                D2D1_POINT_2F start, D2D1_FIGURE_BEGIN begin) {
    (void)begin;
    sink_of(sink)->figures++;
    add_points(sink_of(sink), &start, sizeof(start));
}

static void STDMETHODCALLTYPE sink_lines(ID2D1SimplifiedGeometrySink *sink,
                                         const D2D1_POINT_2F *points, UINT32 count) {
    sink_of(sink)->segments += count;
    add_points(sink_of(sink), points, count * sizeof(points[0]));
}

static void STDMETHODCALLTYPE sink_beziers(ID2D1SimplifiedGeometrySink *sink,
                                           const D2D1_BEZIER_SEGMENT *beziers, UINT32 count) {
    sink_of(sink)->segments += count;
    add_points(sink_of(sink), beziers, count * sizeof(beziers[0]));
}

static void STDMETHODCALLTYPE sink_end_figure(ID2D1SimplifiedGeometrySink *sink,
                                              D2D1_FIGURE_END end) {
    (void)sink;
    (void)end;
}

static HRESULT STDMETHODCALLTYPE sink_close(ID2D1SimplifiedGeometrySink *sink) {
    (void)sink;
    return S_OK;
}

static const ID2D1SimplifiedGeometrySinkVtbl k_sink_functions = {
    .Base.QueryInterface = sink_query,
    .Base.AddRef = sink_reference,
    .Base.Release = sink_reference,
    .SetFillMode = sink_fill_mode,
    .SetSegmentFlags = sink_segment_flags,
    .BeginFigure = sink_begin_figure,
    .AddLines = sink_lines,
    .AddBeziers = sink_beziers,
    .EndFigure = sink_end_figure,
    .Close = sink_close,
};

void pp_outline_sink_init(struct pp_outline_sink *sink) {
    memset(sink, 0, sizeof(*sink));
    sink->sink.lpVtbl = &k_sink_functions;
    sink->hash = 1469598103934665603ULL;
}

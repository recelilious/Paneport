// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Draws shapes with Direct3D 11, which most games use: into the swap chain of a window, or into a
// texture without one. All calls belong on the thread that opened it.

#ifndef GAMECHECK_DRAW_H
#define GAMECHECK_DRAW_H

#include <stdbool.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>

#include "layout.h"
#include "scene.h"
#include "shapes.h"

struct drawing {
    unsigned width;
    unsigned height;
    struct layout layout;
    struct shapes shapes;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    // Nothing when the drawing goes into a texture.
    IDXGISwapChain *swap_chain;
    // What the picture is drawn into.
    ID3D11Texture2D *picture;
    ID3D11RenderTargetView *target;
    ID3D11VertexShader *vertex_shader;
    ID3D11PixelShader *pixel_shader;
    ID3D11InputLayout *input_layout;
    ID3D11Buffer *vertices;
    ID3D11BlendState *blend;
    ID3D11RasterizerState *rasterizer;
    // Called for each picture once it is drawn and before it is shown, when it is not NULL, with
    // the scene that it shows. A flip swap chain takes a picture away as it shows it, so this is
    // where the test program reads it. The program that ships leaves it NULL.
    void (*drawn)(void *context, const struct drawing *drawing, const struct scene *scene);
    void *drawn_context;
};

// What came of a call: its name and its result, for the caller's report. The name is static and
// nothing when all went well.
struct draw_result {
    const char *failed_call;
    HRESULT result;
};

// Opens a drawing for a window, or, with no window, into a texture of that size. The caller closes
// it in both cases, also after a failure. The drawing owns what it holds.
struct draw_result draw_open(struct drawing *drawing, HWND window, unsigned width, unsigned height);

// Draws a scene and shows it at the next refresh of the screen when there is a window.
struct draw_result draw_scene(struct drawing *drawing, const struct scene *scene);

// Gives everything back. A drawing that is all zero is allowed.
void draw_close(struct drawing *drawing);

#endif

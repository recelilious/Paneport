// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Turns a scene into shapes. It knows nothing of Direct3D and of the window.

#ifndef GAMECHECK_PICTURE_H
#define GAMECHECK_PICTURE_H

#include "layout.h"
#include "scene.h"
#include "shapes.h"

// What the picture is cleared to: a black that is a little lighter than the borders beside it.
#define COLOR_GROUND 0x0a0a0cU

// Replaces the shapes with those of the scene. One thread at a time for each list.
void picture_make(struct shapes *shapes, const struct layout *layout, const struct scene *scene);

#endif

// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#version 450

layout(location = 0) in vec4 color;
layout(location = 0) out vec4 target;

void main() {
    target = color;
}

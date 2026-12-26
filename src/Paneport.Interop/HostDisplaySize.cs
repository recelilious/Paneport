// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The size of the game's picture in the game view, as <c>pp_display_size_t</c> carries it (C-0005
/// section 2). The host turns the points into pixels, rounded to the nearest integer, and refuses a size
/// whose width or height comes to fewer than 1 or more than 16384 pixels.
/// </summary>
/// <param name="Width">The width in points.</param>
/// <param name="Height">The height in points.</param>
/// <param name="Scale">The pixels per point, from 0.5 to 8.</param>
/// <param name="RefreshRate">The highest refresh rate the screen does, in Hz, from 1 to 1000.</param>
public readonly record struct HostDisplaySize(double Width, double Height, double Scale, double RefreshRate);

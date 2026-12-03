// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;

namespace Paneport.IOS;

// The sRGB color space that both layers use (game-view-and-overlay.md section 4, "Color"). It lives
// for the process: Core Animation keeps a layer's color space, and the wrapper must outlive that.
internal static class DisplayColorSpace
{
    public static CGColorSpace? Srgb { get; } = CGColorSpace.CreateSrgb();
}

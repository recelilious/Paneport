// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// What is left of a block copy after it is clipped to the target: where in the block to start,
// how much to copy and where it lands.
internal readonly record struct BlitRegion(int SourceX, int SourceY, int Width, int Height, int DestinationX, int DestinationY);

// Clips the copy of a block of pixels to the target texture. Metal rejects a blit that reaches
// beyond the texture, so every copy of the gate goes through here.
internal static class BlitClip
{
    // Returns false when nothing of the block lies inside the target.
    public static bool TryClip(int destinationX, int destinationY, int width, int height, int targetWidth, int targetHeight, out BlitRegion region)
    {
        region = default;
        if (width <= 0 || height <= 0 || targetWidth <= 0 || targetHeight <= 0)
        {
            return false;
        }

        var left = Math.Max(destinationX, 0);
        var top = Math.Max(destinationY, 0);
        var right = Math.Min((long)destinationX + width, targetWidth);
        var bottom = Math.Min((long)destinationY + height, targetHeight);
        if (right <= left || bottom <= top)
        {
            return false;
        }

        region = new BlitRegion(left - destinationX, top - destinationY, (int)(right - left), (int)(bottom - top), left, top);
        return true;
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// What the screen shows at a place, for what a view cannot say of itself: the color that a text got on glass, and
// whether Avalonia, which draws on a thread of its own, has drawn a control.
internal static class SeenPixels
{
    // How much the lightest and the darkest point of the place differ, as WCAG compares a text with its ground: 1 for
    // one color, 21 for black and white.
    public static double ContrastIn(UIWindow window, CGRect place)
    {
        var (width, height) = ((int)place.Width, (int)place.Height);
        if (width < 1 || height < 1)
        {
            return 1;
        }

        var pixels = new byte[width * height * 4];
        using (var space = CGColorSpace.CreateDeviceRGB())
        using (var picture = new CGBitmapContext(
            pixels, width, height, 8, width * 4, space, CGImageAlphaInfo.PremultipliedLast))
        {
            // UIKit counts from the top, and the place begins at the corner of the picture.
            picture.TranslateCTM(0, height);
            picture.ScaleCTM(1, -1);
            picture.TranslateCTM(-place.X, -place.Y);
            UIGraphics.PushContext(picture);
            window.DrawViewHierarchy(window.Bounds, false);
            UIGraphics.PopContext();
        }

        var (darkest, lightest) = (1.0, 0.0);
        for (var index = 0; index < pixels.Length; index += 4)
        {
            var light = (0.2126 * Linear(pixels[index])) + (0.7152 * Linear(pixels[index + 1]))
                + (0.0722 * Linear(pixels[index + 2]));
            (darkest, lightest) = (Math.Min(darkest, light), Math.Max(lightest, light));
        }

        return (lightest + 0.05) / (darkest + 0.05);
    }

    private static double Linear(byte value)
    {
        var part = value / 255.0;
        return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }
}

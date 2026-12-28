// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Whether what a page holds can also be seen. A view knows the color that it asked for, and only a picture of the
// screen the one that it got: on a sheet of glass iOS changes the colors of texts.
internal sealed partial class NativePageWalk
{
    // Black on white has 21, and the thin strokes of a small picture have less.
    private const double LeastContrast = 10;

    private static string? TitlesAreFaint(UIView view, double least = LeastContrast) => ButtonsIn(view)
        .Where(button => button is { Enabled: true, Configuration.BaseBackgroundColor: not null })
        .Select(button => (Title: button.Configuration?.Title, Contrast: ContrastOf(button)))
        .Where(found => found.Title?.Length > 0 && found.Contrast < least)
        .Select(found => $"\"{found.Title}\" has a contrast of {Math.Round(found.Contrast, 1)}")
        .FirstOrDefault();

    // The lightest and the darkest point where the title stands, as WCAG compares a text with its ground.
    private static double ContrastOf(UIButton button)
    {
        if (button is not { Window: { } window, TitleLabel: { } label })
        {
            return 1;
        }

        var place = label.ConvertRectToView(label.Bounds, window);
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
            // UIKit counts from the top, and the title begins at the corner of the picture.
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

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CoreGraphics;
using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A plain cover: the dark colour with the name's first character in the pale one.
internal static class PlainCover
{
    // A list can hold thousands of titles, a tile takes a megabyte, and drawing one again costs less than keeping
    // them all. iOS empties the cache too when memory runs short, as it may while a game runs.
    private static readonly NSCache s_drawn = new() { TotalCostLimit = 16 * 1024 * 1024 };

    public static UIImage Draw(string initial, CoverColors colors, nfloat width, nfloat height, nfloat cornerRadius)
    {
        using var key = new NSString(string.Create(
            CultureInfo.InvariantCulture,
            $"{initial} {colors.Background:X6} {colors.Foreground:X6} {width} {height} {cornerRadius}"));
        if (s_drawn.ObjectForKey(key) is UIImage drawn)
        {
            return drawn;
        }

        using var renderer = new UIGraphicsImageRenderer(new CGSize(width, height));
        var image = renderer.CreateImage(_ =>
        {
            Colour(colors.Background).SetFill();
            UIBezierPath.FromRoundedRect(new CGRect(0, 0, width, height), cornerRadius).Fill();

            using var character = new NSString(initial);
            var attributes = new UIStringAttributes
            {
                Font = UIFont.BoldSystemFontOfSize(height * 0.45f),
                ForegroundColor = Colour(colors.Foreground),
            };
            var size = character.WeakGetSizeUsingAttributes(attributes.Dictionary);
            var origin = new CGPoint((width - size.Width) / 2, (height - size.Height) / 2);
            character.WeakDrawString(origin, attributes.Dictionary);
        });
        s_drawn.SetCost(image, key, image.CGImage is { } pixels ? (nuint)(pixels.BytesPerRow * pixels.Height) : 0);
        return image;
    }

    private static UIColor Colour(uint rgb) =>
        UIColor.FromRGB((int)((rgb >> 16) & 0xFF), (int)((rgb >> 8) & 0xFF), (int)(rgb & 0xFF));
}

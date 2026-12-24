// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A plain cover: the dark colour with the name's first character in the pale one.
internal static class PlainCover
{
    // A list can hold thousands of titles, and drawing one again costs less than keeping them all.
    private const int Kept = 300;

    private static readonly Dictionary<(string, CoverColors, nfloat, nfloat, nfloat), UIImage> s_drawn = [];

    public static UIImage Draw(string initial, CoverColors colors, nfloat width, nfloat height, nfloat cornerRadius)
    {
        var key = (initial, colors, width, height, cornerRadius);
        if (s_drawn.TryGetValue(key, out var drawn))
        {
            return drawn;
        }

        if (s_drawn.Count >= Kept)
        {
            s_drawn.Clear();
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
        s_drawn[key] = image;
        return image;
    }

    private static UIColor Colour(uint rgb) =>
        UIColor.FromRGB((int)((rgb >> 16) & 0xFF), (int)((rgb >> 8) & 0xFF), (int)(rgb & 0xFF));
}

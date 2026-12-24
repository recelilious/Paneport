// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using UIKit;

namespace Paneport.NativePage;

// A plain cover: the tone colour with the name's first character in the pale colour.
internal static class PlainCover
{
    public static UIImage Draw(SampleProgram program, nfloat width, nfloat height)
    {
        using var renderer = new UIGraphicsImageRenderer(new CGSize(width, height));
        return renderer.CreateImage(_ =>
        {
            Colour(program.Tone).SetFill();
            UIBezierPath.FromRoundedRect(new CGRect(0, 0, width, height), width * 0.18f).Fill();

            using var initial = new NSString(program.Name.Substring(0, 1));
            var attributes = new UIStringAttributes
            {
                Font = UIFont.BoldSystemFontOfSize(height * 0.45f),
                ForegroundColor = Colour(program.Pale),
            };
            var size = initial.WeakGetSizeUsingAttributes(attributes.Dictionary);
            var origin = new CGPoint((width - size.Width) / 2, (height - size.Height) / 2);
            initial.WeakDrawString(origin, attributes.Dictionary);
        });
    }

    private static UIColor Colour(int rgb) => UIColor.FromRGB((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
}

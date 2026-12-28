// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// A harbour in the place of a game's picture, by night or by day: something for the menu to lie over.
internal sealed class SampleGamePicture : UIView
{
    private readonly bool _day;

    public SampleGamePicture(bool day)
    {
        _day = day;
        ContentMode = UIViewContentMode.Redraw;
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        UserInteractionEnabled = false;
    }

    public override void Draw(CGRect rect)
    {
        var (width, height) = ((double)Bounds.Width, (double)Bounds.Height);
        var shore = height * 0.66;
        DrawSky(width, shore);
        Fill(255, 236, 190, UIBezierPath.FromOval(Box(width * 0.3, height * 0.08, height * 0.2, height * 0.2)));
        DrawHouses(width, shore - (height * 0.1), height * 0.22, _day ? (236, 196, 170) : (92, 52, 70), 0);
        DrawHouses(width, shore, height * 0.17, _day ? (214, 140, 120) : (38, 26, 48), 3);
        var (red, green, blue) = _day ? (120, 196, 216) : (20, 52, 78);
        Fill(red, green, blue, UIBezierPath.FromRect(Box(0, shore, width, height - shore)));
        for (var wave = 0; wave < 24; wave++)
        {
            var x = width * (wave * 37 % 100) / 100;
            var y = shore + ((height - shore) * ((wave * 23 % 90) + 5) / 100);
            Fill(210, 232, 236, UIBezierPath.FromRoundedRect(Box(x, y, width * 0.05, 2), 1));
        }
    }

    private void DrawSky(double width, double bottom)
    {
        if (UIGraphics.GetCurrentContext() is not { } context)
        {
            return;
        }

        using var space = CGColorSpace.CreateDeviceRGB();
        using var sky = new CGGradient(
            space,
            _day
                ? [UIColor.FromRGB(150, 208, 244).CGColor, UIColor.FromRGB(250, 246, 232).CGColor]
                : [UIColor.FromRGB(16, 24, 62).CGColor, UIColor.FromRGB(214, 122, 92).CGColor]);
        context.DrawLinearGradient(
            sky, CGPoint.Empty, new CGPoint(0, (nfloat)bottom), CGGradientDrawingOptions.None);
    }

    private static void DrawHouses(
        double width, double ground, double tall, (int Red, int Green, int Blue) wall, int shift)
    {
        const int Houses = 11;
        var step = width / Houses;
        for (var house = 0; house < Houses; house++)
        {
            var left = step * house;
            var height = tall * (0.6 + ((house + shift) * 7 % 5 * 0.1));
            Fill(wall.Red, wall.Green, wall.Blue, UIBezierPath.FromRect(Box(left, ground - height, step - 4, height)));
            Fill(
                255, 196, 96, UIBezierPath.FromRect(Box(left + (step * 0.2), ground - height + 8, step * 0.18, 10)));
        }
    }

    private static void Fill(int red, int green, int blue, UIBezierPath shape)
    {
        UIColor.FromRGB(red, green, blue).SetFill();
        shape.Fill();
        shape.Dispose();
    }

    private static CGRect Box(double x, double y, double width, double height) => new(x, y, width, height);
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.NativePage;

// A night harbour drawn in place of a game's picture: something for the glass to lie over.
internal sealed class HarbourView : UIView
{
    public HarbourView()
    {
        ContentMode = UIViewContentMode.Redraw;
        Opaque = true;
    }

    public override void Draw(CGRect rect)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        var shore = height * 0.66f;
        DrawSky(width, shore);

        Colour(255, 236, 190).SetFill();
        UIBezierPath.FromOval(new CGRect(width * 0.68f, height * 0.08f, height * 0.2f, height * 0.2f)).Fill();

        DrawHouses(width, shore - (height * 0.1f), height * 0.22f, Colour(92, 52, 70), 0);
        DrawHouses(width, shore, height * 0.17f, Colour(38, 26, 48), 3);

        Colour(20, 52, 78).SetFill();
        UIBezierPath.FromRect(new CGRect(0, shore, width, height - shore)).Fill();

        Colour(150, 190, 200).SetFill();
        for (var i = 0; i < 24; i++)
        {
            var x = width * (((i * 37) % 100) / 100f);
            var y = shore + ((height - shore) * (((i * 23) % 90) + 5) / 100f);
            UIBezierPath.FromRoundedRect(new CGRect(x, y, width * 0.05f, 2), 1).Fill();
        }

        DrawBoat(width * 0.55f, shore + ((height - shore) * 0.45f), height * 0.2f);
    }

    private static UIColor Colour(int red, int green, int blue) => UIColor.FromRGB(red, green, blue);

    private static void DrawSky(nfloat width, nfloat bottom)
    {
        if (UIGraphics.GetCurrentContext() is not { } context)
        {
            return;
        }

        using var space = CGColorSpace.CreateDeviceRGB();
        using var gradient = new CGGradient(
            space, new[] { Colour(16, 24, 62).CGColor, Colour(214, 122, 92).CGColor });
        context.DrawLinearGradient(
            gradient, new CGPoint(0, 0), new CGPoint(0, bottom), CGGradientDrawingOptions.None);
    }

    private static void DrawHouses(nfloat width, nfloat ground, nfloat tall, UIColor wall, int shift)
    {
        var step = width / 11;
        for (var i = 0; i < 11; i++)
        {
            var left = step * i;
            var height = tall * (0.6f + (((i + shift) * 7 % 5) * 0.1f));
            var top = ground - height;

            wall.SetFill();
            UIBezierPath.FromRect(new CGRect(left, top, step - 4, height)).Fill();
            var roof = new UIBezierPath();
            roof.MoveTo(new CGPoint(left - 2, top));
            roof.AddLineTo(new CGPoint(left + ((step - 4) / 2), top - (tall * 0.25f)));
            roof.AddLineTo(new CGPoint(left + step - 2, top));
            roof.ClosePath();
            roof.Fill();

            Colour(255, 196, 96).SetFill();
            UIBezierPath.FromRect(new CGRect(left + (step * 0.18f), top + 8, step * 0.18f, 10)).Fill();
            if ((i + shift) % 3 != 0)
            {
                UIBezierPath.FromRect(new CGRect(left + (step * 0.52f), top + 8, step * 0.18f, 10)).Fill();
            }
        }
    }

    private static void DrawBoat(nfloat left, nfloat deck, nfloat length)
    {
        Colour(172, 70, 52).SetFill();
        var hull = new UIBezierPath();
        hull.MoveTo(new CGPoint(left, deck));
        hull.AddLineTo(new CGPoint(left + length, deck));
        hull.AddLineTo(new CGPoint(left + (length * 0.8f), deck + (length * 0.2f)));
        hull.AddLineTo(new CGPoint(left + (length * 0.2f), deck + (length * 0.2f)));
        hull.ClosePath();
        hull.Fill();

        Colour(244, 226, 200).SetFill();
        var sail = new UIBezierPath();
        sail.MoveTo(new CGPoint(left + (length * 0.45f), deck - (length * 0.7f)));
        sail.AddLineTo(new CGPoint(left + (length * 0.8f), deck - 4));
        sail.AddLineTo(new CGPoint(left + (length * 0.45f), deck - 4));
        sail.ClosePath();
        sail.Fill();
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using UIKit;

namespace Paneport.IOS.Pages;

// Draws the on-screen controls, each of them once for its size (control-presets.md section 10). A control is a thin
// bright edge with a soft dark line around it and next to nothing inside, so that the game shows through. The one or
// the other can be seen on every picture.
internal static class ControlPictures
{
    // What a picture has around the control, for the soft line and the shadows of the words.
    private const int Margin = 6;

    private const double WidthOfTheEdge = 1.1;

    // An arm of a d-pad and the corners at its end, as parts of the whole.
    private const double PartOfAnArm = 0.34;
    private const double PartOfACorner = 0.085;
    private const double StrengthOfTheWords = 0.9;
    private const double StrengthOfTheSecondWord = 0.78;

    // Lines from 1 point wide to 9 that lie over one another fade as a blur does.
    private static readonly double[] s_softLine = [0.028, 0.048, 0.055, 0.05, 0.038, 0.024, 0.014, 0.006, 0.004];

    // White by its strength, from one side of a control to the other.
    private static readonly (double At, double Strength)[] s_inside = [(0, 0.1), (0.55, 0.02), (1, 0.05)];
    private static readonly (double At, double Strength)[] s_edge = [(0, 0.95), (0.3, 0.5), (0.6, 0.3), (1, 0.75)];
    private static readonly (double At, double Strength)[] s_litInside = [(0, 0.5), (1, 0.28)];
    private static readonly (double At, double Strength)[] s_litEdge = [(0, 1), (0.6, 0.8), (1, 1)];

    // How a control stands there, or what lies over that while it is held.
    public static UIImage Of(PresetControl control, ControlLook look, ControlPlace place, double scale, bool isLit)
    {
        using var shape = ShapeOf(control.Face, place);
        return Draw(place.Width, place.Height, Margin, context =>
        {
            DrawShape(context, shape, place.Width, place.Height, isLit);
            DrawFace(context, control.Face, look, place, scale);
        });
    }

    // What stands on a control, around its middle.
    public static void DrawFace(CGContext context, ControlFace face, ControlLook look, ControlPlace place, double scale)
    {
        switch (face)
        {
            case ControlFace.DPad:
                DrawArms(context, look.Word, place.Width, scale);
                break;
            case ControlFace.Wheel:
                DrawSign(context, "chevron.up", 0, 13 - (place.Height / 2 / scale), scale, 11);
                DrawSign(context, "chevron.down", 0, (place.Height / 2 / scale) - 13, scale, 11);
                break;
            default:
                DrawLook(context, look, place, scale);
                break;
        }
    }

    // The part of a stick that the finger moves, with the word on it.
    public static UIImage Knob(string word, double radius, double scale, bool isLit)
    {
        var place = new ControlPlace(0, 0, 2 * radius, 2 * radius, IsRound: true);
        using var shape = CGPath.EllipseFromRect(Around(place.Width, place.Height));
        return Draw(place.Width, place.Height, Margin, context =>
        {
            DrawShape(context, shape, place.Width, place.Height, isLit);
            DrawWord(context, word, 0, 12 * scale, 0.85, 1.8 * radius);
        });
    }

    // A control as a sign on the panel, no larger than its place there. A stick is its knob, with a letter that says
    // which one it is.
    public static UIImage Small(PresetControl control, ControlPreset preset, double width, double height)
    {
        if (control.Face is ControlFace.LeftStick or ControlFace.RightStick or ControlFace.Stick)
        {
            var letter = control.Face switch
            {
                ControlFace.LeftStick => "L",
                ControlFace.RightStick => "R",
                _ => string.Empty,
            };
            return Knob(letter, Math.Min(width, height) / 2, 1, isLit: false);
        }

        var full = new ControlPlaces(preset with { Size = 100, Controls = [control with { Size = 100 }] }, 0, 0).All[0];
        var scale = Math.Min(1, Math.Min(width / full.Width, height / full.Height));
        var place = full with { Width = full.Width * scale, Height = full.Height * scale };
        return Of(control, ControlLook.Of(control, preset), place, scale, isLit: false);
    }

    // The keys of a keyboard, each at its place. The dark ground behind them sets them off from the game, so they need
    // no soft line of their own.
    public static UIImage Keys(IEnumerable<(BoardKey Key, CGRect Place)> keys, double width, double height) =>
        Draw(width, height, 0, context =>
        {
            foreach (var (key, place) in keys)
            {
                context.SaveState();
                context.TranslateCTM(
                    place.X + (place.Width / 2) - (nfloat)(width / 2),
                    place.Y + (place.Height / 2) - (nfloat)(height / 2));
                DrawKey(context, key, (double)place.Width, (double)place.Height);
                context.RestoreState();
            }
        });

    public static double CornerOfAKey(double height) => Math.Min(9, height * 0.24);

    // The notches of a wheel, which the finger moves. They fade towards both ends.
    public static UIImage Notches(double scale) => Draw(14 * scale, 28 * scale, Margin, context =>
    {
        for (var at = -2; at <= 2; at++)
        {
            DrawLine(context, 1.3 * scale, 0.75 - (Math.Abs(at) * 0.245), path =>
            {
                path.MoveToPoint((nfloat)(-7 * scale), (nfloat)(at * NotchOf(scale)));
                path.AddLineToPoint((nfloat)(7 * scale), (nfloat)(at * NotchOf(scale)));
            });
        }
    });

    // From one notch of the wheel to the next.
    public static double NotchOf(double scale) => 7 * scale;

    // One arm of a d-pad, the upper one, which lights up alone.
    public static CGPath ArmOf(double side)
    {
        var (width, height) = (side * PartOfAnArm, side * 0.33);
        var corner = (nfloat)(side * PartOfACorner);
        return CGPath.FromRoundedRect(
            new CGRect(-width / 2, (-side * 0.335) - (height / 2), width, height), corner, corner);
    }

    // The button of the menu: a circle in the middle of the place where a finger finds it.
    public static UIImage MenuButton(double width, double height, double side, bool isLit)
    {
        using var shape = CGPath.EllipseFromRect(Around(side, side));
        return Draw(width, height, 0, context =>
        {
            DrawShape(context, shape, side, side, isLit: false);
            if (isLit)
            {
                DrawShape(context, shape, side, side, isLit);
            }

            DrawSign(context, "ellipsis", 0, 0, 1, 17 * side / MenuButtonPlaces.Drawn);
        });
    }

    private static UIImage Draw(double width, double height, double margin, Action<CGContext> draw)
    {
        // An even number of points, so that the pixels of the picture lie on those of the screen around the middle.
        var size = new CGSize(even(width + (2 * margin)), even(height + (2 * margin)));
        using var format = new UIGraphicsImageRendererFormat
        {
            PreferredRange = UIGraphicsImageRendererFormatRange.Standard,
        };
        using var renderer = new UIGraphicsImageRenderer(size, format);
        return renderer.CreateImage(drawn =>
        {
            var context = drawn.CGContext;
            context.TranslateCTM(size.Width / 2, size.Height / 2);
            draw(context);
        });

        static double even(double length) => 2 * Math.Ceiling(length / 2);
    }

    // Around the middle of the control.
    public static CGPath ShapeOf(ControlFace face, ControlPlace place)
    {
        var (width, height) = (place.Width, place.Height);
        if (face == ControlFace.DPad)
        {
            return Cross(width);
        }

        if (place.IsRound)
        {
            return CGPath.EllipseFromRect(Around(width, height));
        }

        // A key is square with round corners. What else is no circle has round ends.
        var corner = (nfloat)(Math.Min(width, height) * (face == ControlFace.Key ? 0.29 : 0.5));
        return CGPath.FromRoundedRect(Around(width, height), corner, corner);
    }

    private static CGRect Around(double width, double height) => new(-width / 2, -height / 2, width, height);

    private static CGPath Cross(double side)
    {
        var (end, arm, corner) = (side / 2, side * PartOfAnArm / 2, side * PartOfACorner);
        (double X, double Y)[] corners =
        [
            (arm, -end), (arm, -arm), (end, -arm),
            (end, arm), (arm, arm), (arm, end),
            (-arm, end), (-arm, arm), (-end, arm),
            (-end, -arm), (-arm, -arm), (-arm, -end),
        ];
        var path = new CGPath();
        path.MoveToPoint(0, (nfloat)(-end));
        for (var at = 0; at < corners.Length; at++)
        {
            var (here, next) = (corners[at], corners[(at + 1) % corners.Length]);

            // The four inner corners are sharp.
            if (at % 3 == 1)
            {
                path.AddLineToPoint((nfloat)here.X, (nfloat)here.Y);
            }
            else
            {
                path.AddArcToPoint(
                    (nfloat)here.X, (nfloat)here.Y, (nfloat)next.X, (nfloat)next.Y, (nfloat)corner);
            }
        }

        path.CloseSubpath();
        return path;
    }

    private static void DrawKey(CGContext context, BoardKey key, double width, double height)
    {
        // A key that is two rows high has the words of the others.
        var scale = Math.Min(height, 40) / 36;
        var corner = (nfloat)CornerOfAKey(Math.Min(height, 40));
        using var shape = CGPath.FromRoundedRect(Around(width, height), corner, corner);
        context.AddPath(shape);
        context.SetFillColor(1, 0.08f);
        context.FillPath();
        context.AddPath(shape);
        context.SetStrokeColor(1, 0.36f);
        context.SetLineWidth(1);
        context.StrokePath();
        var hasAbove = key.Above.Length > 0;
        DrawWord(
            context,
            key.Word,
            hasAbove ? 3 * scale : 0,
            (key.Word.Length == 1 ? 17 : 12) * scale,
            StrengthOfTheWords,
            width - 6);
        if (hasAbove)
        {
            context.TranslateCTM((nfloat)((width / 2) - (8 * scale)), 0);
            DrawWord(context, key.Above, (-height / 2) + (8 * scale), 10 * scale, StrengthOfTheSecondWord, 14 * scale);
        }
    }

    private static void DrawShape(CGContext context, CGPath shape, double width, double height, bool isLit)
    {
        if (!isLit)
        {
            for (var at = 0; at < s_softLine.Length; at++)
            {
                context.AddPath(shape);
                context.SetStrokeColor(0, (nfloat)s_softLine[at]);
                context.SetLineWidth(at + 1);
                context.StrokePath();
            }
        }

        context.SaveState();
        context.AddPath(shape);
        context.Clip();
        if (isLit)
        {
            using var inside = Gradient(s_litInside);
            context.DrawRadialGradient(
                inside,
                CGPoint.Empty,
                0,
                CGPoint.Empty,
                (nfloat)(Math.Max(width, height) / 2),
                CGGradientDrawingOptions.DrawsAfterEndLocation);
        }
        else
        {
            using var inside = Gradient(s_inside);
            context.DrawLinearGradient(inside, new CGPoint(0, -height / 2), new CGPoint(0, height / 2), 0);
        }

        context.RestoreState();

        // The light comes from the upper left.
        context.SaveState();
        context.AddPath(shape);
        context.SetLineWidth((nfloat)WidthOfTheEdge);
        context.ReplacePathWithStrokedPath();
        context.Clip();
        using var edge = Gradient(isLit ? s_litEdge : s_edge);
        context.DrawLinearGradient(
            edge,
            new CGPoint(-0.4 * width, -height / 2),
            new CGPoint(0.4 * width, height / 2),
            CGGradientDrawingOptions.DrawsBeforeStartLocation | CGGradientDrawingOptions.DrawsAfterEndLocation);
        context.RestoreState();
    }

    // Two of a sign, a word and a second word stand one above the other, and one alone stands in the middle.
    private static void DrawLook(CGContext context, ControlLook look, ControlPlace place, double scale)
    {
        var isLarge = place.IsRound && place.Width / scale > 45;
        var isKey = !place.IsRound;
        var room = place.IsRound ? place.Width * 0.84 : place.Width - (8 * scale);
        var hasWord = look.Word.Length > 0;
        var hasSecond = look.Second.Length > 0;
        if (look.Sign == ControlSign.Macro)
        {
            DrawWord(context, look.Word, -5 * scale, 13 * scale, StrengthOfTheWords, room);
            DrawSign(context, "arrow.right", 0, 11, scale, 10);
        }
        else if (look.Sign != ControlSign.None)
        {
            var isAlone = !hasWord && !hasSecond;
            DrawSignOf(context, look.Sign, isAlone ? 0 : -8, isAlone ? scale : scale * 0.68, scale);
            DrawWord(context, look.Word, 9 * scale, 13 * scale, StrengthOfTheWords, room);
            DrawWord(context, look.Second, 9 * scale, 9.5 * scale, StrengthOfTheSecondWord, room);
        }
        else if (hasSecond)
        {
            var (word, second) = isKey ? (13.5, 10) : isLarge ? (17, 11) : (11.5, 9.5);
            var (above, below) = isKey ? (-6, 10) : isLarge ? (-7, 11) : (-5.5, 7.5);
            DrawWord(context, look.Word, above * scale, word * scale, StrengthOfTheWords, room);
            DrawWord(context, look.Second, below * scale, second * scale, StrengthOfTheSecondWord, room);
        }
        else
        {
            var size = isLarge ? 20 : place.IsRound ? 13
                : look.Word.Length == 1 ? 18
                : look.Word.Length > 4 ? 12.5
                : 15;
            DrawWord(context, look.Word, 0, size * scale, StrengthOfTheWords, room);
        }
    }

    private static void DrawSignOf(CGContext context, ControlSign sign, double y, double scale, double placeScale)
    {
        var name = sign switch
        {
            ControlSign.View => "rectangle.on.rectangle",
            ControlSign.Menu => "line.3.horizontal",
            ControlSign.Keyboard => "keyboard",
            _ => null,
        };
        if (name is not null)
        {
            DrawSign(context, name, 0, y * placeScale / scale, scale, sign == ControlSign.Keyboard ? 17 : 13);
            return;
        }

        context.SaveState();
        context.TranslateCTM(0, (nfloat)(y * placeScale));
        context.ScaleCTM((nfloat)scale, (nfloat)scale);
        SetShadow(context);
        DrawMouse(context, sign);
        context.RestoreState();
    }

    // A mouse from above, 14 points wide and 20 high, with the part filled that the control presses.
    private static void DrawMouse(CGContext context, ControlSign sign)
    {
        using var body = CGPath.FromRoundedRect(new CGRect(-7, -10, 14, 20), 7, 7);
        if (sign is ControlSign.LeftButton or ControlSign.RightButton)
        {
            context.SaveState();
            context.AddPath(body);
            context.Clip();
            context.SetFillColor(1, (nfloat)StrengthOfTheWords);
            context.FillRect(new CGRect(sign == ControlSign.LeftButton ? -7 : 0.7, -10, 6.3, 8.5));
            context.RestoreState();
        }
        else
        {
            // A corner of half the width, as a rounded float, would be too wide, and .NET's binding throws then.
            using var wheel = CGPath.FromRoundedRect(new CGRect(-1.7, -7.5, 3.4, 7), 1.6f, 1.6f);
            context.AddPath(wheel);
            context.SetFillColor(1, sign == ControlSign.MiddleButton ? (nfloat)StrengthOfTheWords : 0.35f);
            context.FillPath();
        }

        context.AddPath(body);
        context.SetStrokeColor(1, (nfloat)StrengthOfTheWords);
        context.SetLineWidth(1.4f);
        context.StrokePath();
    }

    private static void DrawArms(CGContext context, string letters, double side, double scale)
    {
        for (var at = 0; at < 4; at++)
        {
            // Up, right, down and left.
            var (x, y) = (((2 - at) % 2) * side * 0.335, ((at - 1) % 2) * side * 0.335);
            if (letters.Length == 4)
            {
                context.SaveState();
                context.TranslateCTM((nfloat)x, 0);
                DrawWord(context, letters[at].ToString(), y, 13 * scale, 0.85, side * PartOfAnArm);
                context.RestoreState();
                continue;
            }

            context.SaveState();
            context.RotateCTM((nfloat)(at * Math.PI / 2));
            context.TranslateCTM(0, (nfloat)(-0.36 * side));
            context.ScaleCTM((nfloat)scale, (nfloat)scale);
            SetShadow(context);
            context.SetLineJoin(CGLineJoin.Round);
            context.SetLineWidth(1.4f);
            context.SetFillColor(1, 0.8f);
            context.SetStrokeColor(1, 0.8f);
            context.MoveTo(-4.4f, 2.6f);
            context.AddLineToPoint(0, -3);
            context.AddLineToPoint(4.4f, 2.6f);
            context.ClosePath();
            context.DrawPath(CGPathDrawingMode.FillStroke);
            context.RestoreState();
        }
    }

    // One of Apple's own signs, around a place that counts in the control's own points.
    private static void DrawSign(CGContext context, string name, double x, double y, double scale, double size)
    {
        using var look = UIImageSymbolConfiguration.Create((nfloat)(size * scale), UIImageSymbolWeight.Semibold);
        if (UIImage.GetSystemImage(name, look) is not { } sign)
        {
            return;
        }

        var white = sign.ApplyTintColor(White(StrengthOfTheWords), UIImageRenderingMode.AlwaysOriginal);
        context.SaveState();
        SetShadow(context);
        white.Draw(new CGPoint((x * scale) - (sign.Size.Width / 2), (y * scale) - (sign.Size.Height / 2)));
        context.RestoreState();
    }

    // A word around a place above or below the middle. One that is wider than its room gets smaller.
    private static void DrawWord(CGContext context, string word, double y, double size, double strength, double room)
    {
        if (word.Length == 0)
        {
            return;
        }

        using var text = new NSString(word);
        var wide = (double)text.WeakGetSizeUsingAttributes(Words(size, strength).Dictionary).Width;
        var attributes = Words(wide > room ? size * room / wide : size, strength).Dictionary;
        var drawn = text.WeakGetSizeUsingAttributes(attributes);
        context.SaveState();
        SetShadow(context);
        text.WeakDrawString(new CGPoint(-drawn.Width / 2, y - (drawn.Height / 2)), attributes);
        context.RestoreState();
    }

    private static UIStringAttributes Words(double size, double strength) => new()
    {
        Font = RoundFont(size),
        ForegroundColor = White(strength),
    };

    private static UIFont RoundFont(double size)
    {
        var font = UIFont.SystemFontOfSize((nfloat)size, UIFontWeight.Semibold)!;
        return font.FontDescriptor.CreateWithDesign(UIFontDescriptorSystemDesign.Rounded) is { } round
            ? UIFont.FromDescriptor(round, 0)!
            : font;
    }

    private static void DrawLine(CGContext context, double width, double strength, Action<CGPath> draw)
    {
        using var path = new CGPath();
        draw(path);
        context.SaveState();
        SetShadow(context);
        context.AddPath(path);
        context.SetLineCap(CGLineCap.Round);
        context.SetLineWidth((nfloat)width);
        context.SetStrokeColor(1, (nfloat)strength);
        context.StrokePath();
        context.RestoreState();
    }

    // It sets the white of a word off against a bright picture.
    private static void SetShadow(CGContext context) =>
        context.SetShadow(new CGSize(0, 0.4), 3, UIColor.Black.ColorWithAlpha(0.8f).CGColor);

    private static UIColor White(double strength) => UIColor.FromWhiteAlpha(1, (nfloat)strength);

    private static CGGradient Gradient((double At, double Strength)[] steps)
    {
        using var space = CGColorSpace.CreateDeviceRGB();
        return new CGGradient(
            space,
            [.. steps.Select(step => UIColor.FromRGBA(1, 1, 1, (nfloat)step.Strength).CGColor)],
            [.. steps.Select(step => (nfloat)step.At)]);
    }
}

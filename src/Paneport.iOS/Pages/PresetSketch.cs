// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Sessions;
using UIKit;

namespace Paneport.IOS.Pages;

// A whole preset as a small picture: its controls on a phone that lies on its side, over a sea and a sky that stand
// for any game (native-pages.md section 27).
internal static class PresetSketch
{
    // The screen of a middle-sized iPhone in points, with what lies outside its safe area.
    private const int Width = 874;
    private const int Height = 402;
    private const int Side = 62;
    private const int Bottom = 20;

    // From this width on, the words on the controls can be read. They are drawn larger than on the game, where one
    // line has the room for it.
    private const int LeastForWords = 240;
    private const double LargerWords = 1.3;

    // The area of a stick is large, and shows little.
    private const double PartOfAStick = 0.7;

    private static readonly nfloat[] s_places = [0, 0.58f, 0.6f, 1];

    private static readonly UIColor[] s_scene =
    [
        UIColor.FromRGB(60, 127, 138), UIColor.FromRGB(143, 189, 185),
        UIColor.FromRGB(43, 100, 112), UIColor.FromRGB(16, 58, 70),
    ];

    public static nfloat HeightOf(nfloat width) => width * Height / Width;

    public static UIImage Of(ControlPreset preset, nfloat width)
    {
        var size = new CGSize(width, HeightOf(width));
        var scale = width / Width;
        using var renderer = new UIGraphicsImageRenderer(size);
        return renderer.CreateImage(drawn =>
        {
            var context = drawn.CGContext;
            context.ScaleCTM(scale, scale);
            DrawTheGame(context, preset.Picture);
            var places = new ControlPlaces(preset, Width, Height, left: Side, right: Side, bottom: Bottom);
            for (var at = 0; at < places.All.Count; at++)
            {
                context.SaveState();
                Draw(context, preset, preset.Controls[at], places.All[at], scale);
                context.RestoreState();
            }

            DrawTheButton(context, preset.MenuButton, MenuButtonPlaces.Of(
                places, areShown: true, isAbovePicture: preset.Picture.IsBesideControls), scale);
        });
    }

    // The button of the menu is the same in every preset, and so it is fainter than the controls.
    private static void DrawTheButton(CGContext context, PresetMenuButton button, PadRect place, nfloat scale)
    {
        var side = MenuButtonPlaces.Drawn * button.Size / 100;
        context.SaveState();
        context.TranslateCTM((nfloat)place.Center.X, (nfloat)place.Center.Y);
        context.SetFillColor(1, 0.12f);
        context.SetStrokeColor(1, 0.55f);
        context.SetLineWidth(1 / scale);
        context.AddEllipseInRect(new CGRect(-side / 2, -side / 2, side, side));
        context.DrawPath(CGPathDrawingMode.FillStroke);
        context.SetFillColor(1, 0.8f);
        foreach (var at in (int[])[-1, 0, 1])
        {
            var dot = side * 0.11;
            context.FillEllipseInRect(new CGRect((at * side * 0.23) - (dot / 2), -dot / 2, dot, dot));
        }

        context.RestoreState();
    }

    private static void DrawTheGame(CGContext context, PresetPicture picture)
    {
        var screen = new CGRect(0, 0, Width, Height);
        if (picture.IsBesideControls)
        {
            BorderColors.Of(picture.Border).SetFill();
            context.FillRect(screen);
            var area = PictureArea.Of(new ScreenPixels(Width, Height), AspectRatio.Ratio16x9, picture);
            screen = new CGRect(area.X, area.Y, area.Width, area.Height);
        }

        context.SaveState();
        context.ClipToRect(screen);
        using var space = CGColorSpace.CreateDeviceRGB();
        using var scene = new CGGradient(space, [.. s_scene.Select(color => color.CGColor)], s_places);
        context.DrawLinearGradient(scene, screen.Location, new CGPoint(screen.Left, screen.Bottom), 0);
        context.RestoreState();
    }

    private static void Draw(
        CGContext context, ControlPreset preset, PresetControl control, ControlPlace place, nfloat scale)
    {
        var isStick = control.Face is ControlFace.LeftStick or ControlFace.RightStick or ControlFace.Stick;
        if (isStick)
        {
            place = place with { Width = place.Width * PartOfAStick, Height = place.Height * PartOfAStick };
        }

        context.TranslateCTM((nfloat)place.X, (nfloat)place.Y);
        using var shape = ControlPictures.ShapeOf(control.Face, place);
        context.AddPath(shape);

        // One that cannot be seen on the game is faint here, and does not go missing.
        context.SetFillColor(1, 0.2f + (0.4f * (control.Strength ?? preset.Strength) / 100));
        context.SetStrokeColor(1, 0.9f);
        context.SetLineWidth(1 / scale);
        context.DrawPath(CGPathDrawingMode.FillStroke);
        if (scale * Width < LeastForWords || isStick)
        {
            return;
        }

        var look = ControlLook.Of(control, preset);
        var size = preset.Size / 100.0 * control.Size / 100;
        var hasOneLine = look.Second.Length == 0 && look.Sign == ControlSign.None;
        ControlPictures.DrawFace(context, control.Face, look, place, hasOneLine ? size * LargerWords : size);
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Sessions;

namespace Paneport.Core.Controls;

// What a change of the player makes of the frame around the picture beside the controls. A picture that stands where
// it usually stands stays there with another size or shape; one that the player has moved keeps its part of the free
// room.
internal static class PictureFrames
{
    private const int Middle = 500;

    // The frame of a preset, or for a preset without one the frame that shows the title's picture in the same place.
    public static PictureFrame Of(ScreenPixels area, AspectRatio title, PresetPicture picture)
    {
        if (picture.Frame is { } frame)
        {
            return frame;
        }

        var size = PictureArea.UsualSize(area, PictureArea.SidesOf(area, title, PictureShape.OfTheTitle));
        return AtItsPlace(
            area, title, new(PictureShape.OfTheTitle, Within(size * picture.Size / 100), Middle, Middle));
    }

    public static PictureFrame Sized(ScreenPixels area, AspectRatio title, PictureFrame frame, int size) =>
        Changed(area, title, frame, frame with { Size = Within(size) });

    // Another shape is as large as it usually is, times what the player made of the one before.
    public static PictureFrame Shaped(ScreenPixels area, AspectRatio title, PictureFrame frame, PictureShape shape)
    {
        return Changed(
            area, title, frame, frame with { Shape = shape, Size = Within(frame.Size * usual(shape) / usual(frame.Shape)) });

        double usual(PictureShape one) => PictureArea.UsualSize(area, PictureArea.SidesOf(area, title, one));
    }

    // With its upper left corner there, as far as the screen goes. In a direction without room to move it stays as it
    // was.
    public static PictureFrame At(ScreenPixels area, AspectRatio title, PictureFrame frame, double left, double top)
    {
        var picture = Place(area, title, frame);
        return frame with
        {
            X = PartOf(area.Width - picture.Width, left, frame.X),
            Y = PartOf(area.Height - picture.Height, top, frame.Y),
        };
    }

    // In the middle, and below the upper row of controls.
    public static PictureFrame AtItsPlace(ScreenPixels area, AspectRatio title, PictureFrame frame)
    {
        var height = Place(area, title, frame).Height;
        return frame with
        {
            X = Middle,
            Y = PartOf(area.Height - height, PictureArea.UsualTop(area, height), Middle),
        };
    }

    public static PictureArea Place(ScreenPixels area, AspectRatio title, PictureFrame frame) =>
        PictureArea.Of(area, title, new PresetPicture { IsBesideControls = true, Frame = frame });

    // The shape that a start gives a title. One that is to fill the screen is drawn at 16:9 beside the controls.
    public static AspectRatio TitleBeside(AspectRatio title, PresetPicture picture) =>
        picture.IsBesideControls && title == AspectRatio.Screen ? AspectRatio.Ratio16x9 : title;

    // The one of the shapes that a preset can name that the title has by itself beside the controls, or null.
    public static PictureShape? ShapeOf(AspectRatio title) => title switch
    {
        AspectRatio.Screen or AspectRatio.Ratio16x9 => PictureShape.Ratio16x9,
        AspectRatio.Ratio4x3 => PictureShape.Ratio4x3,
        _ => null,
    };

    private static PictureFrame Changed(ScreenPixels area, AspectRatio title, PictureFrame before, PictureFrame next) =>
        before == AtItsPlace(area, title, before) ? AtItsPlace(area, title, next) : next;

    private static int Within(double size) => Math.Clamp(
        (int)Math.Round(size, MidpointRounding.AwayFromZero),
        ControlPresetRules.MinFrameSize,
        ControlPresetRules.MaxFrameSize);

    private static int PartOf(int free, double at, int otherwise) => free <= 0
        ? otherwise
        : (int)Math.Round(
            Math.Clamp(at, 0, free) * ControlPresetRules.MaxFramePlace / free, MidpointRounding.AwayFromZero);
}

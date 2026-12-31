// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.Controls;

// The names of the shapes, which the record of a session writes too. They are the same in every language.
internal static class PictureShapes
{
    // Those that the player can choose from. The title's own is chosen by its name among them.
    public static IReadOnlyList<PictureShape> All { get; } =
        [.. Enum.GetValues<PictureShape>().Where(shape => shape != PictureShape.OfTheTitle)];

    public static string NameOf(PictureShape shape) => shape switch
    {
        PictureShape.Screen => CompatNames.AspectRatio.NameOf(AspectRatio.Screen),
        PictureShape.Ratio16x9 => "16:9",
        PictureShape.Ratio4x3 => "4:3",
        PictureShape.Square => "1:1",
        PictureShape.Ratio3x4 => "3:4",
        PictureShape.Ratio9x16 => "9:16",
        PictureShape.ScreenTurned => "screenTurned",
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "The title's own shape has the title's name."),
    };
}

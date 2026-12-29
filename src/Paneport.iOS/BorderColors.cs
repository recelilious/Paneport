// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using UIKit;

namespace Paneport.IOS;

// The colors around a picture that leaves room for the controls beside it. They are dark, so that the controls can be
// read on them and little light falls beside the game.
internal static class BorderColors
{
    public static UIColor Of(PictureBorder border) => border switch
    {
        PictureBorder.Graphite => UIColor.FromRGB(43, 45, 51),
        PictureBorder.Red => UIColor.FromRGB(165, 48, 28),
        PictureBorder.Blue => UIColor.FromRGB(31, 90, 136),
        PictureBorder.Green => UIColor.FromRGB(66, 98, 42),
        _ => UIColor.Black,
    };
}

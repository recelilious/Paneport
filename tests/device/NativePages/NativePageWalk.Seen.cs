// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Whether what a page holds can also be seen. A view knows the color that it asked for, and only a picture of the
// screen the one that it got: on a sheet of glass iOS changes the colors of texts.
internal sealed partial class NativePageWalk
{
    // Black on white has 21, and the thin strokes of a small picture have less.
    private const double LeastContrast = 10;

    private static string? TitlesAreFaint(UIView view, double least = LeastContrast) => ButtonsIn(view)
        .Where(button => button is { Enabled: true, Configuration.BaseBackgroundColor: not null })
        .Select(button => (Title: button.Configuration?.Title, Contrast: ContrastOf(button)))
        .Where(found => found.Title?.Length > 0 && found.Contrast < least)
        .Select(found => $"\"{found.Title}\" has a contrast of {Math.Round(found.Contrast, 1)}")
        .FirstOrDefault();

    private static double ContrastOf(UIButton button) => button is { Window: { } window, TitleLabel: { } label }
        ? SeenPixels.ContrastIn(window, label.ConvertRectToView(label.Bounds, window))
        : 1;
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The probe board of the overlay gate (S2.1, docs/design/game-view-and-overlay.md sections 8 and 9),
// the single source of its geometry, colors and alphas. tools/CheckOverlayBlend.cs, the gate page
// and the tests compile this file. It is pure and deterministic and uses no UI or iOS type. A
// shared file carries no #: directive of its own (docs/design/repository-checks.md section 2).
//
// The board is Columns by Rows square modules. Four identical 7-by-7 finder markers (run lengths
// 1:1:3:1:1 in black and white, inside a white quiet zone of one module) stand in the corners, one
// module from the board's edges. Between them are bare patches and patches under panels. The game
// view blits DrawBase; the overlay draws each region's panel over the same patch.

using System;
using System.Collections.Generic;

internal readonly record struct BoardColor(byte R, byte G, byte B);

// A rectangle in modules.
internal readonly record struct BoardRect(int X, int Y, int Width, int Height);

// A semi-transparent (or opaque) panel; the corner radius is in modules, 0 for square corners.
internal sealed record BoardPanel(BoardRect Bounds, BoardColor Color, byte Alpha, int CornerRadius);

internal sealed record BoardRegion(string Name, BoardRect Patch, BoardColor PatchColor, BoardPanel? Panel);

internal static class OverlayBoard
{
    public const int Columns = 64;
    public const int Rows = 40;
    public const int MarkerModules = 7;

    // Why the margin is one module: the quiet zone then ends at the board's edge, and the
    // distance between the markers is the same, 55 columns and 31 rows, in every orientation.
    public const int MarkerMargin = 1;

    public static readonly BoardColor Background = new(70, 70, 70);

    // Top-left corners of the markers, in modules: top left, top right, bottom left, bottom right.
    public static IReadOnlyList<BoardRect> Markers { get; } =
    [
        new(MarkerMargin, MarkerMargin, MarkerModules, MarkerModules),
        new(Columns - MarkerMargin - MarkerModules, MarkerMargin, MarkerModules, MarkerModules),
        new(MarkerMargin, Rows - MarkerMargin - MarkerModules, MarkerModules, MarkerModules),
        new(Columns - MarkerMargin - MarkerModules, Rows - MarkerMargin - MarkerModules, MarkerModules, MarkerModules),
    ];

    public static IReadOnlyList<BoardRegion> Regions { get; } = BuildRegions();

    // The module size in whole points, so that the board fits the space it gets.
    public static int ModulePoints(double availableWidthPoints, double availableHeightPoints = double.PositiveInfinity)
    {
        double fit = Math.Min(availableWidthPoints / Columns, availableHeightPoints / Rows);
        return Math.Max(1, (int)Math.Floor(fit));
    }

    // Ring of black (distance 3 from the center), white (2), black (1 and 0): 1:1:3:1:1 on every
    // line through the center.
    public static bool IsMarkerDark(int moduleX, int moduleY)
    {
        int ring = Math.Max(Math.Abs(moduleX - 3), Math.Abs(moduleY - 3));
        return ring != 2;
    }

    // The board's own pixels: BGRA, opaque, Columns * pixelsPerModule wide, no panels.
    public static byte[] DrawBase(int pixelsPerModule)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelsPerModule, 1);
        int width = Columns * pixelsPerModule;
        int height = Rows * pixelsPerModule;
        byte[] pixels = new byte[width * height * 4];
        Fill(pixels, width, new BoardRect(0, 0, Columns, Rows), Background, pixelsPerModule);
        BoardColor white = new(255, 255, 255);
        BoardColor black = new(0, 0, 0);
        foreach (BoardRect marker in Markers)
        {
            Fill(pixels, width, new BoardRect(marker.X - 1, marker.Y - 1, marker.Width + 2, marker.Height + 2), white, pixelsPerModule);
            for (int y = 0; y < MarkerModules; y++)
            {
                for (int x = 0; x < MarkerModules; x++)
                {
                    if (IsMarkerDark(x, y))
                    {
                        Fill(pixels, width, new BoardRect(marker.X + x, marker.Y + y, 1, 1), black, pixelsPerModule);
                    }
                }
            }
        }

        foreach (BoardRegion region in Regions)
        {
            Fill(pixels, width, region.Patch, region.PatchColor, pixelsPerModule);
        }

        return pixels;
    }

    private static void Fill(byte[] pixels, int width, BoardRect rect, BoardColor color, int scale)
    {
        for (int y = rect.Y * scale; y < (rect.Y + rect.Height) * scale; y++)
        {
            for (int x = rect.X * scale; x < (rect.X + rect.Width) * scale; x++)
            {
                int i = ((y * width) + x) * 4;
                pixels[i] = color.B;
                pixels[i + 1] = color.G;
                pixels[i + 2] = color.R;
                pixels[i + 3] = 255;
            }
        }
    }

    private static BoardColor C(byte r, byte g, byte b) => new(r, g, b);

    private static List<BoardRegion> BuildRegions()
    {
        List<BoardRegion> regions = [];

        // Bare patches between the top markers: show a veil or a tint over the game view.
        (string, BoardColor)[] bare =
        [
            ("bare-black", C(0, 0, 0)),
            ("bare-grey", C(128, 128, 128)),
            ("bare-white", C(255, 255, 255)),
            ("bare-color", C(200, 90, 40)),
        ];
        for (int i = 0; i < bare.Length; i++)
        {
            regions.Add(new BoardRegion(bare[i].Item1, new BoardRect(11 + (11 * i), 1, 10, 8), bare[i].Item2, null));
        }

        // Square panels, 5 by 5 modules in 9-by-9 patches, two modules of patch around each.
        (string Name, BoardColor Panel, byte Alpha, BoardColor Patch)[] panels =
        [
            ("black-50-on-white", C(0, 0, 0), 128, C(255, 255, 255)),
            ("white-50-on-black", C(255, 255, 255), 128, C(0, 0, 0)),
            ("white-25-on-grey", C(255, 255, 255), 64, C(128, 128, 128)),
            ("black-75-on-grey", C(0, 0, 0), 192, C(128, 128, 128)),
            ("grey-50-on-white", C(60, 60, 60), 128, C(255, 255, 255)),
            ("grey-50-on-black", C(200, 200, 200), 128, C(0, 0, 0)),
            ("blue-50-on-orange", C(90, 110, 170), 128, C(200, 150, 100)),
            ("red-40-on-teal", C(170, 100, 100), 100, C(100, 150, 140)),
            ("green-60-on-purple", C(100, 160, 110), 150, C(140, 100, 160)),
            ("yellow-30-on-blue", C(230, 210, 120), 77, C(90, 110, 170)),
            ("white-80-on-red", C(255, 255, 255), 204, C(200, 40, 40)),
            ("black-50-on-yellow", C(0, 0, 0), 128, C(230, 220, 60)),
        ];
        for (int i = 0; i < panels.Length; i++)
        {
            int x = 2 + (10 * (i % 6));
            int y = 10 + (10 * (i / 6));
            regions.Add(new BoardRegion(
                panels[i].Name,
                new BoardRect(x, y, 9, 9),
                panels[i].Patch,
                new BoardPanel(new BoardRect(x + 2, y + 2, 5, 5), panels[i].Panel, panels[i].Alpha, 0)));
        }

        // Rounded panels between the bottom markers, for fringes: 8 by 5 modules, radius 2, in
        // 10-by-7 patches that are not white, so that a white fringe lies outside patch and blend.
        (string Name, BoardColor Panel, byte Alpha, BoardColor Patch)[] rounded =
        [
            ("round-dark-opaque", C(20, 20, 20), 255, C(200, 200, 200)),
            ("round-white-50", C(255, 255, 255), 128, C(60, 60, 60)),
            ("round-black-60", C(0, 0, 0), 153, C(225, 225, 110)),
            ("round-blue-70", C(90, 110, 170), 178, C(200, 150, 100)),
        ];
        for (int i = 0; i < rounded.Length; i++)
        {
            int x = 11 + (11 * i);
            regions.Add(new BoardRegion(
                rounded[i].Name,
                new BoardRect(x, 32, 10, 7),
                rounded[i].Patch,
                new BoardPanel(new BoardRect(x + 1, 33, 8, 5), rounded[i].Panel, rounded[i].Alpha, 2)));
        }

        return regions;
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// The pixels of the gate's test pattern, computed on the CPU (game-view-and-overlay.md section 8):
// the game view uses no shaders, so the renderer copies these arrays into the drawable with blits.
// Every array is BGRA with four bytes a pixel, rows from the top with no padding.
internal static class OverlayGatePattern
{
    // The gradient repeats every 256 pixels, so that a source offset below 256 can move without a
    // jump.
    public const int Period = 256;

    // Colors of the trail dots from new to old, and of the markers.
    public static IReadOnlyList<BoardColor> TrailColors { get; } =
    [
        new(255, 245, 90),
        new(255, 190, 40),
        new(255, 120, 30),
        new(230, 60, 40),
        new(170, 30, 60),
        new(110, 20, 80),
    ];

    public static BoardColor MarkerColor { get; } = new(60, 255, 120);

    // The gradient image: (width + period) by (height + period), so that a window of the target's
    // size at any offset from (0, 0) to (period - 1, period - 1) lies inside it. Red follows the
    // column, green the row and blue the diagonal, each as a triangle wave, which has no jump at the
    // wrap.
    public static byte[] Gradient(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var imageWidth = width + Period;
        var imageHeight = height + Period;
        var pixels = new byte[checked(imageWidth * imageHeight * 4)];
        var triangle = new byte[Period];
        for (var i = 0; i < Period; i++)
        {
            triangle[i] = Triangle(i);
        }

        var index = 0;
        for (var y = 0; y < imageHeight; y++)
        {
            var green = triangle[y % Period];
            for (var x = 0; x < imageWidth; x++)
            {
                pixels[index++] = triangle[(x + y) % Period];
                pixels[index++] = green;
                pixels[index++] = triangle[x % Period];
                pixels[index++] = 255;
            }
        }

        return pixels;
    }

    // The triangle wave of one period: 0 up to 254 and back to 0.
    public static byte Triangle(int value)
    {
        var v = ((value % Period) + Period) % Period;
        return (byte)(v < Period / 2 ? v * 2 : (Period - 1 - v) * 2);
    }

    // The checkerboard: squares of 8 pixels in light and dark grey, with lines one pixel wide every
    // 16 pixels in magenta (columns) and cyan (rows), which show a filter or a half-pixel shift.
    public static byte[] Checkerboard(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var pixels = new byte[checked(width * height * 4)];
        var index = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                byte blue;
                byte green;
                byte red;
                if (y % 16 == 0)
                {
                    (blue, green, red) = (255, 255, 0);
                }
                else if (x % 16 == 0)
                {
                    (blue, green, red) = (255, 0, 255);
                }
                else
                {
                    var light = (((x / 8) + (y / 8)) % 2) == 0;
                    blue = green = red = light ? (byte)235 : (byte)30;
                }

                pixels[index++] = blue;
                pixels[index++] = green;
                pixels[index++] = red;
                pixels[index++] = 255;
            }
        }

        return pixels;
    }

    // Whether the pixel of a dot of the diameter is inside the disc: the pixel's center is no
    // farther from the dot's center than the radius.
    public static bool InsideDot(int diameter, int x, int y)
    {
        var radius = diameter / 2.0;
        var dx = x + 0.5 - radius;
        var dy = y + 0.5 - radius;
        return (dx * dx) + (dy * dy) <= radius * radius;
    }

    // A round dot: a square image of the diameter with the color inside the disc and fully
    // transparent black outside it.
    public static byte[] Dot(int diameter, BoardColor color)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(diameter, 1);
        var pixels = new byte[diameter * diameter * 4];
        for (var y = 0; y < diameter; y++)
        {
            for (var x = 0; x < diameter; x++)
            {
                if (!InsideDot(diameter, x, y))
                {
                    continue;
                }

                var i = ((y * diameter) + x) * 4;
                pixels[i] = color.B;
                pixels[i + 1] = color.G;
                pixels[i + 2] = color.R;
                pixels[i + 3] = 255;
            }
        }

        return pixels;
    }

    // The disc as copies of a run of rows each: a blit copies a rectangle and cannot blend, so the
    // round shape is drawn as the spans of its rows, and rows with the same span go together. Each
    // run lists its first row, its row count, and the first column and length of the span.
    public static IReadOnlyList<DotRun> DotRuns(int diameter)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(diameter, 1);
        List<DotRun> runs = [];
        for (var y = 0; y < diameter; y++)
        {
            var start = -1;
            var length = 0;
            for (var x = 0; x < diameter; x++)
            {
                if (InsideDot(diameter, x, y))
                {
                    if (start < 0)
                    {
                        start = x;
                    }

                    length++;
                }
            }

            if (length == 0)
            {
                continue;
            }

            if (runs.Count > 0 && runs[^1] is var last && last.FirstRow + last.Rows == y && last.Start == start && last.Length == length)
            {
                runs[^1] = last with { Rows = last.Rows + 1 };
            }
            else
            {
                runs.Add(new DotRun(y, 1, start, length));
            }
        }

        return runs;
    }

    // Blocks of one solid color each, side by side in memory one after the other: block i starts
    // at byte i * side * side * 4 and has rows of side * 4 bytes.
    public static byte[] SolidBlocks(int side, IReadOnlyList<BoardColor> colors)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(side, 1);
        var blockBytes = side * side * 4;
        var pixels = new byte[blockBytes * colors.Count];
        for (var c = 0; c < colors.Count; c++)
        {
            for (var i = 0; i < side * side; i++)
            {
                var at = (c * blockBytes) + (i * 4);
                pixels[at] = colors[c].B;
                pixels[at + 1] = colors[c].G;
                pixels[at + 2] = colors[c].R;
                pixels[at + 3] = 255;
            }
        }

        return pixels;
    }
}

// A run of rows of a dot that share one span of columns.
internal readonly record struct DotRun(int FirstRow, int Rows, int Start, int Length);

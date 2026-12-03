// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// Where everything of the overlay gate goes (game-view-and-overlay.md section 8): a pure function
// of the size in points, the safe area in points and the pixel scale. The overlay view and the
// renderer both use it, so the probe board that the game view blits and the panels that the overlay
// draws over it agree to the pixel. It works in whole pixels and converts to points at the end.
//
// Portrait stacks the readout, the board, the counters beside the log, a band for the checkerboard
// and the controls at the bottom, where the thumbs are. Landscape puts the board and the log on
// the left and the readout, the counters and the controls on the right. When the board in its
// largest size leaves too little room for the rest, the module shrinks by whole points.
internal sealed class OverlayGateLayout
{
    public const int MarginPoints = 8;
    public const int FingerPoints = 44;
    public const int ReadoutPoints = 56;
    public const int LogWidthPoints = 190;
    public const int PortraitLogPoints = 128;
    public const int LogLinePoints = 15;
    public const int LogPaddingPoints = 8;
    public const int CheckerPoints = 96;
    public const int CheckerMinimumPoints = 24;

    private OverlayGateLayout()
    {
    }

    public double Scale { get; private init; }

    public int WidthPixels { get; private init; }

    public int HeightPixels { get; private init; }

    public bool Landscape { get; private init; }

    public PixelRect Safe { get; private init; }

    public PixelRect Board { get; private init; }

    // The module in whole points, and in pixels (the points times the scale, rounded).
    public int ModulePoints { get; private init; }

    public int ModulePixels { get; private init; }

    public IReadOnlyList<PixelRect> Buttons { get; private init; } = [];

    public PixelRect Stick { get; private init; }

    public PixelRect Animate { get; private init; }

    public PixelRect Reset { get; private init; }

    public PixelRect Done { get; private init; }

    public PixelRect FrameRate { get; private init; }

    public PixelRect Counters { get; private init; }

    public PixelRect Log { get; private init; }

    // The band of the checkerboard in the game view; empty when there is no room.
    public PixelRect Checker { get; private init; }

    // How many lines the log has room for.
    public int LogLines
    {
        get
        {
            var points = (Log.Height / Scale) - LogPaddingPoints;
            return Math.Max(1, (int)Math.Floor((points + 1e-6) / LogLinePoints));
        }
    }

    // The parts that take touches: the buttons, the stick and the three buttons of the page.
    public IReadOnlyList<PixelRect> Controls => [.. Buttons, Stick, Animate, Reset, Done];

    // Every part that must not overlap another, with its name: the overlay's parts and the game
    // view's board and checkerboard. The checkerboard is left out when it is empty.
    public IReadOnlyList<(string Name, PixelRect Rect)> Parts
    {
        get
        {
            List<(string, PixelRect)> parts =
            [
                ("board", Board),
                ("frame rate", FrameRate),
                ("counters", Counters),
                ("log", Log),
                ("stick", Stick),
                ("animate", Animate),
                ("reset", Reset),
                ("done", Done),
            ];
            for (var i = 0; i < Buttons.Count; i++)
            {
                parts.Add(($"button {i + 1}", Buttons[i]));
            }

            if (!Checker.IsEmpty)
            {
                parts.Add(("checker", Checker));
            }

            return parts;
        }
    }

    public PointRect ToPoints(PixelRect rect) =>
        new(rect.X / Scale, rect.Y / Scale, rect.Width / Scale, rect.Height / Scale);

    public static OverlayGateLayout Compute(
        double widthPoints,
        double heightPoints,
        double safeLeft,
        double safeTop,
        double safeRight,
        double safeBottom,
        double scale)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(scale, 0);
        var width = (int)Math.Round(widthPoints * scale);
        var height = (int)Math.Round(heightPoints * scale);
        var left = Up(Math.Max(0, safeLeft), scale);
        var top = Up(Math.Max(0, safeTop), scale);
        var right = Math.Max(left, width - Up(Math.Max(0, safeRight), scale));
        var bottom = Math.Max(top, height - Up(Math.Max(0, safeBottom), scale));
        var safe = new PixelRect(left, top, right - left, bottom - top);

        // The largest module that the safe area could hold; the plan below then asks for room for
        // the rest and the module shrinks until there is.
        var start = Math.Min(OverlayBoard.ModulePoints(safe.Width / scale, safe.Height / scale), 32);
        for (var module = start; module >= 1; module--)
        {
            if (Build(scale, width, height, safe, module, strict: true) is { } layout)
            {
                return layout;
            }
        }

        return Build(scale, width, height, safe, 1, strict: false)!;
    }

    // Whole pixels that cover the points; a small tolerance keeps 44 points at 3x at 132 pixels.
    private static int Up(double points, double scale) => (int)Math.Ceiling((points * scale) - 1e-6);

    // Lowers a pixel size to a whole number of points when the scale is a whole number, so that the
    // sizes that come from a division are whole points too and survive layout rounding.
    private static int Align(int pixels, double scale)
    {
        var whole = Math.Round(scale);
        if (Math.Abs(scale - whole) > 1e-9 || whole < 2)
        {
            return pixels;
        }

        var step = (int)whole;
        return pixels - (pixels % step);
    }

    private static OverlayGateLayout? Build(double scale, int width, int height, PixelRect safe, int modulePoints, bool strict)
    {
        var margin = Up(MarginPoints, scale);
        var finger = Up(FingerPoints, scale);
        var readout = Up(ReadoutPoints, scale);
        var logWidth = Up(LogWidthPoints, scale);
        var stickSize = (3 * finger) + (2 * margin);
        var modulePixels = Math.Max(1, (int)Math.Round(modulePoints * scale));
        var boardWidth = OverlayBoard.Columns * modulePixels;
        var boardHeight = OverlayBoard.Rows * modulePixels;
        var landscape = width > height;

        PixelRect frameRate;
        PixelRect counters;
        PixelRect board;
        PixelRect log;
        PixelRect clusterBounds;
        PixelRect checker;
        if (!landscape)
        {
            if (strict && boardWidth > safe.Width)
            {
                return null;
            }

            var y = safe.Y + margin;
            frameRate = new PixelRect(safe.X + margin, y, safe.Width - (2 * margin), readout);
            y += readout + margin;
            board = new PixelRect(safe.X + Align((safe.Width - boardWidth) / 2, scale), y, boardWidth, boardHeight);
            y += boardHeight + margin;
            counters = new PixelRect(safe.X + margin, y, safe.Width - (3 * margin) - logWidth, readout);
            var logHeight = Up(PortraitLogPoints, scale);
            log = new PixelRect(safe.Right - margin - logWidth, y, logWidth, logHeight);
            var topBottom = y + logHeight;
            var clusterY = safe.Bottom - margin - stickSize;
            if (strict && clusterY < topBottom + margin)
            {
                return null;
            }

            clusterBounds = new PixelRect(safe.X + margin, clusterY, safe.Width - (2 * margin), stickSize);
            var checkerY = topBottom + margin;
            var checkerHeight = Math.Min(Up(CheckerPoints, scale), clusterY - margin - checkerY);
            checker = checkerHeight >= Up(CheckerMinimumPoints, scale)
                ? new PixelRect(safe.X + margin, checkerY, safe.Width - (2 * margin), checkerHeight)
                : default;
        }
        else
        {
            board = new PixelRect(safe.X + margin, safe.Y + margin, boardWidth, boardHeight);
            var columnX = board.Right + margin;
            var columnWidth = safe.Right - margin - columnX;
            if (strict && columnWidth < stickSize + margin + (3 * finger) + (2 * margin))
            {
                return null;
            }

            frameRate = new PixelRect(columnX, safe.Y + margin, columnWidth, readout);
            counters = new PixelRect(columnX, frameRate.Bottom + margin, columnWidth, readout);
            clusterBounds = new PixelRect(columnX, counters.Bottom + margin, columnWidth, stickSize);
            if (strict && clusterBounds.Bottom > safe.Bottom - margin)
            {
                return null;
            }

            var logY = board.Bottom + margin;
            var logHeight = safe.Bottom - margin - logY;
            if (strict && logHeight < Up(LogPaddingPoints + (3 * LogLinePoints), scale))
            {
                return null;
            }

            log = new PixelRect(safe.X + margin, logY, Math.Min(logWidth, boardWidth), Math.Max(0, logHeight));
            var checkerY = clusterBounds.Bottom + margin;
            var checkerHeight = Math.Min(Up(CheckerPoints, scale), safe.Bottom - margin - checkerY);
            checker = checkerHeight >= Up(CheckerMinimumPoints, scale)
                ? new PixelRect(columnX, checkerY, columnWidth, checkerHeight)
                : default;
        }

        // The controls: the stick on the left of the cluster; on its right two rows of two buttons
        // and a row of Animate, Reset and Done.
        var stick = new PixelRect(clusterBounds.X, clusterBounds.Y, stickSize, stickSize);
        var rightX = stick.Right + margin;
        var rightWidth = clusterBounds.Right - rightX;
        var pairWidth = Align((rightWidth - margin) / 2, scale);
        var tripleWidth = Align((rightWidth - (2 * margin)) / 3, scale);
        if (strict && (pairWidth < finger || tripleWidth < finger))
        {
            return null;
        }

        var rowStep = finger + margin;
        PixelRect[] buttons =
        [
            new(rightX, clusterBounds.Y, pairWidth, finger),
            new(rightX + pairWidth + margin, clusterBounds.Y, pairWidth, finger),
            new(rightX, clusterBounds.Y + rowStep, pairWidth, finger),
            new(rightX + pairWidth + margin, clusterBounds.Y + rowStep, pairWidth, finger),
        ];
        var lastRow = clusterBounds.Y + (2 * rowStep);

        return new OverlayGateLayout
        {
            Scale = scale,
            WidthPixels = width,
            HeightPixels = height,
            Landscape = landscape,
            Safe = safe,
            Board = board,
            ModulePoints = modulePoints,
            ModulePixels = modulePixels,
            Buttons = buttons,
            Stick = stick,
            Animate = new PixelRect(rightX, lastRow, tripleWidth, finger),
            Reset = new PixelRect(rightX + tripleWidth + margin, lastRow, tripleWidth, finger),
            Done = new PixelRect(rightX + (2 * (tripleWidth + margin)), lastRow, tripleWidth, finger),
            FrameRate = frameRate,
            Counters = counters,
            Log = log,
            Checker = checker,
        };
    }
}

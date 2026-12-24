// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Heat;

/// <summary>
/// Recognises the frame rate that a game holds by itself, from the times of its frames
/// (docs/design/memory.md section 4). It takes windows of 10 s of frames. A window is steady when its
/// mean rate is within 1 % of 24, 25, 30, 50 or 60 and at least 95 % of its frames are within 2 ms of
/// that rate's frame time, and it counts only while the cap in force lies above that rate, so that
/// Paneport's own cap is never taken for the game's. Three steady windows in a row at the same rate make
/// it the game's own rate, and of several the highest counts. A rate equal to the screen's is none,
/// since there the screen paces the game.
/// </summary>
/// <remarks>Not thread-safe.</remarks>
public sealed class OwnRateRecognizer
{
    /// <summary>How long a window of frames is, in seconds.</summary>
    public const double WindowSeconds = 10;

    /// <summary>How many steady windows in a row make a rate the game's own.</summary>
    public const int SteadyWindows = 3;

    private const double MeanTolerance = 0.01;
    private const double FrameTolerance = 0.002;

    private readonly List<double> _window = [];
    private double _seconds;
    private int _lowestCap;
    private int _candidate;
    private int _streak;

    /// <summary>Gets the rates that can be a game's own, in frames per second.</summary>
    public static IReadOnlyList<int> Rates { get; } = [24, 25, 30, 50, 60];

    /// <summary>Gets the highest rate recognised, or 0 for none.</summary>
    public int Rate { get; private set; }

    /// <summary>Gets how many windows have closed.</summary>
    public int Windows { get; private set; }

    /// <summary>Adds one frame.</summary>
    /// <param name="seconds">The time that the frame took.</param>
    /// <param name="capInForce">The frame rate cap that was in force, or 0 for none.</param>
    /// <param name="refreshRate">The screen's refresh rate, in Hz, or 0 when it is not known.</param>
    public void Add(double seconds, int capInForce, double refreshRate)
    {
        if (!(seconds > 0) || !double.IsFinite(seconds))
        {
            return;
        }

        _window.Add(seconds);
        _seconds += seconds;
        if (capInForce > 0 && (_lowestCap == 0 || capInForce < _lowestCap))
        {
            _lowestCap = capInForce;
        }

        // The margin keeps the rounding of the sum from asking for one frame more.
        if (_seconds >= WindowSeconds - 1e-6)
        {
            Close(refreshRate);
        }
    }

    /// <summary>
    /// Drops the frames of the window that is open, as at a trip out of the app. The windows before it
    /// still count.
    /// </summary>
    public void Interrupt()
    {
        _window.Clear();
        _seconds = 0;
        _lowestCap = 0;
    }

    /// <summary>Starts over with the windows; a rate that was recognised stays.</summary>
    public void Restart()
    {
        Interrupt();
        _candidate = 0;
        _streak = 0;
    }

    private void Close(double refreshRate)
    {
        var steady = SteadyRate(refreshRate);
        _streak = steady == 0 ? 0 : steady == _candidate ? _streak + 1 : 1;
        _candidate = steady;
        if (_streak >= SteadyWindows)
        {
            Rate = Math.Max(Rate, steady);
        }

        Windows++;
        Interrupt();
    }

    // The rate that the window holds steadily and that may count, or 0.
    private int SteadyRate(double refreshRate)
    {
        var mean = _window.Count / _seconds;
        foreach (var rate in Rates)
        {
            if (Math.Abs(mean - rate) > rate * MeanTolerance)
            {
                continue;
            }

            var period = 1.0 / rate;
            var near = _window.Count(seconds => Math.Abs(seconds - period) <= FrameTolerance + 1e-9);
            var ofTheScreen = refreshRate > 0 && rate >= refreshRate - 0.5;
            var capped = _lowestCap > 0 && _lowestCap <= rate;
            return near * 100 >= _window.Count * 95 && !ofTheScreen && !capped ? rate : 0;
        }

        return 0;
    }
}

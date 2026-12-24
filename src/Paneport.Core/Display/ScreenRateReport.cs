// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Display;

/// <summary>
/// Says which rate the screen runs at while Paneport asks it for one, from the times of a display
/// link's ticks (docs/design/display-driver.md section 6). iOS has the final say on the rate, and this
/// is how a log shows what it gave.
/// </summary>
/// <remarks>Not thread-safe: the display link calls it on the main thread.</remarks>
public sealed class ScreenRateReport
{
    // How long the screen has to keep a rate before it is told, so that a change on the way is not.
    private const double Settled = 0.5;

    private static readonly int[] s_rates = [24, 30, 40, 48, 60, 80, 120];

    private readonly int _asked;
    private int _rate;
    private int _told;
    private double _since;

    /// <summary>Starts with nothing told.</summary>
    /// <param name="asked">The rate that the screen is asked for, in Hz.</param>
    public ScreenRateReport(int asked) => _asked = asked;

    /// <summary>Notes one tick of the display link.</summary>
    /// <param name="timestamp">The time of the tick, in seconds.</param>
    /// <param name="targetTimestamp">The time of the frame that the tick is for, in seconds.</param>
    /// <returns>
    /// The line to log when the screen has kept a rate other than the one last told for half a second;
    /// otherwise null.
    /// </returns>
    public string? Tick(double timestamp, double targetTimestamp)
    {
        var period = targetTimestamp - timestamp;
        if (!(period > 0) || !double.IsFinite(period))
        {
            return null;
        }

        var measured = 1 / period;
        var rate = s_rates.MinBy(step => Math.Abs(step - measured));
        if (rate != _rate)
        {
            _rate = rate;
            _since = timestamp;
        }

        if (rate == _told || timestamp - _since < Settled)
        {
            return null;
        }

        _told = rate;
        return string.Create(CultureInfo.InvariantCulture, $"The screen runs at {rate} Hz (asked for {_asked}).");
    }
}

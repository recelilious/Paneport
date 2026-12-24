// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using Xunit;

namespace Paneport.Core.Tests.Display;

public sealed class ScreenRateReportTests
{
    private readonly ScreenRateReport _report = new(80);
    private readonly List<string> _lines = [];
    private double _now = 100;

    [Fact]
    public void ARateIsToldOnceAfterHalfASecondAtIt()
    {
        Run(80, 0.45);
        Assert.Empty(_lines);

        Run(80, 2);

        Assert.Equal(["The screen runs at 80 Hz (asked for 80)."], _lines);
    }

    [Fact]
    public void EachChangeIsToldWhenItLasts()
    {
        Run(80, 1);
        Run(60, 0.3);
        Run(80, 1);
        Run(59.6, 1);
        Run(120, 1);

        Assert.Equal(
            [
                "The screen runs at 80 Hz (asked for 80).",
                "The screen runs at 60 Hz (asked for 80).",
                "The screen runs at 120 Hz (asked for 80).",
            ],
            _lines);
    }

    [Theory]
    [InlineData(23.9, 24)]
    [InlineData(34, 30)]
    [InlineData(47, 48)]
    [InlineData(90, 80)]
    [InlineData(101, 120)]
    public void TheRateIsRoundedToTheNearestOfTheScreensRates(double measured, int told)
    {
        Run(measured, 1);

        Assert.Equal([$"The screen runs at {told} Hz (asked for 80)."], _lines);
    }

    [Fact]
    public void ATickWithoutATimeToComeSaysNothing()
    {
        Assert.Null(_report.Tick(1, 1));
        Assert.Null(_report.Tick(2, double.NaN));
        Assert.Null(_report.Tick(3, 2));
    }

    private void Run(double rate, double seconds)
    {
        for (var end = _now + seconds; _now < end; _now += 1 / rate)
        {
            if (_report.Tick(_now, _now + (1 / rate)) is { } line)
            {
                _lines.Add(line);
            }
        }
    }
}

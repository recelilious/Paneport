// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.1.8: the one formatter for sizes, speeds, percentages and ages that all Steam pages use.
public sealed class LibraryTextTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(999L, "999 B")]
    [InlineData(1_000L, "1.0 KB")]
    [InlineData(1_500L, "1.5 KB")]
    [InlineData(12_400_000L, "12.4 MB")]
    [InlineData(999_949_999L, "999.9 MB")]
    [InlineData(999_950_000L, "1.0 GB")]
    [InlineData(3_200_000_000L, "3.2 GB")]
    [InlineData(12_400_000_000L, "12.4 GB")]
    [InlineData(2_500_000_000_000L, "2.5 TB")]
    [InlineData(-5L, "0 B")]
    public void SizesUseDecimalUnitsWithOneDecimal(long bytes, string expected) =>
        Assert.Equal(expected, LibraryText.Size(bytes));

    [Fact]
    public void SizesIgnoreTheCultureOfTheThread()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("12.4 GB", LibraryText.Size(12_400_000_000));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void ASpeedIsASizePerSecond() => Assert.Equal("12.4 MB/s", LibraryText.Speed(12_400_000));

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.29, 29)]
    [InlineData(0.42, 42)]
    [InlineData(0.999, 99)]
    [InlineData(1.0, 100)]
    public void APercentageIsWholeAndNeverReadsHundredBeforeTheEnd(double progress, int expected) =>
        Assert.Equal(expected, LibraryText.Percent(progress));

    [Theory]
    [InlineData(0, "just now")]
    [InlineData(59, "just now")]
    [InlineData(60, "1 minute ago")]
    [InlineData(300, "5 minutes ago")]
    [InlineData(3_600, "1 hour ago")]
    [InlineData(10_800, "3 hours ago")]
    [InlineData(172_800, "2 days ago")]
    [InlineData(-30, "just now")]
    public void AnAgeIsWrittenInTheLargestWholeUnit(int seconds, string expected) =>
        Assert.Equal(expected, LibraryText.Ago(TimeSpan.FromSeconds(seconds)));
}

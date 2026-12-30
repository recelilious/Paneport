// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// When the third round may run again (docs/design/dock-host.md section 10).
public sealed class DockSignInTriesTests : IDisposable
{
    private const string Build = "1700000000";

    private readonly TemporaryFolder _folder = new();
    private readonly FakeTimeProvider _time = new();
    private readonly DateTimeOffset _start;

    public DockSignInTriesTests()
    {
        // A whole second, as the file keeps.
        _time.Advance(TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(_time.GetUtcNow().Ticks % TimeSpan.TicksPerSecond));
        _start = _time.GetUtcNow();
    }

    private DockSignInTries Tries => new(_folder.Path, _time);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void WithoutATryOneMayRunNow() => Assert.Equal(new DockTriesAllowed(null, false, false), Allowed());

    [Fact]
    public void ATryIsNotedAsBegunAndSettledInPlace()
    {
        Assert.True(Tries.Begin(DockSignInTries.SignIn, Build));
        Assert.Equal($"{Stamp(_start)} sign-in begun none {Build}\n", File.ReadAllText(Tries.Path));

        Tries.Settle(Build, 70, started: true, new DockSteamResult(true, 65));

        Assert.Equal($"{Stamp(_start)} sign-in 70 65 {Build}\n", File.ReadAllText(Tries.Path));
    }

    [Theory]
    [InlineData(null, false, "none")]
    [InlineData(null, true, "begun")]
    [InlineData(81L, true, "81")]
    public void ATryWithoutACodeCountsAsOneThatHungOnlyWhenTheProgramRan(long? code, bool started, string written)
    {
        Tries.Begin(DockSignInTries.SignIn, Build);

        Tries.Settle(Build, code, started, default);

        Assert.Equal($"{Stamp(_start)} sign-in {written} none {Build}\n", File.ReadAllText(Tries.Path));
    }

    // A program that hung after Steam's answer gives no code, and 84 and 87 count all the same.
    [Fact]
    public void WhatSteamSaidStaysWithATryThatGaveNoCode()
    {
        One(null, true, 84);

        Assert.Equal($"{Stamp(_start)} sign-in begun 84 {Build}\n", File.ReadAllText(Tries.Path));
        Assert.Equal(new DockTriesAllowed(_start + TimeSpan.FromHours(24), false, true), Allowed());
    }

    // The pause after one try, by how it ended, in minutes.
    [Theory]
    [InlineData(81L, null, false, 10, false)]
    [InlineData(83L, null, false, 10, false)]
    [InlineData(71L, null, false, 10, false)]
    [InlineData(0L, null, false, 10, false)]
    [InlineData(65L, null, false, 10, false)]
    [InlineData(70L, 65, true, 60, false)]
    [InlineData(70L, 63, true, 60, false)]
    [InlineData(70L, 118, true, 60, false)]
    [InlineData(70L, 2, true, 60, false)]
    [InlineData(70L, 3, true, 10, false)]
    [InlineData(70L, 6, true, 10, false)]
    [InlineData(70L, 34, true, 10, false)]
    [InlineData(70L, 50, true, 10, false)]
    [InlineData(70L, 84, true, 24 * 60, false)]
    [InlineData(70L, 87, true, 24 * 60, false)]
    [InlineData(70L, null, true, 60, true)]
    [InlineData(83L, null, true, 60, true)]
    [InlineData(82L, null, false, 60, true)]
    [InlineData(3221225477L, null, false, 60, true)]
    [InlineData(null, null, false, 60, true)]
    public void ThePauseFollowsFromHowTheTryEnded(long? code, int? result, bool fromSteam, int minutes, bool lookFirst)
    {
        One(code, fromSteam, result);

        var allowed = Allowed();

        Assert.Equal((_start + TimeSpan.FromMinutes(minutes), false, lookFirst), (allowed.From, allowed.IsStopped, allowed.LookFirst));
        _time.Advance(TimeSpan.FromMinutes(minutes));
        Assert.Null(Allowed().From);
    }

    // 84 and 87 keep the next try away for a day, however the tries after them ended.
    [Fact]
    public void TooManyTriesHoldForADayEvenBehindALaterTry()
    {
        One(70, true, 84);
        _time.Advance(TimeSpan.FromHours(1));
        One(81, false, null);

        Assert.Equal(_start + TimeSpan.FromHours(24), Allowed().From);
    }

    [Fact]
    public void ThreeTriesInADayAreTheMost()
    {
        for (var i = 0; i < 3; i++)
        {
            One(81, false, null);
            _time.Advance(TimeSpan.FromHours(1));
        }

        Assert.Equal(_start + TimeSpan.FromHours(24), Allowed().From);
        _time.Advance(TimeSpan.FromHours(21));
        Assert.Null(Allowed().From);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(65, true)]
    [InlineData(63, true)]
    [InlineData(88, true)]
    [InlineData(84, true)]
    [InlineData(3, false)]
    [InlineData(16, false)]
    [InlineData(6, false)]
    [InlineData(34, false)]
    [InlineData(50, false)]
    [InlineData(118, false)]
    [InlineData(2, false)]
    [InlineData(null, false)]
    public void TwoNosInARowForTheAccountStopTheCandidate(int? result, bool stops)
    {
        One(70, true, result);
        Assert.False(Allowed().IsStopped);
        _time.Advance(TimeSpan.FromDays(2));
        One(70, true, result);
        _time.Advance(TimeSpan.FromDays(2));

        Assert.Equal(stops, Allowed().IsStopped);
    }

    // A whole round ends the row. Every other try neither counts nor ends it.
    [Theory]
    [InlineData(81L, false, null, false)]
    [InlineData(83L, false, null, true)]
    [InlineData(70L, true, 3, true)]
    [InlineData(0L, false, null, true)]
    public void OnlyAWholeRoundEndsTheRow(long code, bool fromSteam, int? result, bool stops)
    {
        foreach (var (own, steam, number) in new[] { (70L, true, (int?)65), (code, fromSteam, result), (70L, true, 65) })
        {
            One(own, steam, number);
            _time.Advance(TimeSpan.FromDays(2));
        }

        Assert.Equal(stops, Allowed().IsStopped);
    }

    [Fact]
    public void AnotherCandidateIsNotStopped()
    {
        One(70, true, 65);
        _time.Advance(TimeSpan.FromDays(2));
        One(70, true, 65);
        _time.Advance(TimeSpan.FromDays(2));

        Assert.False(Tries.Allowed("1700000001", signInPassed: false).IsStopped);
    }

    // T7 first overwrites right after U1. A library that only keeps the texts' addresses fails that
    // way every time, so such a no does not count once "sign-in" has passed, and the next T7
    // overwrites later.
    [Theory]
    [InlineData(70L, true)]
    [InlineData(71L, true)]
    [InlineData(81L, false)]
    [InlineData(83L, false)]
    public void AFailedEarlyOverwritingIsNoNoAndChangesTheNextT7(long code, bool later)
    {
        Assert.False(Tries.OverwritesAfterTheAnswer(Build));

        One(code, code == 70, code == 70 ? 5 : null, DockSignInTries.LicensesAfterU1);
        _time.Advance(TimeSpan.FromDays(2));
        Assert.Equal(later, Tries.OverwritesAfterTheAnswer(Build));
        Assert.False(Tries.OverwritesAfterTheAnswer("1700000001"));
        One(code, code == 70, code == 70 ? 5 : null, DockSignInTries.LicensesAfterU1);

        Assert.False(Tries.Allowed(Build, signInPassed: true).IsStopped);
        Assert.Equal(code == 70, Tries.Allowed(Build, signInPassed: false).IsStopped);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage\n")]
    [InlineData("2026-01-01T00:00:00Z sign-in 81 none 1700000000")]
    [InlineData("2026-13-01T00:00:00Z sign-in 81 none 1700000000\n")]
    [InlineData("2026-01-01T00:00:00Z sign-out 81 none 1700000000\n")]
    public void ADamagedFileCountsAsOneTryJustNowAndThePauseEnds(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Tries.Path)!);
        File.WriteAllText(Tries.Path, content);

        Assert.Equal(_start + TimeSpan.FromMinutes(10), Allowed().From);

        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Null(Allowed().From);
    }

    [Fact]
    public void AFolderInTheFilesPlaceCountsAsOneTryJustNowToo()
    {
        Directory.CreateDirectory(Path.Combine(Tries.Path, "made-up"));

        Assert.Equal(_start + TimeSpan.FromMinutes(10), Allowed().From);

        Assert.True(File.Exists(Tries.Path));
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Null(Allowed().From);
    }

    [Fact]
    public void OnlyTheTryOfTheSameCandidateIsSettled()
    {
        Tries.Begin(DockSignInTries.SignIn, Build);

        Tries.Settle("1700000001", 81, started: true, default);

        Assert.Equal($"{Stamp(_start)} sign-in begun none {Build}\n", File.ReadAllText(Tries.Path));
    }

    [Fact]
    public void ALargeFileIsDamagedAndNoMoreThanTwentyLinesAreKept()
    {
        for (var i = 0; i < 25; i++)
        {
            One(81, false, null);
            _time.Advance(TimeSpan.FromDays(1));
        }

        Assert.Equal(DockSignInTries.MaxLines, File.ReadAllLines(Tries.Path).Length);

        File.WriteAllText(Tries.Path, new string('x', DockSignInTries.MaxBytes + 1) + "\n");
        Assert.NotNull(Allowed().From);
    }

    [Fact]
    public void ATryThatCannotBeNotedIsSaidToHaveFailed()
    {
        var runtime = Path.GetDirectoryName(Path.GetDirectoryName(Tries.Path))!;
        Directory.CreateDirectory(Path.GetDirectoryName(runtime)!);
        File.WriteAllText(runtime, "a file where the folder has to be");

        Assert.False(Tries.Begin(DockSignInTries.SignIn, Build));
    }

    private static string Stamp(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private DockTriesAllowed Allowed() => Tries.Allowed(Build, signInPassed: false);

    // One try that ran and ended.
    private void One(long? code, bool fromSteam, int? result, string step = DockSignInTries.SignIn)
    {
        Tries.Begin(step, Build);
        Tries.Settle(Build, code, started: true, new DockSteamResult(fromSteam, result));
    }
}

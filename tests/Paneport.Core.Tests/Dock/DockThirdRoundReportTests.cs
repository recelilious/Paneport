// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// What the third round's report comes to (docs/design/dock-host.md sections 7.5 and 7.7), over the expected
// outputs of the harness's cases with some of their facts changed.
public sealed class DockThirdRoundReportTests
{
    private const string Mark = "dock-try: ";

    // A wait for the answer of U2 or E5 that ends in a refusal with a result of each group of section 7.5.
    [Theory]
    [InlineData(5, DockSteamResultKind.Refused, "Steam refused the sign-in (result 5).")]
    [InlineData(65, DockSteamResultKind.Refused, "Steam refused the sign-in (result 65).")]
    [InlineData(126, DockSteamResultKind.Refused, "Steam refused the sign-in (result 126).")]
    [InlineData(63, DockSteamResultKind.SteamGuard, "Steam Guard asks for more than the saved sign-in has (result 63).")]
    [InlineData(6, DockSteamResultKind.Elsewhere, "Your account was used elsewhere at the same time (result 6).")]
    [InlineData(34, DockSteamResultKind.Elsewhere, "Your account was used elsewhere at the same time (result 34).")]
    [InlineData(50, DockSteamResultKind.Elsewhere, "Your account was used elsewhere at the same time (result 50).")]
    [InlineData(3, DockSteamResultKind.Connection, "Steam could not be reached or is busy (result 3). That is no refusal of the account.")]
    [InlineData(48, DockSteamResultKind.Connection, "Steam could not be reached or is busy (result 48). That is no refusal of the account.")]
    [InlineData(87, DockSteamResultKind.TooMany, "Steam refuses sign-ins for a while because of too many tries (result 87).")]
    [InlineData(118, DockSteamResultKind.SomethingElse, "Steam wants something else done first (result 118).")]
    [InlineData(2, DockSteamResultKind.Other, "Steam did not sign the account in (result 2).")]
    [InlineData(200, DockSteamResultKind.Other, "Steam did not sign the account in (result 200).")]
    public void ARefusalIsSaidWithItsNumber(int result, object kind, string said)
    {
        var report = Read(Change("dockhost_third_round_e2_retries", ("refusal-result", result.ToString(CultureInfo.InvariantCulture))));

        Assert.StartsWith(said, DockThirdRoundTexts.Conclude(report, 70, string.Empty), StringComparison.Ordinal);
        var steam = DockSteamResult.Of(report, 70);
        Assert.Equal((true, (int?)result, (DockSteamResultKind)kind), (steam.IsFromSteam, steam.Result, steam.Kind));
        Assert.Contains(DockThirdRoundTexts.DescribeRound(report, 70), line => line.StartsWith($"Steam's result: {result} (", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("u2", "u2", "70", "65", "none", "Steam refused the sign-in (result 65).")]
    [InlineData("e3", "none", "70", "none", "6", "Your account was used elsewhere at the same time (result 6).")]
    [InlineData("e3", "none", "70", "none", "5", "Steam accepted the sign-in and then ended it (result 5).")]
    [InlineData("e3", "none", "70", "none", "other", "Steam ended the sign-in.")]
    public void SteamCanSayNoAtAnotherPlace(string at, string refusal, string code, string result, string later, string said)
    {
        // A U2 that was refused has its own answer for that, and no E5.
        var report = Read(Change(
            "dockhost_third_round_e2_retries",
            ("ended-at", at), ("refusal", refusal), ("refusal-result", result), ("later-end", later),
            ("answer-u2", at == "u2" ? "unexpected" : "passed"), ("answer-e5", at == "u2" ? "unknown" : "unexpected")));

        Assert.StartsWith(said, DockThirdRoundTexts.Conclude(report, int.Parse(code, CultureInfo.InvariantCulture), string.Empty), StringComparison.Ordinal);
        Assert.True(DockSteamResult.Of(report, 70).IsFromSteam);
    }

    // An end of the session and a time limit of ours are no no from Steam, whatever the report says of a
    // refusal beside them.
    [Theory]
    [InlineData("session-end", 0)]
    [InlineData("time", 82)]
    [InlineData("u3", 83)]
    public void AnEndOfOurOwnIsNoRefusal(string at, int code)
    {
        var report = Read(Change(
            "dockhost_third_round_e2_retries",
            ("ended-at", at), ("refusal", "u2"), ("exit", code.ToString(CultureInfo.InvariantCulture))));

        Assert.False(DockSteamResult.Of(report, code).IsFromSteam);
    }

    // Without the end of a report the exit code is all there is.
    [Theory]
    [InlineData(70L, true)]
    [InlineData(71L, false)]
    [InlineData(82L, false)]
    [InlineData(0L, false)]
    [InlineData(null, false)]
    public void WithoutAReportOnlyTheCodeOfARefusalIsOne(long? code, bool refused) =>
        Assert.Equal(new DockSteamResult(refused, null), DockSteamResult.Of(Read([]), code));

    [Theory]
    [InlineData(71, "Steam did not answer within 90 seconds. The client then signed off.")]
    public void NoAnswerIsSaidAsSuch(int code, string said)
    {
        var report = Read(Change(
            "dockhost_third_round_e2_retries",
            ("ended-at", "e5"), ("refusal", "none"), ("refusal-result", "none"), ("answer-e5", "open"), ("exit", "71")));

        Assert.Equal(said, DockThirdRoundTexts.Conclude(report, code, string.Empty));
        Assert.False(DockSteamResult.Of(report, code).IsFromSteam);
    }

    [Theory]
    [InlineData("ended-at", "none")]
    [InlineData("ended-at", "session-end")]
    [InlineData("ended-at", "u2")]
    [InlineData("ended-at", "u10-list")]
    [InlineData("answer-u3", "refuted")]
    [InlineData("answer-u11", "refuted")]
    [InlineData("guard-c3", "object")]
    public void AReportThatContradictsItselfIsNoResult(string fact, string value)
    {
        var report = Read(Change("dockhost_third_round_e3_long_signed_in", (fact, value)));

        Assert.StartsWith("No result: the report contradicts itself", DockThirdRoundTexts.Conclude(report, 83, string.Empty), StringComparison.Ordinal);
        Assert.False(report.HasPassed);
    }

    // What a whole round has to find, one fact at a time.
    [Theory]
    [InlineData("token", "unknown")]
    [InlineData("token-wiped", "after-u1")]
    [InlineData("answer-u2", "unexpected")]
    [InlineData("answer-u3-off", "unknown")]
    [InlineData("answer-b1-in", "open")]
    [InlineData("answer-u4-off", "unknown")]
    [InlineData("e5-seen", "part")]
    [InlineData("later-end", "6")]
    [InlineData("sign-off", "part")]
    [InlineData("shutdown", "part")]
    [InlineData("answer-u10-list", "passed")]
    [InlineData("mode", "unknown")]
    public void ARoundThatDidNotFindAllOfItDoesNotPass(string fact, string value)
    {
        var report = Read(Change("dockhost_third_round", (fact, value)));

        Assert.False(report.HasPassed);
        Assert.StartsWith("No result", DockThirdRoundTexts.Conclude(report, 81, string.Empty), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("expected", "expected", true, true)]
    [InlineData("unexpected", "expected", false, true)]
    [InlineData("expected", "open", true, null)]
    [InlineData("unknown", "unexpected", null, false)]
    public void WhatTheClientSaysOfTheKnownAppEndsNothing(string owned, string name, bool? isOwned, bool? hasName)
    {
        var report = Read(Change("dockhost_third_round_licenses", ("answer-u10-known", owned), ("answer-i2", name)));

        Assert.Equal((isOwned, hasName), (report.KnownAppIsOwned, report.KnownAppHasName));
        var said = DockThirdRoundTexts.Conclude(report, 81, string.Empty);
        Assert.Equal(owned == "expected" && name == "expected", said == DockThirdRoundTexts.LicensesRight);
        Assert.StartsWith("The client signed in", said, StringComparison.Ordinal);
    }

    [Fact]
    public void ALoopsLastCallIsNotTakenForTheOneThatHung()
    {
        var lines = Change("dockhost_third_round").TakeWhile(line => line != Mark + "step signed-in")
            .Append(Mark + "step signed-in").Append(Mark + "call u3").Append(Mark + "call u4");
        var report = Read(lines);

        Assert.True(report.IsLastStepALoop);
        Assert.Contains("any of its calls may not have come back", DockThirdRoundTexts.Conclude(report, 82, "End."), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRuntimesLinesAreCountedAndNotRead()
    {
        var reader = new DockThirdRoundReportReader();
        reader.Add(Entry(Mark + "version 3", HostLineSource.GuestOutput));
        reader.Add(Entry("Fault address something", HostLineSource.Runtime));
        reader.Add(Entry(Mark + "exit 81", HostLineSource.Runtime));
        reader.Add(new HostLogEntry(LogLevel.Warning, 2, string.Empty, HostLineSource.Runtime, DroppedLines: 3));
        reader.Add(Entry(Mark + "step arguments", HostLineSource.GuestOutput));

        var report = reader.Read();

        Assert.Equal((DockTryReportState.Valid, 2, 2UL, false), (report.State, report.Lines, report.OtherLines, report.IsUncertain));
        Assert.Null(report.ExitCode);
    }

    [Fact]
    public void TheStepOfARunningRoundIsItsLastOne()
    {
        var reader = new DockThirdRoundReportReader();
        Assert.Null(reader.StepNow());
        foreach (var line in new[] { Mark + "version 3", Mark + "step arguments", Mark + "step token", Mark + "call u" })
        {
            reader.Add(Entry(line, HostLineSource.GuestOutput));
        }

        Assert.Equal("token", reader.StepNow());
    }

    private static HostLogEntry Entry(string line, HostLineSource source) => new(LogLevel.Information, 1, line, source);

    // The lines of a case's output, with the facts given set to other values.
    private static List<string> Change(string name, params (string Fact, string Value)[] changes)
    {
        var (_, _, _, expected) = DockGrammar.ReadCase(name);
        var lines = DockGrammar.Outputs(expected).First().Where(line => line.StartsWith(Mark, StringComparison.Ordinal)).ToList();
        foreach (var (fact, value) in changes)
        {
            var at = lines.FindIndex(line => line.StartsWith($"{Mark}{fact} ", StringComparison.Ordinal));
            Assert.True(at >= 0, $"{name} has no fact {fact}.");
            lines[at] = $"{Mark}{fact} {value}";
        }

        return lines;
    }

    private static DockThirdRoundReport Read(IEnumerable<string> lines)
    {
        var reader = new DockThirdRoundReportReader();
        foreach (var line in lines)
        {
            reader.Add(DockGrammar.Entry(line));
        }

        return reader.Read();
    }
}

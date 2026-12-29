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
    // refusal beside them, unless Steam said that there were too many tries.
    [Theory]
    [InlineData("session-end", 0)]
    [InlineData("time", 82)]
    [InlineData("u3", 83)]
    public void AnEndOfOurOwnIsNoRefusal(string at, int code)
    {
        var report = Read(Change(
            "dockhost_third_round_e2_retries",
            ("ended-at", at), ("refusal", "u2"), ("refusal-result", "5"), ("exit", code.ToString(CultureInfo.InvariantCulture))));

        Assert.False(DockSteamResult.Of(report, code).IsFromSteam);
    }

    // 84 and 87 hold the next try back for a day, so none of them may get lost: beside another end in the same
    // turn, after the wait for the answer, and after an answer with another number.
    [Theory]
    [InlineData("session-end", 0, "e3", "84", "none", 84)]
    [InlineData("session-end", 0, "u2", "84", "none", 84)]
    [InlineData("session-end", 0, "none", "none", "87", 87)]
    [InlineData("sizes-in", 83, "e2", "84", "none", 84)]
    [InlineData("b1-in", 83, "e3", "87", "none", 87)]
    [InlineData("time", 82, "none", "none", "84", 84)]
    [InlineData("u10-list", 83, "none", "none", "84", 84)]
    [InlineData("e5", 71, "none", "none", "84", 84)]
    [InlineData("e5", 70, "e2", "3", "84", 84)]
    [InlineData("u2", 70, "u2", "22", "84", 84)]
    public void TooManyTriesAreSteamsAnswerWhateverEndedTheRound(string at, int code, string refusal, string result, string later, int number)
    {
        var report = Read(Change(
            "dockhost_third_round_e2_retries",
            ("ended-at", at), ("refusal", refusal), ("refusal-result", result), ("later-end", later), ("exit", code.ToString(CultureInfo.InvariantCulture))));

        Assert.Equal(new DockSteamResult(true, number), DockSteamResult.Of(report, code));
    }

    // Any other no beside a wrong message, or after the wait for it, is one too.
    [Theory]
    [InlineData("sizes-in", 83, "e3", "5", "none")]
    [InlineData("b1-in", 83, "e2", "5", "none")]
    [InlineData("e5", 71, "none", "none", "5")]
    public void ANoThatDidNotEndTheRoundIsSteamsAnswerToo(string at, int code, string refusal, string result, string later)
    {
        var report = Read(Change(
            "dockhost_third_round_e2_retries",
            ("ended-at", at), ("answer-" + at, at == "e5" ? "open" : "refuted"), ("refusal", refusal), ("refusal-result", result), ("later-end", later),
            ("exit", code.ToString(CultureInfo.InvariantCulture))));

        Assert.Equal(new DockSteamResult(true, 5), DockSteamResult.Of(report, code));
        var said = DockThirdRoundTexts.Conclude(report, code, string.Empty);
        Assert.Contains("Steam refused the sign-in (result 5).", said, StringComparison.Ordinal);
        Assert.Equal(code == 83, said.StartsWith("An answer of the client was not the expected one", StringComparison.Ordinal));
    }

    // An answer that is wrong in the moment in which the session ends did not end the round.
    [Theory]
    [InlineData("answer-u2", "unexpected")]
    [InlineData("answer-x2-in", "unexpected")]
    [InlineData("answer-u10-other", "refuted")]
    [InlineData("answer-u11", "refuted")]
    [InlineData("answer-u10-list", "refuted")]
    [InlineData("answer-u22", "refuted")]
    [InlineData("guard-c3", "object")]
    public void TheEndOfTheSessionStandsBesideAnyWrongAnswer(string fact, string value)
    {
        var report = Read(Change("dockhost_third_round_end_in_wait", (fact, value)));

        Assert.StartsWith(DockThirdRoundTexts.SessionEnded, DockThirdRoundTexts.Conclude(report, 0, string.Empty), StringComparison.Ordinal);
    }

    // What the person agrees to (docs/design/dock-host.md section 10), in both languages.
    [Theory]
    [InlineData("signs your own Steam account in, in Valve's own client", "在 Valve 自己的客户端里，用 Paneport 保存的登录信息登录你自己的 Steam 账户")]
    [InlineData("Paneport signs off for that time and signs on again afterwards", "Paneport 会先下线，结束后再重新登录")]
    [InlineData("the worst that is known is that you have to sign in to Steam again in Paneport", "目前已知最坏的情况是：你需要在 Paneport 里重新登录 Steam")]
    [InlineData("next to one that would make the saved sign-in useless", "紧挨着一个会让已保存的登录失效的调用")]
    [InlineData("Close Steam and every Steam game on your other devices first", "请先在其他设备上关闭 Steam 和所有 Steam 游戏")]
    [InlineData("Keep the iPhone unlocked and Paneport in front", "请保持 iPhone 解锁，并让 Paneport 停留在前台")]
    [InlineData("If the try hangs, tap Stop and wait 60 seconds", "如果本次尝试卡住，请点按 Stop，等待 60 秒")]
    [InlineData("Do not try again", "不要再次尝试")]
    public void TheConsentSaysWhatTheDesignAsksFor(string english, string chinese)
    {
        Assert.Contains(english, DockThirdRoundTexts.ConsentEnglish, StringComparison.Ordinal);
        Assert.Contains(chinese, DockThirdRoundTexts.ConsentChinese, StringComparison.Ordinal);
    }

    // The watch ended the process, so the report does not say what ended the round.
    [Theory]
    [InlineData(70, true)]
    [InlineData(82, false)]
    public void ARefusalAtAnUnknownPlaceHasNoNumber(int code, bool refused)
    {
        var report = Read(Change("dockhost_third_round_e3_later", ("ended-at", "unknown"), ("later-end", "unknown")));

        Assert.Equal(new DockSteamResult(refused, null), DockSteamResult.Of(report, code));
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
            ("ended-at", "e5"), ("refusal", "none"), ("refusal-result", "none"), ("answer-e5", "open"), ("answer-u3-in", "open"), ("exit", "71")));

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
    [InlineData("answer-x2-in", "unknown")]
    [InlineData("answer-e5", "open")]
    [InlineData("answer-u3-in", "open")]
    [InlineData("answer-u4-in", "open")]
    [InlineData("answer-sizes-in", "open")]
    [InlineData("value-u2", "22")]
    [InlineData("value-u4-in", "5")]
    [InlineData("refusal", "e3")]
    [InlineData("refusal-result", "84")]
    [InlineData("refusal-retries", "yes")]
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
    [InlineData("token-wiped", "session-end")]
    [InlineData("answer-u10-other", "unknown")]
    [InlineData("answer-u11", "unknown")]
    [InlineData("answer-u10-list", "unknown")]
    public void ALicensesRoundThatDidNotFindAllOfItDoesNotPass(string fact, string value) =>
        Assert.False(Read(Change("dockhost_third_round_licenses", (fact, value))).HasPassed);

    // Which exit code goes with which end.
    [Theory]
    [InlineData("time", 83)]
    [InlineData("e3", 71)]
    [InlineData("u2", 83)]
    [InlineData("unknown", 83)]
    [InlineData("unknown", 70)]
    [InlineData("unknown", 71)]
    [InlineData("guard-c3", 83)]
    public void AnEndWithAnotherExitCodeIsNoResult(string at, int code)
    {
        var bad = at is "u2" ? ("answer-u2", "unexpected") : at is "guard-c3" ? (at, "object") : ("ended-at", at);
        var report = Read(Change("dockhost_third_round_e3_later", bad, ("ended-at", at), ("exit", code.ToString(CultureInfo.InvariantCulture))));

        Assert.StartsWith("No result: the report contradicts itself", DockThirdRoundTexts.Conclude(report, code, string.Empty), StringComparison.Ordinal);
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

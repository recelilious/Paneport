// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Dock;

// What the third round came to, in one sentence or a few, out of its report and the exit code of the
// process (docs/design/dock-host.md sections 7.5 and 7.7). A finished report that lacks a fact, that names
// another exit code or that says two things at once is no result, and the text says so.
internal static class DockThirdRoundTexts
{
    public const string Stopped = "The round was stopped.";

    public const string SecondRoundFirst = "Round 2 has to pass first.";

    public const string SignInRoundFirst = "\"Sign in and sign off\" has to pass first.";

    public const string SignInFirst = "Sign in to Steam in Paneport first, then open Paneport again.";

    public const string NotSignedOn = "Paneport is not signed on to Steam. Check the connection.";

    public const string RefusedTwice = "Steam refused two tries in a row. Do not try again; send the result to Claude first.";

    public const string LookFirst = "The last try did not end as planned. Send its result to Claude before you try again.";

    public const string OnePerLaunch = "Each try needs a launch of its own: close Paneport in the app switcher and open it again.";

    public const string SignedInAndOff = "The client signed in and signed off.";

    public const string LicensesRight = "The client signed in, and what it says about licenses is right.";

    public const string SessionEnded = "The session ended before the round was through.";

    public const string NoAnswerFromSteam = "Steam did not answer within 90 seconds.";

    // The one text of the developer's pages that is in the app's language: what the player agrees to.
    public static string Consent => UiLanguage.Pick(ConsentEnglish, ConsentChinese);

    internal const string ConsentEnglish =
        "This round signs your own Steam account in, in Valve's own client, with the sign-in that Paneport has saved. "
        + "Paneport signs off for that time and signs on again afterwards. Your password is not used and not needed. "
        + "Valve's servers see the sign-in as they see any other. If something in it is wrong, the worst that is known is "
        + "that you have to sign in to Steam again in Paneport, or that Steam refuses sign-ins for a while. The calls that "
        + "sign in and off lie next to one that would make the saved sign-in useless: if our record of their places is "
        + "wrong, that is what happens. Nothing is started, bought, installed or changed. The Windows files are made for "
        + "this round alone and deleted afterwards. Close Steam and every Steam game on your other devices first. This "
        + "sign-in may sign them out, or they may end this try. Keep the iPhone unlocked and Paneport in front until the "
        + "result is there. If the try hangs, tap Stop and wait 60 seconds. Then copy the result if there is one, close "
        + "Paneport in the app switcher, open it again and look whether it is signed on to Steam. Do not try again; send the "
        + "result to Claude first.";

    internal const string ConsentChinese =
        "本轮会在 Valve 自己的客户端里，用 Paneport 保存的登录信息登录你自己的 Steam 账户。在此期间 Paneport 会先下线，"
        + "结束后再重新登录。不会使用、也不需要你的密码。对 Valve 的服务器来说，这次登录和其他登录没有区别。如果其中有差错，"
        + "目前已知最坏的情况是：你需要在 Paneport 里重新登录 Steam，或者 Steam 在一段时间内拒绝登录。登录和登出用到的调用，"
        + "紧挨着一个会让已保存的登录失效的调用：如果我们记录的位置有误，就会发生这种情况。不会启动、购买、安装或更改任何东西。"
        + "Windows 文件只为本轮生成，结束后删除。请先在其他设备上关闭 Steam 和所有 Steam 游戏。这次登录可能让它们掉线，"
        + "它们也可能让本次尝试中断。在结果出现之前，请保持 iPhone 解锁，并让 Paneport 停留在前台。如果本次尝试卡住，"
        + "请点按 Stop，等待 60 秒；如果有结果，请先复制，然后在 App 切换器中关闭 Paneport，再重新打开，看它是否已登录 Steam。"
        + "不要再次尝试，请先把结果发给 Claude。";

    private const int Interface = (int)DockExitCode.ClientInterface;

    // What the client says of the app that every account is expected to hold ends no round.
    private static readonly string[] s_knownApp = ["u10-known", "i2", "u11-known", "a1"];

    private const string Uncertain = " A line of the report was damaged or lost, so the last step and the last call are uncertain.";

    // What the exit code of the process says alone, without the report.
    public static string DescribeExit(long code) => code switch
    {
        DockTryTexts.Done => "The program ended with its code for a whole round (81).",
        DockTryTexts.Timeout => "The program ended with its code for a time limit (82).",
        DockSecondRoundTexts.Answer => "The program ended with its code for an answer that ended the round (83).",
        Interface => "The library lacks a name, gave no client object, or gave an object that the guard refused.",
        (long)DockExitCode.NoToken => "The program had no token.",
        (long)DockExitCode.SignIn => "Steam refused or ended the sign-in.",
        (long)DockExitCode.SignInTimeout => NoAnswerFromSteam,
        0 => SessionEnded,
        _ => DockTryTexts.DescribeExit(code),
    };

    // end says how the process ended, such as with DescribeExit.
    public static string Conclude(DockThirdRoundReport report, long? process, string end)
    {
        if (report.State == DockTryReportState.None)
        {
            return $"No result: the program gave no report. {end}";
        }

        if (report.State == DockTryReportState.NotValid)
        {
            return $"No result: the report of the program is not valid, because {report.Fault}. {end}";
        }

        var said = ConcludeValid(report, process, end);

        // A whole round names no last step.
        return report.IsUncertain && !(report.HasPassed && process == DockTryTexts.Done) ? said + Uncertain : said;
    }

    // The lines of the record that come before the report itself.
    public static IEnumerable<string> DescribeRound(DockThirdRoundReport report, long? process)
    {
        if (report.State != DockTryReportState.Valid)
        {
            yield break;
        }

        var uncertain = report.IsUncertain ? " (uncertain, because a line of the report was damaged or lost)" : string.Empty;
        yield return $"Where the round ended: {DescribeEnd(report)}{uncertain}";
        yield return $"Last call: {DescribeLastCall(report)}{uncertain}";
        if (DockSteamResult.Of(report, process) is { IsFromSteam: true, Result: { } result })
        {
            yield return Text($"Steam's result: {result} ({GroupOf(DockSteamResult.KindOf(result))})");
        }

        yield return $"Connected to Steam, as the client says (value-u5-in): {Known(report, "value-u5-in")}. "
            + $"Events: connected (events-e1) {Known(report, "events-e1")}, connecting failed (events-e2) {Known(report, "events-e2")}, connection ended (events-e3) {Known(report, "events-e3")}.";
    }

    // Where the round ended, for a line of the record.
    public static string DescribeEnd(DockThirdRoundReport report) => report.Fact("ended-at") switch
    {
        "none" => "nothing ended it early",
        DockThirdRoundReport.Unknown => $"step {report.LastStep(withShutdown: true)}, at no entry that was judged",
        "session-end" => "at the end of the session",
        "time" => "a step ran out of time",
        var at when at.StartsWith("guard-", StringComparison.Ordinal) =>
            $"at the guard for the object of {DockThirdRoundReport.NameOf(at["guard-".Length..])}",
        var at => $"at {DockThirdRoundReport.NameOf(at)}",
    };

    private static string DescribeLastCall(DockThirdRoundReport report)
    {
        // With "time" the round ended between two calls, and every call came back.
        var ran = report.ExitCode is null || (report.ExitCode == DockTryTexts.Timeout && report.Fact("ended-at") != "time")
            || (report.Fact("shutdown") == DockThirdRoundReport.Unknown && report.Steps.Contains(DockThirdRoundReport.StepNames[^1]));
        if (report.LastCall is not { } call)
        {
            return "none";
        }

        if (!ran)
        {
            return call;
        }

        // From "sign-in" on a function is named at its first call in a step alone.
        return report.IsLastStepALoop
            ? $"any call of the step {report.LastStep(withShutdown: true)}; {call} is the last that it names (it may not have come back)"
            : $"{call} (it may not have come back)";
    }

    private static string ConcludeValid(DockThirdRoundReport report, long? process, string end)
    {
        if (report.ExitCode is not { } code)
        {
            return DockTryTexts.IsOwnExit(process) || process is DockSecondRoundTexts.Answer
                ? $"No result: the report's last line is missing, although the exit code is one of the program's own. {end} {LastOf(report)}"
                : $"{end} The report has no last line. {LastOf(report)}";
        }

        if (code != process)
        {
            return Text($"No result: the report says exit code {code}, and {(process is { } other ? $"the process ended with {DockTexts.CodeOf(other)}" : "the process gave none")}.");
        }

        var missing = DockThirdRoundReport.FactNames.Where(name => !report.Facts.ContainsKey(name)).ToList();
        if (missing.Count > 0)
        {
            return Text($"No result: the report has its last line, but {missing.Count} of its {DockThirdRoundReport.FactNames.Count} facts are missing ({missing[0]} is the first). {end}");
        }

        if (!report.AgreesWithItself(code))
        {
            return $"No result: the report contradicts itself about what ended the round. {end}";
        }

        return code == DockTryTexts.Done && report.FindUnknown() is { } unknown
            ? $"No result: the report has the code of a whole round, but one of its facts is not what a whole round finds ({unknown} is {report.Fact(unknown)}). {end}"
            : Describe(report, code);
    }

    private static string Describe(DockThirdRoundReport report, int code)
    {
        var steam = DockSteamResult.Of(report, code);
        var said = code switch
        {
            // A wrong message, and Steam's no beside it.
            DockSecondRoundTexts.Answer when steam.IsFromSteam => $"{DescribeAnswer(report)} {DescribeSteam(report, steam)}",
            _ when steam.IsFromSteam => DescribeSteam(report, steam),
            DockTryTexts.Done => DescribeWhole(report),
            0 => SessionEnded,
            (int)DockExitCode.SignIn when report.Fact("ended-at") == "u2" =>
                $"The call for the sign-in (U2) gave {report.Fact("value-u2")} and not 1, and the client signed in all the same.",
            (int)DockExitCode.SignInTimeout when report.SaysSignedIn =>
                "The client signed in, but the event that says so (E5) did not come within 90 seconds.",
            (int)DockExitCode.SignInTimeout => NoAnswerFromSteam,
            DockTryTexts.Timeout when report.Fact("ended-at") == "time" =>
                $"A time limit of Paneport's program ended the round. The step {report.Steps.LastOrDefault(step => step is "signed-in" or "licenses")} took longer than it may, and each of its calls came back.",
            DockTryTexts.Timeout => $"A time limit of Paneport's program ended the round. {LastOf(report)}",
            DockSecondRoundTexts.Answer => DescribeAnswer(report),
            Interface => DescribeGuard(report),
            _ => DescribeExit(code),
        };
        return code == DockTryTexts.Done ? said : $"{said} {DescribeSignOff(report)}".TrimEnd();
    }

    private static string DescribeWhole(DockThirdRoundReport report)
    {
        if (report.Mode == "sign-in")
        {
            return SignedInAndOff;
        }

        // Without a library folder of the client A1 is not asked, and then it says nothing wrong.
        var isAsked = report.Fact("answer-a1") != "open";
        var other = s_knownApp
            .Where(id => report.Fact("answer-" + id) != "expected" && (id != "a1" || isAsked))
            .Select(DockThirdRoundReport.NameOf)
            .ToList();
        var said = other.Count == 0
            ? LicensesRight
            : $"The client signed in and answered about licenses, but not all that it said is what was expected ({string.Join(", ", other)}).";
        return isAsked ? said : said + " A1 was not asked, because the client named no library folder.";
    }

    private static string DescribeSteam(DockThirdRoundReport report, DockSteamResult steam)
    {
        var later = report.Fact("ended-at") == "e3";
        if (steam.Result is not { } result)
        {
            return later ? "Steam ended the sign-in." : "Steam did not sign the account in, with a result that the report does not have.";
        }

        return steam.Kind switch
        {
            DockSteamResultKind.Elsewhere => Text($"Your account was used elsewhere at the same time (result {result})."),
            _ when later => Text($"Steam accepted the sign-in and then ended it (result {result})."),
            DockSteamResultKind.Refused => Text($"Steam refused the sign-in (result {result})."),
            DockSteamResultKind.SteamGuard => Text($"Steam Guard asks for more than the saved sign-in has (result {result})."),
            DockSteamResultKind.Connection => Text($"Steam could not be reached or is busy (result {result}). That is no refusal of the account."),
            DockSteamResultKind.TooMany => Text($"Steam refuses sign-ins for a while because of too many tries (result {result})."),
            DockSteamResultKind.SomethingElse => Text($"Steam wants something else done first (result {result})."),
            _ => Text($"Steam did not sign the account in (result {result})."),
        };
    }

    private static string DescribeAnswer(DockThirdRoundReport report)
    {
        var at = report.Fact("ended-at");
        if (at == "u3-off" && report.Fact("sign-off") == "left-out")
        {
            return "The client had signed in, but right before the sign-off it did not say so any more.";
        }

        var said = $"An answer of the client was not the expected one ({DockThirdRoundReport.NameOf(at)}).";
        var size = at switch
        {
            "sizes" => report.Fact("size-event"),
            "sizes-in" => report.Fact("size-event-in"),
            _ => null,
        };
        return size is null ? said : $"{said} The event is {DockThirdRoundReport.NameOf(size)}.";
    }

    private static string DescribeGuard(DockThirdRoundReport report)
    {
        var at = report.Fact("ended-at");
        return at.StartsWith("guard-", StringComparison.Ordinal)
            ? $"The guard refused an object {DescribeEnd(report)}."
            : DescribeExit(Interface);
    }

    // What became of the sign-in. A round that never called U2 had none.
    private static string DescribeSignOff(DockThirdRoundReport report) => report.Fact("sign-off") switch
    {
        "whole" => "The client then signed off.",
        "part" => "The sign-off was called, and it did not show that nobody is signed in.",
        _ when !report.CalledU2 => "The sign-in was never called.",
        "left-out" => "The sign-off was not called.",
        _ => "Whether the client signed off is not known.",
    };

    private static string GroupOf(DockSteamResultKind kind) => kind switch
    {
        DockSteamResultKind.Good => "good",
        DockSteamResultKind.Refused => "the token or the account is refused",
        DockSteamResultKind.SteamGuard => "Steam Guard asks for something",
        DockSteamResultKind.Elsewhere => "signed in somewhere else",
        DockSteamResultKind.Connection => "no connection, or Steam is busy",
        DockSteamResultKind.TooMany => "too many tries",
        DockSteamResultKind.SomethingElse => "something else has to happen first",
        _ => "another reason",
    };

    private static string Known(DockThirdRoundReport report, string name) =>
        report.Fact(name) is var value && value == DockThirdRoundReport.Unknown ? "not known" : value;

    private static string LastOf(DockThirdRoundReport report) => report.LastCall is { } call
        ? report.IsLastStepALoop
            ? $"The last step was {report.LastStep(withShutdown: true)}, and any of its calls may not have come back."
            : $"The last step was {report.LastStep(withShutdown: true)}, and the last call was {call}, which may not have come back."
        : $"The last step was {report.LastStep(withShutdown: true)}, and no call was made.";

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

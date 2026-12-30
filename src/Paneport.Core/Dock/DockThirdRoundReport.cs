// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Frozen;
using System.Globalization;

namespace Paneport.Core.Dock;

// What the program reported of the third round (docs/design/dock-host.md section 7.7). No value in it is
// one of the account: each is a word, a verdict or a small number.
internal sealed class DockThirdRoundReport : DockReport
{
    public const string Unknown = DockSecondRoundReport.Unknown;

    public static readonly IReadOnlyList<string> StepNames =
    [
        "arguments", "token", "library", "exports", "object", "session", "interfaces", "events", "answers",
        "sign-in", "signed-in", "licenses", "sign-off", "shutdown",
    ];

    // The verdicts of section 7.7 beside those of section 7.6.
    public static readonly IReadOnlyList<(string Id, IReadOnlyList<string> Verdicts)> OwnAnswers =
    [
        ("x2-in", ["expected", "unexpected"]),
        ("b1-in", ["passed", "refuted", "open"]),
        ("sizes-in", ["passed", "refuted", "unexpected", "open"]),
        ("u2", ["passed", "unexpected"]),
        ("e5", ["passed", "unexpected", "open"]),
        ("u3-in", ["passed", "refuted", "open"]),
        ("u4-in", ["passed", "refuted", "open"]),
        ("i2", ["expected", "unexpected", "open"]),
        ("u10-known", ["expected", "unexpected"]),
        ("u10-other", ["passed", "refuted"]),
        ("u11", ["passed", "refuted", "unexpected"]),
        ("u11-known", ["expected", "unexpected"]),
        ("u10-list", ["passed", "refuted"]),
        ("a1", ["expected", "unexpected", "open"]),
        ("u3-off", ["passed", "refuted", "unexpected"]),
        ("u4-off", ["passed", "refuted", "unexpected"]),
    ];

    public static readonly IReadOnlyList<(string Id, IReadOnlyList<string> Verdicts)> Answers =
        [.. DockSecondRoundReport.Answers, .. OwnAnswers];

    // The facts that only the step "licenses" learns.
    public static readonly IReadOnlyList<string> LicenseFacts =
    [
        "licenses-rest", "layout-a1", "answer-i2", "answer-u10-known", "answer-u10-other", "answer-u11",
        "answer-u11-known", "answer-u10-list", "answer-a1",
    ];

    // In the order in which the page shows them.
    public static readonly IReadOnlyList<string> FactNames =
    [
        "ended-at", "sign-off", "shutdown", "mode", "token", "token-wiped",
        "refusal", "refusal-result", "refusal-retries", "e5-seen", "later-end",
        "value-u2", "value-u6", "value-u4-in", "value-u5-in", "value-u7", "value-a13", "value-u4-off",
        "licenses-rest", "layout-a1",
        "events-dropped", "size-event-in",
        "value-u5", "events-e1", "events-e2", "events-e3",
        "library-size", "library-sha256", "export-x1", "export-x2", "export-x3", "object", "failure-code",
        .. DockSecondRoundReport.Guards.Select(id => "guard-" + id),
        .. Answers.Select(answer => "answer-" + answer.Id),
        "value-h5", "value-u4", "value-u16", "value-a2", "length-a3",
        "events", "events-known", "events-own-user", "size-event",
        "time-token", "time-library", "time-exports", "time-object", "time-session", "time-interfaces", "time-events",
        "time-answers", "time-sign-in", "time-signed-in", "time-licenses", "time-sign-off", "time-shutdown",
        "threads-before", "threads-after", "modules",
    ];

    private static readonly string[] s_exports = ["x1", "x2", "x3"];

    private static readonly string[] s_listAnswers = ["answer-u10-other", "answer-u11", "answer-u10-list"];

    private static readonly FrozenDictionary<string, IReadOnlyList<string>> s_verdicts =
        Answers.ToFrozenDictionary(answer => "answer-" + answer.Id, answer => answer.Verdicts);

    // Answers that end nothing, whatever they are: what the client says of the app that every account is
    // expected to hold.
    private static readonly string[] s_neverEnd = ["i2", "u10-known", "u11-known", "a1"];

    // Answers that can be wrong after something else ended the round, since the way out goes on. "e5" is
    // among them because an E2 or E3 can come in the same turn as a wrong message or the session's end.
    private static readonly string[] s_wayOut = ["c13", "c1-closed", "b1-in", "sizes-in", "u3-in", "u4-in", "u3-off", "u4-off", "e5"];

    // The ID of the record of each call, in the order in which the program made them.
    public IReadOnlyList<string> Calls { get; init; } = [];

    // Why the report is not valid, for a sentence that begins with "because".
    public string Fault { get; init; } = string.Empty;

    // "sign-in" or "licenses", as the program read its argument.
    public string Mode => Fact("mode");

    // Whether the report says of itself that a whole round went through. The exit code of the process has to
    // say the same.
    public bool HasPassed =>
        State == DockTryReportState.Valid
        && ExitCode == DockTryTexts.Done
        && FactNames.All(Facts.ContainsKey)
        && FindUnknown() is null
        && AgreesWithItself(DockTryTexts.Done);

    // What the client says of the app that every account is expected to hold. Null when it said nothing.
    public bool? KnownAppIsOwned => Answered("answer-u10-known");

    public bool? KnownAppHasName => Answered("answer-i2");

    // The result number with which the sign-in was refused, or null.
    public int? RefusalResult => Number("refusal-result");

    // Whether U2 was called, from which moment on somebody may have been signed in.
    public bool CalledU2 => Calls.Contains("u2") || Fact("value-u2") != Unknown;

    // Whether U3 and U4 said after the sign-in that somebody is signed in.
    public bool SaysSignedIn => Fact("answer-u3-in") == "passed" && Fact("answer-u4-in") == "passed";

    // The program names a function only at its first call in a step from "sign-in" on, so there the last
    // name does not say which call was made last.
    public string? LastCall => Calls.Count == 0 ? null : Calls[^1] is "x2" or "x3" ? "X2 or X3" : NameOf(Calls[^1]);

    public bool IsLastStepALoop => Steps.Count > 0 && Steps[^1] is "sign-in" or "signed-in" or "licenses" or "sign-off";

    public static bool IsVerdictOf(string fact, string value) => value == Unknown || s_verdicts[fact].Contains(value);

    // An entry as the record names it, with the time at which the round asked it where it asks twice.
    public static string NameOf(string id) => id switch
    {
        "x2-in" => "X2 before U1",
        "b1-in" => "B1 after the known answers",
        "sizes-in" => "the sizes of the events after the known answers",
        "u3-in" => "U3 after the sign-in",
        "u4-in" => "U4 after the sign-in",
        "u3-off" => "U3 after U19",
        "u4-off" => "U4 after U19",
        "u10-known" => "U10 for app 7",
        "u10-other" => "U10 for the number that is no app",
        "u10-list" => "U10 for apps of the list",
        "u11-known" => "U11 and app 7",
        "time" => "the time of a step",
        "session-end" => "the end of the session",
        _ => DockSecondRoundReport.NameOf(id),
    };

    public string Fact(string name) => Facts.GetValueOrDefault(name, Unknown);

    public int? Number(string name) =>
        int.TryParse(Fact(name), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    // The step that the calls of the round reached, before the shutdown.
    public string LastStep(bool withShutdown) =>
        Steps.LastOrDefault(step => withShutdown || step != StepNames[^1]) ?? "none";

    // The first fact that a whole round has to know and this report does not have as such a round finds it.
    public string? FindUnknown()
    {
        var licenses = Mode == "licenses";
        foreach (var (name, needed) in s_exports.Select(id => ("export-" + id, "found"))
            .Append(("object", "given"))
            .Concat(DockSecondRoundReport.Guards.Select(id => ("guard-" + id, "passed")))
            .Append(("token", "taken"))
            .Append(("answer-x2-in", "expected"))
            .Append(("answer-u2", "passed"))
            .Append(("value-u2", "1"))
            .Append(("answer-e5", "passed"))
            .Append(("answer-u3-in", "passed"))
            .Append(("answer-u4-in", "passed"))
            .Append(("value-u4-in", "4"))
            .Append(("answer-u3-off", "passed"))
            .Append(("answer-b1-in", "passed"))
            .Append(("refusal", "none"))
            .Append(("refusal-result", "none"))
            .Append(("refusal-retries", "none"))
            .Append(("e5-seen", "complete"))
            .Append(("later-end", "none"))
            .Append(("sign-off", "whole"))
            .Append(("shutdown", "whole")))
        {
            if (Fact(name) != needed)
            {
                return name;
            }
        }

        if (Fact("answer-u4-off") is not ("passed" or "unexpected"))
        {
            return "answer-u4-off";
        }

        if (Fact("answer-sizes-in") is not ("passed" or "unexpected"))
        {
            return "answer-sizes-in";
        }

        // Without a folder A3 is not called.
        var second = DockSecondRoundReport.Answers
            .Where(answer => answer.Id != "a3" || Fact("value-a2") != "0")
            .Select(answer => "answer-" + answer.Id)
            .FirstOrDefault(name => Fact(name) == Unknown);
        if (second is not null)
        {
            return second;
        }

        if (Mode == "sign-in")
        {
            return Fact("token-wiped") != "after-answer" ? "token-wiped" : LicenseFacts.FirstOrDefault(name => Fact(name) != Unknown);
        }

        if (!licenses)
        {
            return "mode";
        }

        if (Fact("token-wiped") is not ("after-u1" or "after-answer"))
        {
            return "token-wiped";
        }

        return s_listAnswers.FirstOrDefault(name => Fact(name) != "passed");
    }

    // Whether "ended-at" goes with the exit code and with the verdicts, as the design says which end goes with
    // which. The watch ends the process with 0 when the time after the session's end is over, whatever was
    // decided before, so 0 goes with every end.
    public bool AgreesWithItself(int code)
    {
        var at = Fact("ended-at");
        var bad = DockSecondRoundReport.Guards.Select(id => "guard-" + id)
            .Where(name => Fact(name) is not ("passed" or Unknown))
            .Concat(Answers
                .Where(answer => !s_neverEnd.Contains(answer.Id) && IsBad(answer.Id))
                .Select(answer => answer.Id))
            .ToList();
        if (Fact("answer-u4") != Unknown && (Fact("answer-u4") == "unexpected") != (Fact("value-u4") == "2"))
        {
            return false;
        }

        if (at == "none")
        {
            return code == DockTryTexts.Done && bad.Count == 0 && Fact("shutdown") == "whole";
        }

        // Any answer can be wrong because the session ends, and then that is what ended the round.
        if (at == "session-end")
        {
            return code == 0;
        }

        if (code == DockTryTexts.Done || !bad.All(name => name == at || s_wayOut.Contains(name)))
        {
            return false;
        }

        if (at == Unknown)
        {
            return code is not (DockSecondRoundTexts.Answer or (int)DockExitCode.SignIn or (int)DockExitCode.SignInTimeout)
                && (code != (int)DockExitCode.ClientInterface || Fact("object") == "none"
                    || s_exports.Any(id => Fact("export-" + id) == "missing"));
        }

        var needed = at switch
        {
            "u2" or "e3" => code == (int)DockExitCode.SignIn,
            "e5" => code is (int)DockExitCode.SignIn or (int)DockExitCode.SignInTimeout,
            "time" => code == DockTryTexts.Timeout,
            _ when at.StartsWith("guard-", StringComparison.Ordinal) => code == (int)DockExitCode.ClientInterface,
            _ => code == DockSecondRoundTexts.Answer,
        };

        // "e3" and "time" are no answers, and the wait for E5 that ran out leaves its answer open.
        return (needed || code == 0) && (at is "e3" or "time" or "e5" || bad.Contains(at));
    }

    protected override IEnumerable<string> DescribeValid(long? process) => DescribeFacts(StepNames, FactNames);

    private bool IsBad(string id)
    {
        var verdict = Fact("answer-" + id);
        return verdict == "refuted" || (verdict == "unexpected" && id is not ("u4" or "sizes-in" or "u4-off"));
    }

    private bool? Answered(string name) => Fact(name) switch
    {
        "expected" => true,
        "unexpected" => false,
        _ => null,
    };
}

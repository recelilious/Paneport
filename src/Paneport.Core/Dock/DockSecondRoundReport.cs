// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Frozen;

namespace Paneport.Core.Dock;

// What the program reported of the second round (docs/design/dock-host.md section 7.6).
internal sealed class DockSecondRoundReport : DockReport
{
    public const string Unknown = "unknown";

    public static readonly IReadOnlyList<string> StepNames =
        ["arguments", "library", "exports", "object", "session", "interfaces", "events", "answers", "shutdown"];

    // Which verdicts each answer may have beside "unknown", by the design's table, in the order of the calls.
    public static readonly IReadOnlyList<(string Id, IReadOnlyList<string> Verdicts)> Answers =
    [
        ("c2", ["passed", "refuted"]),
        ("c10", ["expected", "unexpected"]),
        ("c11", ["passed", "refuted"]),
        ("c1-open", ["expected", "unexpected"]),
        ("c3", ["passed", "refuted"]),
        ("c4", ["passed", "refuted"]),
        ("c5", ["passed", "refuted"]),
        ("c6", ["passed", "refuted"]),
        ("c7", ["passed", "refuted"]),
        ("x2", ["expected", "unexpected"]),
        ("b1", ["passed", "refuted", "open"]),
        ("sizes", ["passed", "refuted", "open"]),
        ("h4", ["passed", "refuted"]),
        ("h5", ["expected", "unexpected"]),
        ("u3", ["passed", "refuted"]),
        ("u4", ["passed", "refuted", "unexpected"]),
        ("u15", ["passed", "refuted"]),
        ("u16", ["passed", "refuted"]),
        ("u20", ["expected", "unexpected", "open"]),
        ("u22", ["passed", "refuted"]),
        ("a2", ["open", "unexpected"]),
        ("a3", ["expected", "unexpected"]),
        ("c13", ["expected", "unexpected"]),
        ("c1-closed", ["expected", "unexpected"]),
    ];

    // The one unexpected answer that does not end the round: U4 says that the client is connected, which it
    // may be without anybody signing in.
    public bool IsConnectedWithoutASignIn => Fact("answer-u4") == "unexpected";

    // What gave an object that the guard checked.
    public static readonly IReadOnlyList<string> Guards = ["x1", "c3", "c4", "c5", "c6", "c7"];

    // In the order in which the page shows them.
    public static readonly IReadOnlyList<string> FactNames =
    [
        "ended-at", "shutdown",
        "value-u5", "events-e1", "events-e2", "events-e3",
        "library-size", "library-sha256", "export-x1", "export-x2", "export-x3", "object", "failure-code",
        .. Guards.Select(id => "guard-" + id),
        .. Answers.Select(answer => "answer-" + answer.Id),
        "value-h5", "value-u4", "value-u16", "value-a2", "length-a3",
        "events", "events-known", "events-own-user", "size-event",
        "time-library", "time-exports", "time-object", "time-session", "time-interfaces", "time-events", "time-answers", "time-shutdown",
        "threads-before", "threads-after", "modules",
    ];

    private static readonly FrozenDictionary<string, IReadOnlyList<string>> s_verdicts =
        Answers.ToFrozenDictionary(answer => "answer-" + answer.Id, answer => answer.Verdicts);

    // The ID of the record of each call, in the order in which the program made them.
    public IReadOnlyList<string> Calls { get; init; } = [];

    // Why the report is not valid, for a sentence that begins with "because".
    public string Fault { get; init; } = string.Empty;

    // The program names X2 and X3 once in each round of the loop and calls them often, so there the last name
    // does not say which of the two was called last.
    public string? LastCall => Calls.Count == 0 ? null : Calls[^1] is "x2" or "x3" ? "X2 or X3" : NameOf(Calls[^1]);

    public static bool IsVerdictOf(string fact, string value) => value == Unknown || s_verdicts[fact].Contains(value);

    // An entry as the record names it.
    public static string NameOf(string id) => id switch
    {
        "c1-open" => "C1 with the pipe open",
        "c1-closed" => "C1 with the pipe closed",
        "sizes" => "the sizes of the events",
        _ => id.ToUpperInvariant(),
    };

    public string Fact(string name) => Facts.GetValueOrDefault(name, Unknown);

    // The step that the calls of the round reached, before the shutdown.
    public string LastStep(bool withShutdown) =>
        Steps.LastOrDefault(step => withShutdown || step != StepNames[^1]) ?? "none";

    protected override IEnumerable<string> DescribeValid(long? process) => DescribeFacts(StepNames, FactNames);
}

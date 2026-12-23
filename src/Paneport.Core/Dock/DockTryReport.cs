// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What the first try's program reported (docs/design/dock-host.md section 7.5).
internal sealed class DockTryReport : DockReport
{
    // In the order in which the page shows them.
    public static readonly IReadOnlyList<string> FactNames =
    [
        "library-size", "library-sha256", "export-x1", "export-x2", "export-x3", "object", "failure-code", "guard", "close-byte",
        "time-library", "time-exports", "time-object", "time-close", "time-wait", "threads-before", "threads-after", "modules",
    ];

    public static readonly IReadOnlyList<string> StepNames = ["arguments", "library", "exports", "object", "close", "wait"];

    // Whether round 1 passed: the whole round went through, and the report that says so is whole.
    public bool SaysThatTheRoundPassed(long? process) =>
        State == DockTryReportState.Valid
        && ExitCode == DockTryTexts.Done
        && process == DockTryTexts.Done
        && FactNames.All(Facts.ContainsKey);

    protected override IEnumerable<string> DescribeValid(long? process)
    {
        if (ExitCode is null)
        {
            var last = Steps.Count == 0 ? "none" : Steps[^1];
            yield return DockTryTexts.IsOwnExit(process)
                ? $"The report's last line is missing, although the exit code is one of the program's own. The line was lost. Last step: {last}."
                : $"The program was ended before it finished. Last step: {last}.";
        }

        foreach (var said in DescribeFacts(StepNames, FactNames))
        {
            yield return said;
        }
    }
}

// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Dock;

// What the first try's program reported (docs/design/dock-host.md, "The report"). The values are only ones
// that DockTryReportReader accepted.
internal sealed class DockTryReport
{
    // In the order in which the page shows them.
    public static readonly IReadOnlyList<string> FactNames =
    [
        "library-size", "library-sha256", "export-x1", "export-x2", "export-x3", "object", "failure-code", "guard", "close-byte",
        "time-library", "time-exports", "time-object", "time-close", "time-wait", "threads-before", "threads-after", "modules",
    ];

    public static readonly IReadOnlyList<string> StepNames = ["arguments", "library", "exports", "object", "close", "wait"];

    public required DockTryReportState State { get; init; }

    // How many lines had a form of the report, how many others the program wrote, and how many the host dropped.
    public required int Lines { get; init; }

    public required ulong OtherLines { get; init; }

    public required ulong LostLines { get; init; }

    public IReadOnlyDictionary<string, string> Facts { get; init; } = new Dictionary<string, string>();

    // In the order in which the program began them.
    public IReadOnlyList<string> Steps { get; init; } = [];

    public IReadOnlyList<string> Modules { get; init; } = [];

    public int? ExitCode { get; init; }

    // The line that stands under the exit code of the process.
    public string DescribeExit(long? process) => ExitCode switch
    {
        null => "Exit code in the report: none",
        { } own when process is null => Text($"Exit code in the report: {own}. The process gave none."),
        { } own when own == process => Text($"Exit code in the report: {own}, the same as that of the process."),
        { } own => Text($"Exit code in the report: {own}. This is NOT the code of the process."),
    };

    public IEnumerable<string> Describe(long? process)
    {
        switch (State)
        {
            case DockTryReportState.None:
                yield return "Report of the program: none";
                break;
            case DockTryReportState.NotValid:
                yield return Text($"Report of the program: not valid ({Lines} lines of its form, not shown)");
                break;
            default:
                yield return Text($"Report of the program: {Lines} lines");
                if (ExitCode is null)
                {
                    var last = Steps.Count == 0 ? "none" : Steps[^1];
                    yield return DockTryTexts.IsOwnExit(process)
                        ? $"The report's last line is missing, although the exit code is one of the program's own. The line was lost. Last step: {last}."
                        : $"The program was ended before it finished. Last step: {last}.";
                }

                yield return $"- steps: {(Steps.Count == 0 ? "none" : string.Join(", ", StepNames.Where(Steps.Contains)))}";
                foreach (var name in FactNames)
                {
                    yield return $"- {name}: {Facts.GetValueOrDefault(name, "not reported")}";
                }

                foreach (var module in Modules)
                {
                    yield return $"- module: {module}";
                }

                break;
        }

        yield return Text($"Other lines that the program wrote: {OtherLines} (counted only, kept nowhere)");
        if (LostLines > 0)
        {
            yield return Text($"Lines that the host dropped: {LostLines}. A line of the report can be among them.");
        }
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

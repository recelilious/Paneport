// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Dock;

// What the test build of the Dock host reported (docs/design/dock-host.md sections 7.5 and 7.6). The values
// are only ones that a DockReportReader accepted.
internal abstract class DockReport
{
    public required DockTryReportState State { get; init; }

    // How many lines had a form of the report.
    public required int Lines { get; init; }

    public required DockReportCounts Counts { get; init; }

    public ulong OtherLines => Counts.Others;

    public ulong LostLines => Counts.Lost;

    // Whether a line of the report is damaged or can be lost, so that the last step and the last call that it
    // names need not be the last ones.
    public bool IsUncertain => Counts.Damaged > 0 || Counts.Lost > 0;

    public IReadOnlyDictionary<string, string> Facts { get; init; } = new Dictionary<string, string>();

    // In the order in which the program began them.
    public IReadOnlyList<string> Steps { get; init; } = [];

    public IReadOnlyList<string> Modules { get; init; } = [];

    // The last error of Windows' loader when it refused the library, or null.
    public uint? LoaderError { get; init; }

    // The faults that happened while the round ran, in their order.
    public IReadOnlyList<DockFault> ProgramFaults { get; init; } = [];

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
                foreach (var said in DescribeValid(process))
                {
                    yield return said;
                }

                break;
        }

        yield return Text($"Other lines that the program wrote: {OtherLines} (counted only, kept nowhere)");
        if (State == DockTryReportState.Valid && Counts.Damaged > 0)
        {
            yield return Text($"Damaged lines of the report among them: {Counts.Damaged}. A step, a call or a fact can be lost there.");
        }

        if (LostLines > 0)
        {
            yield return Text($"Lines that the host dropped: {LostLines}. A line of the report can be among them.");
        }
    }

    protected abstract IEnumerable<string> DescribeValid(long? process);

    // The steps, what a refused library and a fault left, each fact by its name, and the modules.
    protected IEnumerable<string> DescribeFacts(IReadOnlyList<string> stepNames, IReadOnlyList<string> factNames)
    {
        yield return $"- steps: {(Steps.Count == 0 ? "none" : string.Join(", ", stepNames.Where(Steps.Contains)))}";
        if (LoaderError is { } error)
        {
            yield return Text($"- error of Windows' loader: {error}");
        }

        foreach (var fault in ProgramFaults)
        {
            yield return fault.Describe();
        }

        foreach (var name in factNames)
        {
            yield return $"- {name}: {Facts.GetValueOrDefault(name, "not reported")}";
        }

        foreach (var module in Modules)
        {
            yield return $"- module: {module}";
        }
    }

    protected static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

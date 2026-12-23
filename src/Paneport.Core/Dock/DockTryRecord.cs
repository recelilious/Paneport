// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Diagnostics;
using Paneport.Core.Memory;

namespace Paneport.Core.Dock;

// The facts of one try, for the evidence record. No line holds a path outside the client folder.
internal sealed class DockTryRecord(ClientBuildPin build)
{
    // What the check of each package said, in the build's order; shorter when it stopped early.
    public IReadOnlyList<ClientPackageResult> Packages { get; set; } = [];

    public DockTryClient? Client { get; set; }

    public long? ExitCode { get; set; }

    // Null when no session began.
    public DockTryReportReader? Output { get; set; }

    public TimeSpan? Download { get; set; }

    public TimeSpan? Unpacking { get; set; }

    public TimeSpan? SessionStart { get; set; }

    public TimeSpan? Program { get; set; }

    public MemoryStatus? Before { get; set; }

    public MemoryStatus? After { get; set; }

    public ulong PeakBytes { get; set; }

    // The JIT pool that the host granted.
    public uint? PoolMiB { get; set; }

    // Null when the folder was not looked at.
    public IReadOnlyList<string>? Leftovers { get; set; }

    public string Write(string result)
    {
        var text = new StringBuilder();
        void line(string content) => text.Append(content).Append('\n');

        line($"Candidate: {build.Id}");
        for (var index = 0; index < build.Packages.Count; index++)
        {
            var said = index >= Packages.Count ? "not checked"
                : Packages[index].IsAccepted ? "matches"
                : Packages[index].Reason;
            line($"Package {build.Packages[index].File}: {said}");
        }

        if (Client is { } client)
        {
            line($"Library: from {client.LibraryPackage}, {Number(client.LibrarySize)} bytes");
            line($"Library SHA-256: {client.LibrarySha256}");
            line($"SHA-256 of the list of unpacked files: {client.ListSha256}");
        }

        line($"Result: {result.ReplaceLineEndings(" ")}");
        line($"Exit code: {(ExitCode is { } code ? DockTexts.CodeOf(code) : "none")}");
        var report = Output?.Read();
        if (report is not null)
        {
            line(report.DescribeExit(ExitCode));
        }

        line($"Times: download {Seconds(Download)}, unpacking {Seconds(Unpacking)}, session start {Seconds(SessionStart)}, program {Seconds(Program)}");
        if (SessionStart is not null)
        {
            line($"Footprint: {MiB(Before?.Budget.FootprintBytes)} before, {MiB(PeakBytes == 0 ? null : PeakBytes)} at the peak of four readings a second, {MiB(After?.Budget.FootprintBytes)} after");
            line($"Memory limit: {MiB(Before?.Budget.LimitBytes)}");
            line($"JIT pool: {(PoolMiB is { } pool ? $"{Number(pool)} MiB granted" : "not known")}; the host does not report how much of it is used");
        }

        foreach (var said in report?.Describe(ExitCode) ?? [])
        {
            line(said);
        }

        if (Leftovers is { } leftovers)
        {
            line($"Files in the client folder that were not unpacked, before the cleanup: {(leftovers.Count == 0 ? "none" : string.Empty)}".TrimEnd());
            foreach (var name in leftovers)
            {
                line("- " + name);
            }
        }

        return text.ToString();
    }

    private static string Seconds(TimeSpan? time) =>
        time is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value.TotalSeconds:0.0} s") : "not reached";

    private static string MiB(ulong? bytes) => bytes is { } value
        ? string.Create(CultureInfo.InvariantCulture, $"{value / MemoryLimitCheck.BytesPerMegabyte} MiB")
        : "not known";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
